using ZapretGui.Core.Download;
using ZapretGui.Core.Install;
using ZapretGui.Core.Journal;
using ZapretGui.Core.Settings;
using ZapretGui.Core.Tests.Fakes;

namespace ZapretGui.Core.Tests;

public class InstallerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zgi-" + Guid.NewGuid().ToString("N"));
    private readonly Paths _p;
    private readonly FakeSystemOps _ops = new();
    private readonly FakeFetcher _fetcher;
    private readonly ChangeJournal _journal;

    public InstallerTests()
    {
        _p = new Paths(Path.Combine(_dir, "ZapretGUI"));
        _fetcher = new FakeFetcher(_ops);
        _journal = new ChangeJournal(_p.JournalFile);
        _ops.ServiceStates["zapretgui"] = "RUNNING";
        _ops.ServiceStates["dnscrypt-proxy"] = "RUNNING";
        _ops.DnsSnapshot.Add(new DnsChanged("{g1}", 3, true, [], []));
        _ops.DnsSnapshot.Add(new DnsChanged("{g2}", 4, false, ["8.8.8.8"], []));
    }

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private sealed class FakeFetcher(FakeSystemOps ops) : IArtifactFetcher
    {
        public Exception? Throw { get; set; }
        public Task FetchAsync(Artifact a, string downloadDir, string targetDir, CancellationToken ct)
        {
            ops.Calls.Add("Fetch:" + Path.GetFileName(targetDir));
            if (Throw != null) throw Throw;
            return Task.CompletedTask;
        }
    }

    private Installer Make() => new(_p, _ops, _fetcher, _journal, _ => Task.CompletedTask);
    private static readonly IProgress<string> NoProgress = new Progress<string>();

    [Fact]
    public async Task Install_steps_in_order_and_journaled()
    {
        await Make().InstallAsync(new AppSettings(), NoProgress, default);

        var calls = _ops.Calls.Where(c => !c.StartsWith("ServiceState")).ToList();
        Assert.Equal(new[]
        {
            "HasPendingDeleteUnder:" + _p.Root,
            "ConflictingWinDivertServices",
            "AddDefenderExclusion:" + _p.Root,
            "HasDefenderExclusion:" + _p.Root,
            "Fetch:engine",
            "Fetch:dns",
            "InstallDnsCrypt:" + _p.Dns,
            "LocalDnsResolves",
            "CaptureDns",
            "SetDnsLocal:3",
            "SetDnsLocal:4",
            "RunBat:" + Path.Combine(_p.Scripts, "kur.bat"),
        }, calls);
        Assert.Equal(new[]
        {
            "FilesCreated", "DefenderExclusionAdded", "ServiceCreated", "DnsChanged", "DnsChanged",
            "WinDivertUsed", "ServiceCreated",
        }, _journal.Entries.Select(e => e.GetType().Name));
        Assert.True(File.Exists(_p.SettingsFile));
        Assert.True(Make().Status().Installed);
    }

    [Fact]
    public async Task Install_failure_after_defender_step_is_still_revertible()
    {
        _fetcher.Throw = new HashMismatchException("winws.exe");
        await Assert.ThrowsAsync<HashMismatchException>(() => Make().InstallAsync(new AppSettings(), NoProgress, default));

        _ops.Calls.Clear();
        var report = Make().Uninstall();

        Assert.Empty(report.Failed);
        Assert.Equal(new[]
        {
            "RemoveDefenderExclusion:" + _p.Root,
        }, _ops.Calls.Where(c => c.StartsWith("Remove")));
        Assert.Contains("DeleteFolderOrScheduleOnReboot:" + _p.Root, _ops.Calls);
        Assert.Empty(_journal.Entries);
    }

    [Fact]
    public async Task Defender_not_verified_aborts_before_download()
    {
        _ops.DefenderVerified = false;
        await Assert.ThrowsAsync<DefenderException>(() => Make().InstallAsync(new AppSettings(), NoProgress, default));

        Assert.DoesNotContain(_ops.Calls, c => c.StartsWith("Fetch"));
        Assert.Contains(_journal.Entries, e => e is DefenderExclusionAdded);
    }

    [Fact]
    public async Task Conflict_aborts_before_any_change()
    {
        _ops.ConflictingServices.Add("GoodbyeDPI");
        var ex = await Assert.ThrowsAsync<ConflictException>(() => Make().InstallAsync(new AppSettings(), NoProgress, default));

        Assert.Equal(new[] { "GoodbyeDPI" }, ex.Services);
        Assert.Equal(new[] { "HasPendingDeleteUnder:" + _p.Root, "ConflictingWinDivertServices" }, _ops.Calls);
        Assert.Empty(_journal.Entries);
        Assert.False(Directory.Exists(_p.Root));
    }

    [Fact]
    public async Task Apply_toggling_dnscrypt_off_reverts_dns()
    {
        var inst = Make();
        await inst.InstallAsync(new AppSettings(), NoProgress, default);
        _ops.Calls.Clear();

        await inst.ApplyAsync(new AppSettings { DnsCrypt = false }, NoProgress, default);

        Assert.Contains("RestoreDns:3", _ops.Calls);
        Assert.Contains("RestoreDns:4", _ops.Calls);
        Assert.Contains("DeleteService:dnscrypt-proxy", _ops.Calls);
        Assert.DoesNotContain(_journal.Entries, e => e is DnsChanged);
        Assert.DoesNotContain(_journal.Entries, e => e is ServiceCreated { Name: "dnscrypt-proxy" });
        Assert.Contains(_journal.Entries, e => e is ServiceCreated { Name: "zapretgui" });
        Assert.Contains("RunBat:" + Path.Combine(_p.Scripts, "kur.bat"), _ops.Calls);
    }

    [Fact]
    public async Task Install_when_already_installed_throws()
    {
        var inst = Make();
        await inst.InstallAsync(new AppSettings(), NoProgress, default);
        var ex = await Assert.ThrowsAsync<InstallException>(() => inst.InstallAsync(new AppSettings(), NoProgress, default));
        Assert.Equal("Zaten kurulu; Uygula'yı kullanın.", ex.Message);
    }

    [Fact]
    public async Task Service_not_running_after_kur_throws()
    {
        _ops.ServiceStates["zapretgui"] = "STOPPED";
        _ops.BatResult = new(1, "sc hatası XYZ");
        var ex = await Assert.ThrowsAsync<InstallException>(() => Make().InstallAsync(new AppSettings(), NoProgress, default));
        Assert.Contains("sc hatası XYZ", ex.Message);
        Assert.Equal(10, _ops.Calls.Count(c => c == "ServiceState:zapretgui"));
    }

    [Fact]
    public async Task Dnscrypt_not_running_aborts_before_dns_change()
    {
        _ops.ServiceStates["dnscrypt-proxy"] = "STOPPED";
        await Assert.ThrowsAsync<InstallException>(() => Make().InstallAsync(new AppSettings(), NoProgress, default));
        Assert.DoesNotContain(_ops.Calls, c => c.StartsWith("SetDnsLocal") || c == "CaptureDns");
        Assert.Equal(10, _ops.Calls.Count(c => c == "ServiceState:dnscrypt-proxy"));
    }

    [Fact]
    public async Task Apply_toggling_dnscrypt_off_reverts_stale_service_without_dns()
    {
        var inst = Make();
        _journal.Record(new ServiceCreated("zapretgui"));
        _journal.Record(new ServiceCreated("dnscrypt-proxy"));
        await inst.ApplyAsync(new AppSettings { DnsCrypt = false }, NoProgress, default);
        Assert.DoesNotContain(_journal.Entries, e => e is ServiceCreated { Name: "dnscrypt-proxy" });
        Assert.Contains("DeleteService:dnscrypt-proxy", _ops.Calls);
    }

    [Fact]
    public async Task Apply_toggling_dnscrypt_on_reuses_existing_service()
    {
        var inst = Make();
        _journal.Record(new ServiceCreated("zapretgui"));
        _journal.Record(new ServiceCreated("dnscrypt-proxy"));
        await inst.ApplyAsync(new AppSettings { DnsCrypt = true }, NoProgress, default);
        Assert.DoesNotContain(_ops.Calls, c => c.StartsWith("Fetch") || c.StartsWith("InstallDnsCrypt"));
        Assert.Contains("SetDnsLocal:3", _ops.Calls);
        Assert.Equal(2, _journal.Entries.Count(e => e is DnsChanged));
    }

    [Fact]
    public async Task Apply_when_not_installed_throws()
    {
        var ex = await Assert.ThrowsAsync<InstallException>(() => Make().ApplyAsync(new AppSettings(), NoProgress, default));
        Assert.Equal("Önce Kur'u kullanın.", ex.Message);
        Assert.Empty(_ops.Calls);
    }

    private void MarkInstalled(bool withDns = false)
    {
        _journal.Record(new ServiceCreated("zapretgui"));
        if (!withDns) return;
        _journal.Record(new ServiceCreated("dnscrypt-proxy"));
        foreach (var d in _ops.DnsSnapshot) _journal.Record(d);
    }

    [Fact]
    public async Task Apply_removes_running_service_and_waits_until_gone_before_kur()
    {
        MarkInstalled();
        _ops.LingerPolls = 3;
        await Make().ApplyAsync(new AppSettings { DnsCrypt = false }, NoProgress, default);

        var del = _ops.Calls.IndexOf("DeleteService:zapretgui");
        var kur = _ops.Calls.IndexOf("RunBat:" + Path.Combine(_p.Scripts, "kur.bat"));
        Assert.True(del >= 0 && kur > del);
        Assert.True(_ops.Calls.Skip(del).Take(kur - del).Count(c => c == "ServiceState:zapretgui") >= 4);
    }

    [Fact]
    public async Task Apply_aborts_without_kur_when_old_service_never_disappears()
    {
        MarkInstalled();
        _ops.RealisticServices = false;
        _ops.ServiceStates["zapretgui"] = "STOP_PENDING";
        var ex = await Assert.ThrowsAsync<InstallException>(() => Make().ApplyAsync(new AppSettings { DnsCrypt = false }, NoProgress, default));
        Assert.Contains("silinmeyi bekliyor", ex.Message);
        Assert.DoesNotContain(_ops.Calls, c => c.StartsWith("RunBat:"));
        Assert.Contains(_journal.Entries, e => e is ServiceCreated { Name: "zapretgui" });
    }

    [Fact]
    public async Task Apply_when_service_missing_skips_delete()
    {
        MarkInstalled();
        _ops.ServiceStates.Remove("zapretgui");
        await Make().ApplyAsync(new AppSettings { DnsCrypt = false }, NoProgress, default);
        Assert.DoesNotContain("DeleteService:zapretgui", _ops.Calls);
    }

    [Fact]
    public async Task Dns_not_resolving_aborts_before_any_adapter_change()
    {
        _ops.ResolveFailures = 1000;
        var ex = await Assert.ThrowsAsync<InstallException>(() => Make().InstallAsync(new AppSettings(), NoProgress, default));
        Assert.Contains("DNS değiştirilmedi", ex.Message);
        Assert.Equal(10, _ops.Calls.Count(c => c == "LocalDnsResolves"));
        Assert.DoesNotContain(_ops.Calls, c => c == "CaptureDns" || c.StartsWith("SetDnsLocal"));
        Assert.DoesNotContain(_journal.Entries, e => e is DnsChanged);
        Assert.Contains(_journal.Entries, e => e is ServiceCreated { Name: "dnscrypt-proxy" });
    }

    [Fact]
    public async Task Dns_resolving_after_brief_retry_proceeds()
    {
        _ops.ResolveFailures = 3;
        await Make().InstallAsync(new AppSettings(), NoProgress, default);
        Assert.Equal(4, _ops.Calls.Count(c => c == "LocalDnsResolves"));
        Assert.Contains("SetDnsLocal:3", _ops.Calls);
    }

    [Fact]
    public async Task Dns_retry_after_resolve_failure_reuses_service_and_succeeds()
    {
        var inst = Make();
        _ops.ResolveFailures = 1000;
        await Assert.ThrowsAsync<InstallException>(() => inst.InstallAsync(new AppSettings(), NoProgress, default));
        _ops.ResolveFailures = 0;
        _ops.Calls.Clear();
        await inst.InstallAsync(new AppSettings(), NoProgress, default);
        Assert.DoesNotContain(_ops.Calls, c => c.StartsWith("InstallDnsCrypt"));
        Assert.Contains("SetDnsLocal:3", _ops.Calls);
    }

    [Fact]
    public async Task Install_blocked_while_delete_on_reboot_pending()
    {
        _ops.PendingDelete = true;
        var ex = await Assert.ThrowsAsync<InstallException>(() => Make().InstallAsync(new AppSettings(), NoProgress, default));
        Assert.Contains("Önce bilgisayarı yeniden başlatın", ex.Message);
        Assert.Equal(new[] { "HasPendingDeleteUnder:" + _p.Root }, _ops.Calls);
        Assert.Empty(_journal.Entries);
        Assert.False(Directory.Exists(_p.Root));
    }

    [Fact]
    public async Task Uninstall_stops_zapretgui_before_deleting_windivert()
    {
        var inst = Make();
        await inst.InstallAsync(new AppSettings(), NoProgress, default);
        _ops.Calls.Clear();
        inst.Uninstall();
        Assert.True(_ops.Calls.IndexOf("DeleteService:zapretgui") < _ops.Calls.IndexOf("DeleteService:WinDivert"));
    }

    [Fact]
    public async Task Uninstall_reports_reboot_pending_honestly()
    {
        var inst = Make();
        await inst.InstallAsync(new AppSettings(), NoProgress, default);
        _ops.DeleteScheduledOnly = true;
        var report = inst.Uninstall();
        Assert.True(report.RebootPending);
        Assert.DoesNotContain(report.Done, d => d.StartsWith("Klasör silindi"));
        Assert.Contains(report.Done, d => d.Contains("yeniden başlatmada silinecek") && d.Contains("Kur'a basmayın"));
    }

    [Fact]
    public async Task Stop_async_waits_until_service_stopped()
    {
        _ops.StateSequences["zapretgui"] = new Queue<string?>(new[] { "RUNNING", "STOP_PENDING", "STOP_PENDING", "STOPPED" });
        await Make().StopAsync();
        Assert.Equal("STOPPED", _ops.ServiceStates["zapretgui"]);
        Assert.Equal(4, _ops.Calls.Count(c => c == "ServiceState:zapretgui"));
        Assert.Contains("RunBat:" + Path.Combine(_p.Scripts, "durdur.bat"), _ops.Calls);
    }

    [Fact]
    public async Task Stop_async_throws_if_service_keeps_running()
    {
        _ops.ServiceStates["zapretgui"] = "STOP_PENDING";
        var ex = await Assert.ThrowsAsync<InstallException>(() => Make().StopAsync());
        Assert.Contains("durmadı", ex.Message);
    }

    [Fact]
    public async Task Apply_dns_off_with_failed_restore_keeps_resolver_and_throws()
    {
        MarkInstalled(withDns: true);
        _ops.ThrowOn.Add("RestoreDns:4");
        var ex = await Assert.ThrowsAsync<InstallException>(() => Make().ApplyAsync(new AppSettings { DnsCrypt = false }, NoProgress, default));
        Assert.Contains("DNS geri yükleme", ex.Message);
        Assert.DoesNotContain("DeleteService:dnscrypt-proxy", _ops.Calls);
        Assert.Contains(_journal.Entries, e => e is ServiceCreated { Name: "dnscrypt-proxy" });
        Assert.Contains(_journal.Entries, e => e is DnsChanged { IfIndex: 4 });
        Assert.DoesNotContain(_journal.Entries, e => e is DnsChanged { IfIndex: 3 });
        Assert.DoesNotContain(_ops.Calls, c => c.StartsWith("RunBat:"));
    }
}
