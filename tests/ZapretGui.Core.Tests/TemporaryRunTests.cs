using ZapretGui.Core.Probe;
using ZapretGui.Core.Settings;

namespace ZapretGui.Core.Tests;

public class TemporaryRunTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "zgui-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private sealed class FakeRunner : IStrategyRunner
    {
        public List<IReadOnlyList<string>> Started { get; } = [];
        public FakeProcess? Last { get; private set; }
        public Exception? FailWith { get; set; }

        public IDisposable Start(IReadOnlyList<string> args)
        {
            if (FailWith is not null) throw FailWith;
            Started.Add(args);
            return Last = new FakeProcess();
        }
    }

    private sealed class FakeProcess : IRunningProcess
    {
        public bool HasExited { get; set; }
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }

    [Fact]
    public void Start_runs_winws_with_service_arguments_and_own_lists()
    {
        var paths = new Paths(_root);
        var runner = new FakeRunner();
        var run = new TemporaryRun(runner, paths);
        var s = new AppSettings { Scope = Scope.ListedOnly };

        var args = run.Start(s);

        Assert.True(run.IsRunning);
        Assert.Equal(args, runner.Started.Single());
        Assert.Equal(Strategy.ArgumentBuilder.Build(s, Strategy.PresetCatalog.Get(s.PresetId), run.ListPaths), args);
        // Liste kurulu servisinkine değil, geçici klasöre yazılır.
        Assert.Contains(args, a => a == "--hostlist=" + Path.Combine(_root, "gecici", "lists", "secili.txt"));
        Assert.True(File.Exists(Path.Combine(_root, "gecici", "lists", "secili.txt")));
        Assert.False(Directory.Exists(paths.Lists));
    }

    [Fact]
    public void Stop_disposes_the_process_once()
    {
        var runner = new FakeRunner();
        var run = new TemporaryRun(runner, new Paths(_root));
        run.Start(new AppSettings());
        run.Stop();
        run.Stop();
        Assert.False(run.IsRunning);
        Assert.True(runner.Last!.Disposed);
    }

    [Fact]
    public void Start_failure_leaves_it_stopped_and_propagates()
    {
        var runner = new FakeRunner { FailWith = new InvalidOperationException("winws başlatılamadı (çıkış kodu 1)") };
        var run = new TemporaryRun(runner, new Paths(_root));
        var e = Assert.Throws<InvalidOperationException>(() => run.Start(new AppSettings()));
        Assert.Contains("çıkış kodu 1", e.Message);
        Assert.False(run.IsRunning);
    }

    [Fact]
    public void Second_start_while_running_is_rejected()
    {
        var run = new TemporaryRun(new FakeRunner(), new Paths(_root));
        run.Start(new AppSettings());
        Assert.Throws<InvalidOperationException>(() => run.Start(new AppSettings()));
    }

    [Fact]
    public void CheckExited_detects_a_crashed_process_and_clears_it()
    {
        var runner = new FakeRunner();
        var run = new TemporaryRun(runner, new Paths(_root));
        run.Start(new AppSettings());
        Assert.False(run.CheckExited());
        runner.Last!.HasExited = true;
        Assert.True(run.CheckExited());
        Assert.False(run.IsRunning);
        Assert.False(run.CheckExited());
    }
}
