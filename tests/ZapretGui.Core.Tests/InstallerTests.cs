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
            "ConflictingWinDivertServices",
            "AddDefenderExclusion:" + _p.Root,
            "HasDefenderExclusion:" + _p.Root,
            "Fetch:engine",
            "Fetch:dns",
            "InstallDnsCrypt:" + _p.Dns,
            "CaptureDns",
            "SetDnsLocal:3",
            "SetDnsLocal:4",
            "RunBat:" + Path.Combine(_p.Scripts, "kur.bat"),
        }, calls);
        Assert.Equal(new[]
        {
            "FilesCreated", "DefenderExclusionAdded", "ServiceCreated", "DnsChanged", "DnsChanged",
            "ServiceCreated", "WinDivertUsed",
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
        Assert.Equal(new[] { "ConflictingWinDivertServices" }, _ops.Calls);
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
}
