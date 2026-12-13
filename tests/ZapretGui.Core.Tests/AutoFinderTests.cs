using ZapretGui.Core;
using ZapretGui.Core.Probe;
using ZapretGui.Core.Settings;
using ZapretGui.Core.Strategy;

namespace ZapretGui.Core.Tests;

public class AutoFinderTests
{
    private sealed class FakeRunner : IStrategyRunner
    {
        public int Starts, Disposed;
        public string? Active; // preset id currently running, null = none
        public HashSet<string> Throwing = [];
        public IDisposable Start(IReadOnlyList<string> args)
        {
            var preset = PresetCatalog.All.First(p =>
                ArgumentBuilder.Build(Settings, p, Paths.Default).SequenceEqual(args));
            Starts++;
            if (Throwing.Contains(preset.Id)) throw new InvalidOperationException("winws başlatılamadı");
            Active = preset.Id;
            return new Handle(this);
        }
        public AppSettings Settings = new();
        private sealed class Handle(FakeRunner r) : IDisposable
        {
            public void Dispose() { r.Disposed++; r.Active = null; }
        }
    }

    private sealed class FakeProbe(FakeRunner runner, Func<string?, string, bool> open) : IProbe
    {
        public Task<bool> CheckAsync(Uri target, CancellationToken ct) =>
            Task.FromResult(open(runner.Active, target.ToString()));
    }

    private static AppSettings S(params SiteGroup[] g) => new() { Groups = [.. g], PresetId = "vodafone-1" };

    private static (AutoFinder f, FakeRunner r) Make(AppSettings s, Func<string?, string, bool> open)
    {
        var r = new FakeRunner { Settings = s };
        return (new AutoFinder(r, new FakeProbe(r, open)), r);
    }

    private static readonly IProgress<string> NoProgress = new Progress<string>();

    [Fact]
    public async Task Stops_at_first_full_pass()
    {
        var s = S(SiteGroup.Discord, SiteGroup.Steam);
        var (f, r) = Make(s, (a, _) => a == "genel-1");
        var res = await f.FindAsync(s, Paths.Default, NoProgress, default);
        Assert.Equal("genel-1", res.PresetId);
        Assert.Equal(3, res.Passed);
        Assert.Equal(3, res.Total);
        Assert.Equal(3, r.Starts);
    }

    [Fact]
    public async Task Falls_back_to_best_score()
    {
        var s = S(SiteGroup.Discord, SiteGroup.Steam);
        var (f, _) = Make(s, (a, t) => a switch
        {
            "telekom" => t.Contains("discord.com"),
            "guclu-1" => t.Contains("discord"),
            _ => false
        });
        var res = await f.FindAsync(s, Paths.Default, NoProgress, default);
        Assert.Equal("guclu-1", res.PresetId);
        Assert.Equal(2, res.Passed);
        Assert.Equal(3, res.Total);
        Assert.Equal(PresetCatalog.All.Count, res.All.Count);
    }

    [Fact]
    public async Task Baseline_open_targets_excluded()
    {
        var s = S(SiteGroup.Discord, SiteGroup.Steam);
        var (f, _) = Make(s, (a, t) => t.Contains("steamcommunity") || a == "vodafone-2");
        var res = await f.FindAsync(s, Paths.Default, NoProgress, default);
        Assert.Equal("vodafone-2", res.PresetId);
        Assert.Equal(2, res.Total);
        Assert.Equal(2, res.Passed);
    }

    [Fact]
    public async Task No_block_returns_total_zero()
    {
        var s = S(SiteGroup.Discord);
        var (f, r) = Make(s, (_, _) => true);
        var res = await f.FindAsync(s, Paths.Default, NoProgress, default);
        Assert.Equal("vodafone-1", res.PresetId);
        Assert.Equal(0, res.Total);
        Assert.Equal(0, res.Passed);
        Assert.Empty(res.All);
        Assert.Equal(0, r.Starts);
    }

    [Fact]
    public async Task Runner_disposed_after_each_preset()
    {
        var s = S(SiteGroup.Steam);
        var (f, r) = Make(s, (_, _) => false);
        await f.FindAsync(s, Paths.Default, NoProgress, default);
        Assert.Equal(PresetCatalog.All.Count, r.Starts);
        Assert.Equal(r.Starts, r.Disposed);
    }

    [Fact]
    public async Task Start_failure_scores_zero_and_continues()
    {
        var s = S(SiteGroup.Steam);
        var (f, r) = Make(s, (a, _) => a == "telekom");
        r.Throwing.Add("vodafone-1");
        var res = await f.FindAsync(s, Paths.Default, NoProgress, default);
        Assert.Equal("telekom", res.PresetId);
        Assert.Contains(res.All, x => x.PresetId == "vodafone-1" && x.Passed == 0);
    }

    [Fact]
    public async Task Cancel_disposes_runner()
    {
        var s = S(SiteGroup.Steam);
        using var cts = new CancellationTokenSource();
        var r = new FakeRunner { Settings = s };
        var probe = new CancelProbe(r, cts);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new AutoFinder(r, probe).FindAsync(s, Paths.Default, NoProgress, cts.Token));
        Assert.Equal(r.Starts, r.Disposed);
    }

    private sealed class CancelProbe(FakeRunner r, CancellationTokenSource cts) : IProbe
    {
        public Task<bool> CheckAsync(Uri target, CancellationToken ct)
        {
            if (r.Active != null) { cts.Cancel(); ct.ThrowIfCancellationRequested(); }
            return Task.FromResult(false);
        }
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
