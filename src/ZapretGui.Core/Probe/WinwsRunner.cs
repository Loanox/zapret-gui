using System.Diagnostics;

namespace ZapretGui.Core.Probe;

public sealed class WinwsRunner(Paths p) : IStrategyRunner
{
    public IDisposable Start(IReadOnlyList<string> args)
    {
        var psi = new ProcessStartInfo(p.WinwsExe)
        {
            WorkingDirectory = p.Engine,
            CreateNoWindow = true,
            UseShellExecute = false
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        var proc = Process.Start(psi) ?? throw new InvalidOperationException("winws başlatılamadı (çıkış kodu -1)");
        Thread.Sleep(1500);
        if (proc.HasExited)
        {
            var code = proc.ExitCode;
            proc.Dispose();
            throw new InvalidOperationException($"winws başlatılamadı (çıkış kodu {code})");
        }
        return new Handle(proc);
    }

    private sealed class Handle(Process proc) : IDisposable
    {
        public void Dispose()
        {
            try { if (!proc.HasExited) { proc.Kill(entireProcessTree: true); proc.WaitForExit(); } }
            catch (InvalidOperationException) { }
            proc.Dispose();
        }
    }
}
