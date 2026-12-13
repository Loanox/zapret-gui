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
        if (ops.HasPendingDeleteUnder(p.Root))
            throw new InstallException("Önce bilgisayarı yeniden başlatın: önceki kaldırmadan kalan dosyalar yeniden başlatmada silinecek; " +
                "şimdi kurarsanız yeni kurulum da silinebilir.");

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
        // Geri alırken sondan başa gidilir: önce zapretgui (winws) durur, sonra WinDivert sürücüsü silinir.
        journal.Record(new WinDivertUsed());
        journal.Record(new ServiceCreated(ZapretService));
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

        await RemoveOldServiceAsync(progress);
        progress.Report("Servis yeniden kuruluyor…");
        await RunKurAsync(progress);
    }

    public void Stop() => ops.RunBat(Bat("durdur.bat"));

    /// <summary>durdur.bat'ı çalıştırır ve servis gerçekten duruncaya kadar bekler (sc stop beklemeden döner).</summary>
    public async Task StopAsync()
    {
        ops.RunBat(Bat("durdur.bat"));
        if (!await WaitForAsync(() => ops.ServiceState(ZapretService) is not ("RUNNING" or "STOP_PENDING" or "START_PENDING"), 20, TimeSpan.FromMilliseconds(500)))
            throw new InstallException("zapret servisi zamanında durmadı.");
    }

    public void Start() => ops.RunBat(Bat("baslat.bat"));

    /// <summary>baslat.bat'ı çalıştırır ve servis gerçekten RUNNING olana kadar bekler; olmazsa false.</summary>
    public async Task<bool> StartAndWaitAsync()
    {
        ops.RunBat(Bat("baslat.bat"));
        return await WaitRunningAsync(ZapretService);
    }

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

        progress.Report("dnscrypt-proxy'nin DNS sorgularını yanıtlaması bekleniyor…");
        if (!await WaitForAsync(ops.LocalDnsResolves, 10, TimeSpan.FromSeconds(3)))
            throw new InstallException("dnscrypt-proxy çalışıyor ama DNS sorgularını yanıtlamıyor; DNS değiştirilmedi " +
                "(internetiniz olduğu gibi duruyor). Ağınız şifreli DNS'i engelliyor olabilir; Şifreli DNS'i kapatıp yeniden deneyin.");

        progress.Report("DNS yerel sunucuya yönlendiriliyor…");
        foreach (var d in ops.CaptureDns())
        {
            journal.Record(d);
            ops.SetDnsLocal(d.IfIndex);
        }
    }

    private Task<bool> WaitRunningAsync(string service)
        => WaitForAsync(() => ops.ServiceState(service) == "RUNNING", 10, TimeSpan.FromMilliseconds(500));

    private async Task<bool> WaitForAsync(Func<bool> condition, int tries, TimeSpan interval)
    {
        for (var i = 0; i < tries; i++)
        {
            if (condition()) return true;
            await _delay(interval);
        }
        return false;
    }

    /// <summary>Apply'da eski servis çalışırken kur.bat'ın sc delete/create'i 1072'ye takılır; önce durdurup tamamen kaybolmasını bekle.</summary>
    private async Task RemoveOldServiceAsync(IProgress<string> progress)
    {
        if (ops.ServiceState(ZapretService) is null) return;
        progress.Report("Eski servis kaldırılıyor…");
        try { ops.DeleteService(ZapretService); }
        catch (InvalidOperationException e) { throw new InstallException("Eski zapret servisi kaldırılamadı: " + e.Message); }
        if (!await WaitForAsync(() => ops.ServiceState(ZapretService) is null, 20, TimeSpan.FromMilliseconds(500)))
            throw new InstallException("Eski zapret servisi silinmeyi bekliyor; services.msc açıksa kapatıp Uygula'yı yeniden deneyin.");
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
        throw new InstallException($"zapret servisi çalışmadı. kur.bat çıkış kodu {result.ExitCode}, çıktısı: " + result.Output);
    }
}
