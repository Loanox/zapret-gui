using System.Text.Json;
using ZapretGui.Core.SystemOps;

namespace ZapretGui.Core.Journal;

/// <summary>Değişiklik kaydı okunamadı; dosyaya dokunulmaz.</summary>
public class JournalCorruptException(string path, Exception inner)
    : Exception($"Değişiklik kaydı bozuk: {path}", inner)
{
    public string Path { get; } = path;
}

public record UndoReport(List<string> Done, List<string> Failed)
{
    /// <summary>Kilitli dosyalar yeniden başlatmada silinecek; o zamana kadar yeniden kurulum yapılmamalı.</summary>
    public bool RebootPending { get; set; }
}

public class ChangeJournal
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly string _path;
    private readonly List<Change> _entries;

    public ChangeJournal(string path)
    {
        _path = path;
        _entries = File.Exists(path) ? Load(path) : new();
    }

    private static List<Change> Load(string path)
    {
        try
        {
            var list = JsonSerializer.Deserialize<List<Change>>(File.ReadAllText(path), Options);
            if (list is null || list.Any(c => c is null)) throw new JsonException("Boş ya da eksik kayıt.");
            return list;
        }
        catch (Exception e) when (e is JsonException or NotSupportedException)
        {
            throw new JournalCorruptException(path, e);
        }
    }

    public IReadOnlyList<Change> Entries => _entries;

    public void Record(Change c)
    {
        _entries.Add(c);
        Save();
    }

    public UndoReport UndoAll(ISystemOps ops) => Undo(_ => true, ops);

    public UndoReport Undo(Func<Change, bool> filter, ISystemOps ops)
    {
        var report = new UndoReport(new(), new());
        var succeeded = new List<Change>();
        var dnsFailed = false;
        foreach (var c in _entries.Where(filter).Reverse().ToList())
        {
            // DNS geri yüklenemediyse çözücüyü (dnscrypt-proxy) ve dosyalarını silme: adaptör hâlâ 127.0.0.1'i gösteriyor olabilir.
            if (dnsFailed && c is ServiceCreated { Name: "dnscrypt-proxy" } or FilesCreated)
            {
                report.Failed.Add($"Atlandı: {Describe(c)} (DNS geri yüklenemedi; internet kesilmesin diye çözücü silinmedi, Tamamen kaldır'ı yeniden deneyin)");
                continue;
            }
            try
            {
                report.Done.Add(UndoOne(c, ops, report));
                succeeded.Add(c);
            }
            catch (Exception ex)
            {
                if (c is DnsChanged) dnsFailed = true;
                report.Failed.Add($"Başarısız: {Describe(c)} ({ex.Message})");
            }
        }
        if (succeeded.Count > 0)
        {
            foreach (var c in succeeded) _entries.Remove(c);
            Save();
        }
        return report;
    }

    private static string UndoOne(Change c, ISystemOps ops, UndoReport report)
    {
        switch (c)
        {
            case ServiceCreated s:
                ops.DeleteService(s.Name);
                return $"Servis silindi: {s.Name}";
            case WinDivertUsed:
                ops.DeleteService("WinDivert");
                ops.DeleteService("WinDivert14");
                return "WinDivert servisleri silindi";
            case DnsChanged d:
                ops.RestoreDns(d);
                return $"DNS geri yüklendi: {d.InterfaceGuid} (arayüz {d.IfIndex})";
            case DefenderExclusionAdded e:
                ops.RemoveDefenderExclusion(e.Path);
                return $"Defender istisnası kaldırıldı: {e.Path}";
            case FilesCreated f:
                if (ops.DeleteFolderOrScheduleOnReboot(f.Root)) return $"Klasör silindi: {f.Root}";
                report.RebootPending = true;
                return $"Klasör yeniden başlatmada silinecek: {f.Root} (bilgisayarı yeniden başlatmadan Kur'a basmayın)";
            default:
                throw new NotSupportedException(c.GetType().Name);
        }
    }

    private static string Describe(Change c) => c switch
    {
        ServiceCreated s => $"Servis silme: {s.Name}",
        WinDivertUsed => "WinDivert servislerini silme",
        DnsChanged d => $"DNS geri yükleme: arayüz {d.IfIndex}",
        DefenderExclusionAdded e => $"Defender istisnasını kaldırma: {e.Path}",
        FilesCreated f => $"Klasör silme: {f.Root}",
        _ => c.GetType().Name,
    };

    private void Save()
    {
        if (_entries.Count == 0)
        {
            if (File.Exists(_path)) File.Delete(_path);
            if (File.Exists(_path + ".tmp")) File.Delete(_path + ".tmp");
            return;
        }
        var dir = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_entries, Options));
        File.Move(tmp, _path, overwrite: true);
    }
}
