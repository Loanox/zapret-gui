using ZapretGui.Core;
using ZapretGui.Core.Probe;
using ZapretGui.Core.Settings;
using ZapretGui.Core.Strategy;

namespace ZapretGui.Core.Tests;

public class AutoFinderTests
{
    // Argümanlar yalnız ses/QUIC/kapsama bağlı; testlerdeki S(...) ayarlarıyla aynı.
    private static readonly AppSettings Base = new() { Groups = [SiteGroup.Steam] };

    private sealed class FakeRunner(AppSettings settings) : IStrategyRunner
    {
        private readonly Dictionary<string, string> _idByArgs = PresetCatalog.All.Concat(StrategyMatrix.Deep())
            .GroupBy(p => string.Join(" ", ArgumentBuilder.Build(settings, p, Paths.Default)))
            .ToDictionary(g => g.Key, g => g.First().Id);
        public int Starts, Disposed;
        public string? Active; // aday id'si, çalışan yoksa null
        public List<string> Started = [];
        public HashSet<string> Throwing = [];
        public IDisposable Start(IReadOnlyList<string> args)
        {
            var id = _idByArgs[string.Join(" ", args)];
            Starts++;
            Started.Add(id);
            if (Throwing.Contains(id)) throw new InvalidOperationException("winws başlatılamadı");
            Active = id;
            return new Handle(this);
        }
        private sealed class Handle(FakeRunner r) : IDisposable
        {
            public void Dispose() { r.Disposed++; r.Active = null; }
        }
    }

    private sealed class FakeProbe(FakeRunner runner, Func<string?, string, bool> open) : IProbe
    {
        public bool Internet = true;
        public Task<bool> CheckAsync(Uri target, CancellationToken ct) =>
            Task.FromResult(AutoFinder.ControlTargets.Contains(target) ? Internet : open(runner.Active, target.ToString()));
    }

    private sealed class ListProgress : IProgress<FindProgress>
    {
        public List<FindProgress> Items = [];
        public void Report(FindProgress v) => Items.Add(v);
    }

    private static AppSettings S(params SiteGroup[] g) => new() { Groups = [.. g], PresetId = "vodafone-1" };

    private static (AutoFinder f, FakeRunner r) Make(Func<string?, string, bool> open)
    {
        var r = new FakeRunner(Base);
        return (new AutoFinder(r, new FakeProbe(r, open)), r);
    }

    private static Task<FindResult> Find(AutoFinder f, AppSettings s, bool deep, IProgress<FindProgress>? pr = null,
        CancellationToken ct = default, bool skipPresets = false) =>
        f.FindAsync(s, Paths.Default, deep, pr, ct, skipPresets);

    private static readonly int PresetCount = PresetCatalog.All.Count;

    [Fact]
    public async Task No_block_when_everything_opens_without_zapret()
    {
        var (f, r) = Make((_, _) => true);
        var res = await Find(f, S(SiteGroup.Discord), deep: true);
        Assert.True(res.NoBlock);
        Assert.Null(res.Best);
        Assert.Equal(0, r.Starts);
    }

    [Fact]
    public async Task Stops_at_first_full_preset_pass_without_matrix()
    {
        var (f, r) = Make((a, _) => a == "genel-1");
        var res = await Find(f, S(SiteGroup.Discord, SiteGroup.Steam), deep: true);
        Assert.Equal("genel-1", res.Best!.Id);
        Assert.True(res.Complete);
        Assert.Equal(3, res.Passed);
        Assert.Empty(res.NotOpened);
        Assert.DoesNotContain(r.Started, id => id.StartsWith("deep-"));
        Assert.Equal(r.Starts, r.Disposed);
    }

    [Fact]
    public async Task Matrix_used_when_no_preset_works_and_stops_at_first_full_pass()
    {
        var target = StrategyMatrix.Deep().First(p => p.Method == "fake" && p.Ttl == 7);
        var (f, r) = Make((a, _) => a == target.Id);
        var res = await Find(f, S(SiteGroup.Discord, SiteGroup.Steam), deep: true);
        Assert.Equal(target.Id, res.Best!.Id);
        Assert.True(res.Complete);
        Assert.Equal(target.Id, r.Started[^1]);
        Assert.True(r.Started.Count > PresetCount);
        Assert.Equal(r.Starts, r.Disposed);
    }

    [Fact]
    public async Task Matrix_skipped_when_deep_false()
    {
        var (f, r) = Make((_, _) => false);
        var res = await Find(f, S(SiteGroup.Steam), deep: false);
        Assert.Equal(PresetCount, r.Starts);
        Assert.Null(res.Best);
        Assert.False(res.Complete);
        Assert.Single(res.NotOpened);
    }

    [Fact]
    public async Task SkipPresets_goes_straight_to_matrix()
    {
        var (f, r) = Make((_, _) => false);
        await Find(f, S(SiteGroup.Steam), deep: true, skipPresets: true);
        // Hazır ayarla aynı argümanlı adaylar eşleme gereği hazır ayar id'siyle görünür; sayı tüm matrisi kapsamalı.
        Assert.Equal(StrategyMatrix.Deep().Count, r.Starts);
    }

    [Fact]
    public async Task Partial_best_is_returned_incomplete_with_unopened_sites()
    {
        var best = StrategyMatrix.Deep()[10];
        var other = StrategyMatrix.Deep()[3];
        var (f, _) = Make((a, t) =>
            a == best.Id ? t.Contains("discord") :
            a == other.Id ? t.Contains("discord.com") : false);
        var res = await Find(f, S(SiteGroup.Discord, SiteGroup.Steam), deep: true);
        Assert.Equal(best.Id, res.Best!.Id);
        Assert.False(res.Complete);
        Assert.False(res.NoBlock);
        Assert.Equal(2, res.Passed);
        Assert.Equal(3, res.Total);
        Assert.Equal([new Uri("https://steamcommunity.com/")], res.NotOpened);
    }

    [Fact]
    public async Task Baseline_open_targets_excluded()
    {
        var (f, _) = Make((a, t) => t.Contains("steamcommunity") || a == "vodafone-2");
        var res = await Find(f, S(SiteGroup.Discord, SiteGroup.Steam), deep: false);
        Assert.Equal("vodafone-2", res.Best!.Id);
        Assert.Equal(2, res.Total);
        Assert.True(res.Complete);
    }

    [Fact]
    public async Task Start_failure_scores_zero_and_continues()
    {
        var (f, r) = Make((a, _) => a == "telekom");
        r.Throwing.Add("vodafone-1");
        var res = await Find(f, S(SiteGroup.Steam), deep: false);
        Assert.Equal("telekom", res.Best!.Id);
        Assert.Contains(res.All, x => x.PresetId == "vodafone-1" && x.Passed == 0);
    }

    [Fact]
    public async Task Cancel_disposes_runner_and_throws()
    {
        using var cts = new CancellationTokenSource();
        var r = new FakeRunner(Base);
        var probe = new CancelProbe(r, cts);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Find(new AutoFinder(r, probe), S(SiteGroup.Steam), deep: true, ct: cts.Token));
        Assert.True(r.Starts > 0);
        Assert.Equal(r.Starts, r.Disposed);
        Assert.Null(r.Active);
    }

    private sealed class CancelProbe(FakeRunner r, CancellationTokenSource cts) : IProbe
    {
        public Task<bool> CheckAsync(Uri target, CancellationToken ct)
        {
            if (AutoFinder.ControlTargets.Contains(target)) return Task.FromResult(true);
            if (r.Active != null) { cts.Cancel(); ct.ThrowIfCancellationRequested(); }
            return Task.FromResult(false);
        }
    }

    [Fact]
    public async Task Progress_total_is_presets_plus_distinct_matrix()
    {
        var (f, _) = Make((_, _) => false);
        var pr = new ListProgress();
        await Find(f, S(SiteGroup.Steam), deep: true, pr);
        var expected = PresetCount + StrategyMatrix.Deep().Count(m =>
            !PresetCatalog.All.Any(p => string.Join(" ", ArgumentBuilder.Build(Base, p, Paths.Default)) ==
                                        string.Join(" ", ArgumentBuilder.Build(Base, m, Paths.Default))));
        Assert.All(pr.Items, x => Assert.Equal(expected, x.Total));
        Assert.Contains(pr.Items, x => x.Phase == "Hazır ayarlar");
        Assert.Contains(pr.Items, x => x.Phase == "Derin tarama");
        Assert.Equal(expected, pr.Items.Last().Done);
        Assert.True(expected > PresetCount);
    }

    [Fact]
    public async Task Callers_settings_are_not_modified_and_custom_does_not_override_candidates()
    {
        var s = S(SiteGroup.Steam);
        s.Custom = new CustomStrategy("fake", Ttl: 1);
        var (f, r) = Make((a, _) => a == "genel-1");
        var res = await Find(f, s, deep: false);
        Assert.Equal("genel-1", res.Best!.Id);
        Assert.NotNull(s.Custom);
    }

    [Fact]
    public async Task No_internet_when_nothing_opens_even_control_sites()
    {
        var r = new FakeRunner(Base);
        var probe = new FakeProbe(r, (_, _) => false) { Internet = false };
        var res = await Find(new AutoFinder(r, probe), S(SiteGroup.Steam), deep: true);
        Assert.Equal(FindStop.NoInternet, res.Stop);
        Assert.Equal(0, r.Starts);
    }

    [Fact]
    public async Task Stops_after_patience_with_partial_result_in_auto_mode()
    {
        // Üçüncü hazır ayar tek siteyi açar; sonrası iyileşmez.
        var (f, r) = Make((a, t) => a == PresetCatalog.All[2].Id && t.Contains("discord.com"));
        var res = await Find(f, S(SiteGroup.Discord, SiteGroup.Steam), deep: true);
        Assert.Equal(FindStop.NoImprovement, res.Stop);
        Assert.Equal(PresetCatalog.All[2].Id, res.Best!.Id);
        Assert.False(res.Complete);
        Assert.Equal(PresetCount + AutoFinder.Patience, r.Starts);
    }

    [Fact]
    public async Task Explicit_deep_scan_does_not_use_patience()
    {
        var (f, r) = Make((a, t) => a == PresetCatalog.All[2].Id && t.Contains("discord.com"));
        // Hazır ayarlar atlanınca partial kazanan yok; matristeki ilk aday tek siteyi açsın.
        var first = StrategyMatrix.Deep()[3];
        (f, r) = Make((a, t) => a == first.Id && t.Contains("discord.com"));
        var res = await Find(f, S(SiteGroup.Discord, SiteGroup.Steam), deep: true, skipPresets: true);
        Assert.Equal(FindStop.None, res.Stop);
        Assert.Equal(StrategyMatrix.Deep().Count, r.Starts);
    }

    [Fact]
    public async Task Never_started_winws_stops_after_three_failures()
    {
        var (f, r) = Make((_, _) => false);
        r.Throwing = [.. PresetCatalog.All.Concat(StrategyMatrix.Deep()).Select(p => p.Id)];
        var res = await Find(f, S(SiteGroup.Steam), deep: true);
        Assert.Equal(FindStop.StartFailed, res.Stop);
        Assert.Equal(AutoFinder.MaxStartFailures, r.Starts);
        Assert.Contains("winws", res.Detail);
    }

    [Fact]
    public async Task HttpsProbe_true_for_full_body_false_for_exception()
    {
        var ok = new HttpsProbe(new StubHandler(_ => new HttpResponseMessage(System.Net.HttpStatusCode.Forbidden)
            { Content = new ByteArrayContent(new byte[50_000]) }));
        Assert.True(await ok.CheckAsync(new Uri("https://x.test/"), default));
        var bad = new HttpsProbe(new StubHandler(_ => throw new HttpRequestException("reset")));
        Assert.False(await bad.CheckAsync(new Uri("https://x.test/"), default));
    }

    [Fact]
    public async Task Each_probe_requests_connection_close()
    {
        var seen = new List<bool>();
        var probe = new HttpsProbe(new StubHandler(r =>
        {
            seen.Add(r.Headers.ConnectionClose == true);
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[10]) };
        }));
        await probe.CheckAsync(new Uri("https://x.test/"), default);
        await probe.CheckAsync(new Uri("https://y.test/"), default);
        Assert.Equal([true, true], seen);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> f) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) =>
            Task.FromResult(f(r));
    }
}
