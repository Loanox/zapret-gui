using ZapretGui.Core.Download;
using ZapretGui.Core.Install;
using ZapretGui.Core.Journal;
using ZapretGui.Core.Probe;
using ZapretGui.Core.Settings;
using ZapretGui.Core.Strategy;
using ZapretGui.Core.Tests.Fakes;

namespace ZapretGui.Core.Tests;

public class AutoSetupTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zga-" + Guid.NewGuid().ToString("N"));
    private readonly Paths _p;
    private readonly FakeSystemOps _ops = new();
    private readonly ChangeJournal _journal;
    private readonly Net _net = new();

    public AutoSetupTests()
    {
        _p = new Paths(Path.Combine(_dir, "ZapretGUI"));
        _journal = new ChangeJournal(_p.JournalFile);
        _journal.Record(new ServiceCreated("zapretgui"));
        _ops.ServiceStates["zapretgui"] = "RUNNING";
    }

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private sealed class NoFetch : IArtifactFetcher
    {
        public Task FetchAsync(Artifact a, string downloadDir, string targetDir, CancellationToken ct) => Task.CompletedTask;
    }

    /// <summary>Sahte ağ: <c>Open</c> verilen argüman listesini kabul ederse tüm (ya da seçili) siteler açılır.</summary>
    private sealed class Net
    {
        public IReadOnlyList<string>? Active;
        public Func<IReadOnlyList<string>?, string, bool> Open = (_, _) => false;
        public CancellationTokenSource? CancelOnStart;
        public bool Internet = true;
        public Exception? StartThrows;
    }

    private sealed class Runner(Net n) : IStrategyRunner
    {
        public IDisposable Start(IReadOnlyList<string> args)
        {
            if (n.StartThrows is not null) throw n.StartThrows;
            n.Active = args;
            n.CancelOnStart?.Cancel();
            return new H(n);
        }
        private sealed class H(Net n) : IDisposable { public void Dispose() => n.Active = null; }
    }

    private sealed class Probe(Net n) : IProbe
    {
        public Task<bool> CheckAsync(Uri t, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (AutoFinder.ControlTargets.Contains(t)) return Task.FromResult(n.Internet);
            return Task.FromResult(n.Open(n.Active, t.ToString()));
        }
    }

    private AutoSetup Make()
    {
        var installer = new Installer(_p, _ops, new NoFetch(), _journal, _ => Task.CompletedTask);
        return new AutoSetup(new AutoFinder(new Runner(_net), new Probe(_net)), installer, _p);
    }

    private static AppSettings S(params SiteGroup[] g) =>
        new() { Groups = [.. g], DnsCrypt = false, Custom = new CustomStrategy("fake", Ttl: 9) };

    private static readonly IProgress<string> Log = new Progress<string>();
    private string Bat(string n) => "RunBat:" + Path.Combine(_p.Scripts, n);

    private Task<AutoSetupResult> Run(AppSettings s, bool deep = true, Func<FindResult, Task<bool>>? confirm = null,
        CancellationToken ct = default, bool installed = true)
    {
        _ops.StateSequences["zapretgui"] = new Queue<string?>(["STOPPED"]);
        return Make().RunAsync(s, installed, deep, false, confirm ?? (_ => Task.FromResult(true)), null, Log, ct);
    }

    private static bool HasArg(IReadOnlyList<string>? a, string x) => a?.Contains(x) == true;

    [Fact]
    public async Task Matrix_hit_is_saved_as_custom_and_applied()
    {
        _net.Open = (a, _) => HasArg(a, "--dpi-desync-ttl=7") && HasArg(a, "--dpi-desync=fake");
        var res = await Run(S(SiteGroup.Discord));
        Assert.Equal(AutoSetupOutcome.AppliedFull, res.Outcome);
        var saved = SettingsStore.Load(_p.SettingsFile);
        Assert.Equal(7, saved.Custom!.Ttl);
        Assert.Equal("fake", saved.Custom.Method);
        Assert.StartsWith("Tarama ile bulundu: ", saved.CustomNote);
        Assert.Contains(Bat("kur.bat"), _ops.Calls);
    }

    [Fact]
    public async Task Preset_hit_selects_preset_and_clears_custom()
    {
        _net.Open = (a, _) => HasArg(a, "--dpi-desync-ttl=4") && HasArg(a, "--dpi-desync=fake");
        var res = await Run(S(SiteGroup.Discord));
        Assert.Equal(AutoSetupOutcome.AppliedFull, res.Outcome);
        var saved = SettingsStore.Load(_p.SettingsFile);
        Assert.Null(saved.Custom);
        Assert.Null(saved.CustomNote);
        Assert.Equal("telekom", saved.PresetId);
    }

    [Fact]
    public async Task Nothing_found_restarts_service_and_keeps_old_settings()
    {
        var res = await Run(S(SiteGroup.Discord));
        Assert.Equal(AutoSetupOutcome.NothingFound, res.Outcome);
        Assert.Contains("Eski ayar korundu", res.Message);
        Assert.Contains(Bat("baslat.bat"), _ops.Calls);
        Assert.DoesNotContain(Bat("kur.bat"), _ops.Calls);
        Assert.False(File.Exists(_p.SettingsFile));
    }

    [Fact]
    public async Task No_block_stops_scan_and_changes_nothing()
    {
        _net.Open = (_, _) => true;
        var res = await Run(S(SiteGroup.Discord));
        Assert.Equal(AutoSetupOutcome.NoBlock, res.Outcome);
        Assert.Contains(Bat("baslat.bat"), _ops.Calls);
        Assert.DoesNotContain(Bat("kur.bat"), _ops.Calls);
        Assert.False(File.Exists(_p.SettingsFile));
    }

    [Fact]
    public async Task Cancel_restarts_service()
    {
        using var cts = new CancellationTokenSource();
        _net.CancelOnStart = cts;
        var res = await Run(S(SiteGroup.Discord), ct: cts.Token);
        Assert.Equal(AutoSetupOutcome.Cancelled, res.Outcome);
        Assert.True(res.ServiceRunning);
        Assert.Contains("eski haliyle çalışıyor", res.Message);
        Assert.Contains(Bat("baslat.bat"), _ops.Calls);
        Assert.Null(_net.Active);
        Assert.False(File.Exists(_p.SettingsFile));
    }

    private static bool OnlyDiscordCom(IReadOnlyList<string>? a, string t) =>
        HasArg(a, "--dpi-desync-ttl=7") && HasArg(a, "--dpi-desync=fake") && t.Contains("discord.com");

    [Fact]
    public async Task Partial_declined_keeps_old_and_names_unopened_sites()
    {
        _net.Open = OnlyDiscordCom;
        FindResult? asked = null;
        var res = await Run(S(SiteGroup.Discord), confirm: r => { asked = r; return Task.FromResult(false); });
        Assert.Equal(AutoSetupOutcome.Declined, res.Outcome);
        Assert.Equal(["gateway.discord.gg"], asked!.NotOpened.Select(u => u.Host));
        Assert.False(asked.Complete);
        Assert.Contains(Bat("baslat.bat"), _ops.Calls);
        Assert.DoesNotContain(Bat("kur.bat"), _ops.Calls);
        Assert.False(File.Exists(_p.SettingsFile));
    }

    [Fact]
    public async Task Partial_accepted_applies_and_reports_unopened()
    {
        _net.Open = OnlyDiscordCom;
        var res = await Run(S(SiteGroup.Discord));
        Assert.Equal(AutoSetupOutcome.AppliedPartial, res.Outcome);
        Assert.Contains("gateway.discord.gg", res.Message);
        Assert.Equal(7, SettingsStore.Load(_p.SettingsFile).Custom!.Ttl);
    }

    [Fact]
    public async Task Stop_failure_still_restores_service()
    {
        _ops.ServiceStates["zapretgui"] = "STOP_PENDING";
        var setup = Make();
        await Assert.ThrowsAsync<InstallException>(() =>
            setup.RunAsync(S(SiteGroup.Discord), true, true, false, _ => Task.FromResult(true), null, Log, default));
        Assert.Contains(Bat("baslat.bat"), _ops.Calls);
    }

    [Fact]
    public async Task Restore_failure_is_reported_truthfully()
    {
        _ops.RealisticServices = false; // baslat.bat servisi RUNNING yapmaz
        _net.Open = (_, _) => true;
        _ops.ServiceStates["zapretgui"] = "STOPPED";
        var res = await Make().RunAsync(S(SiteGroup.Discord), true, true, false, _ => Task.FromResult(true), null, Log, default);
        Assert.Equal(AutoSetupOutcome.NoBlock, res.Outcome);
        Assert.False(res.ServiceRunning);
        Assert.Contains("KAPALI olabilir", res.Message);
        Assert.DoesNotContain("eski haliyle çalışıyor", res.Message);
    }

    [Fact]
    public async Task Partial_question_is_asked_after_service_is_restored()
    {
        _net.Open = OnlyDiscordCom;
        var calls = -1;
        await Run(S(SiteGroup.Discord), confirm: _ =>
        {
            calls = _ops.Calls.Count(c => c == Bat("baslat.bat"));
            return Task.FromResult(false);
        });
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task No_internet_stops_without_scanning()
    {
        _net.Internet = false;
        var res = await Run(S(SiteGroup.Discord));
        Assert.Equal(AutoSetupOutcome.NoInternet, res.Outcome);
        Assert.Contains("İnternet bağlantısı yok", res.Message);
        Assert.Null(_net.Active);
        Assert.Contains(Bat("baslat.bat"), _ops.Calls);
        Assert.False(File.Exists(_p.SettingsFile));
    }

    [Fact]
    public async Task Winws_start_failures_stop_scan_with_clear_message()
    {
        _net.StartThrows = new InvalidOperationException("winws başlatılamadı (çıkış kodu 1)");
        var res = await Run(S(SiteGroup.Discord));
        Assert.Equal(AutoSetupOutcome.StartFailed, res.Outcome);
        Assert.Contains("WinDivert", res.Message);
        Assert.Contains("çıkış kodu 1", res.Message);
        Assert.Contains(Bat("baslat.bat"), _ops.Calls);
        Assert.False(File.Exists(_p.SettingsFile));
    }

    [Fact]
    public async Task Win32Exception_from_start_is_treated_as_start_failure()
    {
        _net.StartThrows = new System.ComponentModel.Win32Exception(2, "dosya yok");
        var res = await Run(S(SiteGroup.Discord));
        Assert.Equal(AutoSetupOutcome.StartFailed, res.Outcome);
    }

    [Fact]
    public async Task Apply_failure_restores_old_settings_and_rethrows()
    {
        _net.Open = (a, _) => HasArg(a, "--dpi-desync-ttl=4") && HasArg(a, "--dpi-desync=fake");
        _ops.ThrowOn.Add("DeleteService:zapretgui");
        await Assert.ThrowsAnyAsync<Exception>(() => Run(S(SiteGroup.Discord)));
        // Yeni ayar uygulanamadı: eski ayarla yeniden denendi (iki kez silme girişimi).
        Assert.True(_ops.Calls.Count(c => c == "DeleteService:zapretgui") >= 2);
    }

    [Fact]
    public async Task Not_installed_only_saves_settings()
    {
        _net.Open = (a, _) => HasArg(a, "--dpi-desync-ttl=7") && HasArg(a, "--dpi-desync=fake");
        var res = await Run(S(SiteGroup.Discord), installed: false);
        Assert.Equal(AutoSetupOutcome.AppliedFull, res.Outcome);
        Assert.Equal(7, SettingsStore.Load(_p.SettingsFile).Custom!.Ttl);
        Assert.DoesNotContain(Bat("durdur.bat"), _ops.Calls);
        Assert.DoesNotContain(Bat("kur.bat"), _ops.Calls);
    }
}

public class DryRunFlowTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zgd-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public async Task Dry_run_network_opens_only_at_a_matrix_candidate_and_flow_applies_it()
    {
        var paths = new Paths(Path.Combine(_dir, "ZapretGUI"));
        var ops = new FakeSystemOps();
        ops.ServiceStates["zapretgui"] = "RUNNING";
        ops.StateSequences["zapretgui"] = new Queue<string?>(["STOPPED"]);
        var journal = new ChangeJournal(paths.JournalFile);
        journal.Record(new ServiceCreated("zapretgui"));
        var installer = new Installer(paths, ops, new NoFetchDry(), journal, _ => Task.CompletedTask);

        var net = new ZapretGui.App.DryRun.DryRunNetwork();
        var started = new List<string>();
        var finder = new AutoFinder(new ZapretGui.App.DryRun.DryRunStrategyRunner(net, m => started.Add(m)),
            new ZapretGui.App.DryRun.DryRunProbe(net));
        var progress = new List<FindProgress>();
        var s = new AppSettings { Groups = [SiteGroup.Discord, SiteGroup.Steam], DnsCrypt = false };

        var res = await new AutoSetup(finder, installer, paths).RunAsync(s, true, true, false,
            _ => Task.FromResult(true), new SyncProgress<FindProgress>(progress.Add), new Progress<string>(), default);

        Assert.Equal(AutoSetupOutcome.AppliedFull, res.Outcome);
        Assert.Equal(7, SettingsStore.Load(paths.SettingsFile).Custom!.Ttl);
        Assert.True(started.Count > PresetCatalog.All.Count, "hazır ayarlar tutmamalı, matrise geçilmeli");
        Assert.Contains(progress, p => p.Phase == "Derin tarama");
        Assert.Contains(Path.Combine(paths.Scripts, "kur.bat"), string.Join("\n", ops.Calls));
    }

    private sealed class NoFetchDry : IArtifactFetcher
    {
        public Task FetchAsync(Artifact a, string downloadDir, string targetDir, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class SyncProgress<T>(Action<T> a) : IProgress<T>
    {
        public void Report(T v) => a(v);
    }
}
