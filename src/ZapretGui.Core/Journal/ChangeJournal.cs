using System.Text.Json;
using ZapretGui.Core.SystemOps;

namespace ZapretGui.Core.Journal;

public record UndoReport(List<string> Done, List<string> Failed);

public class ChangeJournal
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly string _path;
    private readonly List<Change> _entries;

    public ChangeJournal(string path)
    {
        _path = path;
        _entries = File.Exists(path)
            ? JsonSerializer.Deserialize<List<Change>>(File.ReadAllText(path), Options) ?? new()
            : new();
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
        foreach (var c in _entries.Where(filter).Reverse().ToList())
        {
            try
            {
                report.Done.Add(UndoOne(c, ops));
                succeeded.Add(c);
            }
            catch (Exception ex)
            {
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

    private static string UndoOne(Change c, ISystemOps ops)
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
                return $"DNS geri yüklendi: arayüz {d.IfIndex}";
            case DefenderExclusionAdded e:
                ops.RemoveDefenderExclusion(e.Path);
                return $"Defender istisnası kaldırıldı: {e.Path}";
            case FilesCreated f:
                ops.DeleteFolderOrScheduleOnReboot(f.Root);
                return $"Klasör silindi: {f.Root}";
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
