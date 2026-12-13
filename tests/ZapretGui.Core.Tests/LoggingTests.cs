using ZapretGui.Core.Logging;
using ZapretGui.Core.Probe;
using ZapretGui.Core.Settings;
using ZapretGui.Core.SystemOps;
using ZapretGui.Core.Tests.Fakes;

namespace ZapretGui.Core.Tests;

public class LoggingTests
{
    private sealed class ListLog : ILog
    {
        public List<(LogLevel Level, string Text)> Items { get; } = [];
        public void Write(LogLevel level, string text) { lock (Items) Items.Add((level, text)); }
    }

    [Theory]
    [InlineData(LogLevel.Info, "BİLGİ")]
    [InlineData(LogLevel.Warn, "UYARI")]
    [InlineData(LogLevel.Error, "HATA")]
    [InlineData(LogLevel.Command, "KOMUT")]
    [InlineData(LogLevel.Output, "ÇIKTI")]
    public void Each_level_has_its_turkish_label(LogLevel level, string label) =>
        Assert.Equal(label, LogFormat.Label(level));

    [Fact]
    public void Line_has_time_aligned_label_and_text()
    {
        var t = new DateTime(2026, 12, 14, 9, 5, 7);
        Assert.Equal("[09:05:07] HATA  bir şey bozuldu", LogFormat.Line(t, LogLevel.Error, "bir şey bozuldu"));
        Assert.Equal("[09:05:07] KOMUT sc query x", LogFormat.Line(t, LogLevel.Command, "sc query x"));
    }

    [Fact]
    public void Multiline_text_splits_into_clean_nonempty_lines() =>
        Assert.Equal(["a", "b c", "d"], LogFormat.SplitLines("a\r\n\r\nb c\n  \nd\r\n"));

    [Fact]
    public void Runner_logs_full_command_output_and_exit_code()
    {
        var log = new ListLog();
        var inner = new ScriptedRunner().When("sc query zapretgui", 0, "SERVICE_NAME: zapretgui\r\n        STATE              : 4  RUNNING");
        var runner = new LoggingCommandRunner(inner, log);

        var r = runner.Run("sc", "query zapretgui");

        Assert.Equal(0, r.ExitCode);
        Assert.Equal((LogLevel.Command, "sc query zapretgui"), log.Items[0]);
        Assert.Contains(log.Items, i => i.Level == LogLevel.Output && i.Text.Contains("RUNNING"));
        Assert.Contains(log.Items, i => i.Level == LogLevel.Output && i.Text.StartsWith("çıkış kodu 0 ("));
    }

    [Fact]
    public void Runner_logs_working_directory_and_nonzero_exit_code()
    {
        var log = new ListLog();
        var runner = new LoggingCommandRunner(new ScriptedRunner().When("x.exe", 1060), log);
        runner.Run("x.exe", "-a", @"C:\d");
        Assert.Equal((LogLevel.Command, @"x.exe -a   (dizin: C:\d)"), log.Items[0]);
        Assert.Contains(log.Items, i => i.Text.StartsWith("çıkış kodu 1060"));
    }

    [Fact]
    public void Runner_logs_error_and_rethrows_when_command_cannot_start()
    {
        var log = new ListLog();
        var runner = new LoggingCommandRunner(new ThrowingRunner(), log);
        Assert.Throws<InvalidOperationException>(() => runner.Run("yok.exe", ""));
        Assert.Contains(log.Items, i => i.Level == LogLevel.Error && i.Text.Contains("yok.exe"));
    }

    private sealed class ThrowingRunner : ICommandRunner
    {
        public CommandResult Run(string file, string args, string? workDir = null) => throw new InvalidOperationException("bulunamadı");
    }

    private sealed class HostProbe(Func<string, bool> opens) : IProbe
    {
        public bool Active;
        public Task<bool> CheckAsync(Uri target, CancellationToken ct) =>
            Task.FromResult(AutoFinder.ControlTargets.Contains(target) || (Active && opens(target.Host)));
    }

    [Fact]
    public async Task Finder_logs_each_site_result_with_milliseconds_and_candidate_summary()
    {
        var log = new ListLog();
        var probe = new HostProbe(_ => true);
        var runner = new ActivatingRunner(probe);
        var finder = new AutoFinder(runner, probe, default, log);

        var res = await finder.FindAsync(new AppSettings { Groups = [SiteGroup.Steam] }, Paths.Default, deep: false, null, default);

        Assert.True(res.Complete);
        var texts = log.Items.Select(i => i.Text).ToList();
        Assert.Contains(texts, t => t.StartsWith("ölçüm: steamcommunity.com kesildi (") && t.EndsWith(" ms)"));
        Assert.Contains(texts, t => t.StartsWith("ölçüm: www.cloudflare.com açıldı ("));
        Assert.Contains(texts, t => t.StartsWith("deneme: steamcommunity.com açıldı ("));
        Assert.Contains(texts, t => t.StartsWith("Aday 1/") && t.Contains("Hazır ayarlar"));
        Assert.Contains(texts, t => t == "Sonuç: 1/1 engelli site açıldı.");
        Assert.All(log.Items.Where(i => i.Text.StartsWith("ölçüm:") || i.Text.StartsWith("deneme:")), i => Assert.Equal(LogLevel.Output, i.Level));
    }

    // Aday başlayınca probe "açık" olur (zapret etkin), baseline'da kapalı.
    private sealed class ActivatingRunner(HostProbe probe) : IStrategyRunner
    {
        public IDisposable Start(IReadOnlyList<string> args)
        {
            probe.Active = true;
            return new Off(probe);
        }
        private sealed class Off(HostProbe p) : IDisposable { public void Dispose() => p.Active = false; }
    }
}
