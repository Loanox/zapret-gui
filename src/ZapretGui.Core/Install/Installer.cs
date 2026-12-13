using ZapretGui.Core.Download;
using ZapretGui.Core.Journal;
using ZapretGui.Core.Settings;
using ZapretGui.Core.Scripts;
using ZapretGui.Core.Sites;
using ZapretGui.Core.Strategy;
using ZapretGui.Core.SystemOps;

namespace ZapretGui.Core.Install;

public record InstallStatus(bool Installed, string? ServiceState, bool DnsCryptRunning, bool DefenderExcluded, string? PresetId);

public class Installer(Paths p, ISystemOps ops, IArtifactFetcher fetcher, ChangeJournal journal,
    Func<TimeSpan, Task>? delay = null)
{
    private const string ZapretService = "zapretgui";
    private const string DnsService = "dnscrypt-proxy";
    private readonly Func<TimeSpan, Task> _delay = delay ?? (t => Task.Delay(t));

    private string Bat(string name) => Path.Combine(p.Scripts, name);

    public async Task InstallAsync(AppSettings s, IProgress<string> progress, CancellationToken ct)
    {
        if (journal.Entries.Any(c => c is ServiceCreated { Name: ZapretService })) throw new InstallException("Zaten kurulu; Uygula'yı kullanın.");

        progress.Report("Çakışmalar denetleniyor…");
        var conflicts = ops.ConflictingWinDivertServices();
        if (conflicts.Count > 0) throw new ConflictException(conflicts);

        progress.Report("Klasör oluşturuluyor…");
        journal.Record(new FilesCreated(p.Root));
        Directory.CreateDirectory(p.Root);

        progress.Report("Defender istisnası ekleniyor…");
        ops.AddDefenderExclusion(p.Root);
        journal.Record(new DefenderExclusionAdded(p.Root));
        if (!ops.HasDefenderExclusion(p.Root)) throw new DefenderException();

        progress.Report("zapret indiriliyor…");
        await fetcher.FetchAsync(PinnedArtifacts.Zapret, p.Downloads, p.Engine, ct);

        if (s.DnsCrypt) await SetUpDnsCryptAsync(progress, ct);

        progress.Report("Ayarlar ve betikler yazılıyor…");
        WriteConfig(s);

        progress.Report("Servis kuruluyor…");
        journal.Record(new ServiceCreated(ZapretService));
        journal.Record(new WinDivertUsed());
        await RunKurAsync(progress);
    }

    public async Task ApplyAsync(AppSettings s, IProgress<string> progress, CancellationToken ct)
    {
        if (!journal.Entries.Any(c => c is ServiceCreated { Name: ZapretService }))
            throw new InstallException("Önce Kur'u kullanın.");

        var dnsPresent = journal.Entries.Any(c => c is DnsChanged || c is ServiceCreated { Name: DnsService });
        if (s.DnsCrypt)
            await SetUpDnsCryptAsync(progress, ct);
        else if (dnsPresent)
        {
            progress.Report("DNS geri alınıyor…");
            var r = journal.Undo(c => c is DnsChanged || c is ServiceCreated { Name: DnsService }, ops);
            if (r.Failed.Count > 0) throw new InstallException(string.Join("; ", r.Failed));
        }

        progress.Report("Ayarlar ve betikler yazılıyor…");
        WriteConfig(s);

        progress.Report("Servis yeniden kuruluyor…");
        await RunKurAsync(progress);
    }

    public void Stop() => ops.RunBat(Bat("durdur.bat"));

    public void Start() => ops.RunBat(Bat("baslat.bat"));

    public UndoReport Uninstall() => journal.UndoAll(ops);

    public InstallStatus Status() => new(
        journal.Entries.Any(c => c is ServiceCreated { Name: ZapretService }),
        ops.ServiceState(ZapretService),
        ops.ServiceState(DnsService) == "RUNNING",
        ops.HasDefenderExclusion(p.Root),
        File.Exists(p.SettingsFile) ? SettingsStore.Load(p.SettingsFile).PresetId : null);

    private async Task SetUpDnsCryptAsync(IProgress<string> progress, CancellationToken ct)
    {
        if (!journal.Entries.Any(c => c is ServiceCreated { Name: DnsService }))
        {
            progress.Report("dnscrypt-proxy indiriliyor…");
            await fetcher.FetchAsync(PinnedArtifacts.DnsCrypt, p.Downloads, p.Dns, ct);

            progress.Report("dnscrypt-proxy kuruluyor…");
            journal.Record(new ServiceCreated(DnsService));
            ops.InstallDnsCrypt(p.Dns);
        }

        if (journal.Entries.Any(c => c is DnsChanged)) return;

        progress.Report("dnscrypt-proxy'nin çalışması bekleniyor…");
        if (!await WaitRunningAsync(DnsService))
            throw new InstallException("dnscrypt-proxy servisi çalışmadı; DNS değiştirilmedi.");

        progress.Report("DNS yerel sunucuya yönlendiriliyor…");
        foreach (var d in ops.CaptureDns())
        {
            journal.Record(d);
            ops.SetDnsLocal(d.IfIndex);
        }
    }

    private async Task<bool> WaitRunningAsync(string service)
    {
        for (var i = 0; i < 10; i++)
        {
            if (ops.ServiceState(service) == "RUNNING") return true;
            await _delay(TimeSpan.FromMilliseconds(500));
        }
        return false;
    }

    private void WriteConfig(AppSettings s)
    {
        SettingsStore.Save(p.SettingsFile, s);
        ListWriter.Write(s, p);
        ScriptWriter.WriteAll(s, PresetCatalog.Get(s.PresetId), p);
    }

    private async Task RunKurAsync(IProgress<string> progress)
    {
        var result = ops.RunBat(Bat("kur.bat"));
        progress.Report("Servisin çalışması bekleniyor…");
        if (await WaitRunningAsync(ZapretService)) return;
        throw new InstallException("zapret servisi çalışmadı. kur.bat çıktısı: " + result.Output);
    }
}
