using System.Diagnostics;
using System.Text;

namespace ZapretGui.Core.SystemOps;

public sealed class ProcessRunner : ICommandRunner
{
    private const int TimeoutMs = 60_000;

    public CommandResult Run(string file, string args, string? workDir = null)
    {
        var psi = new ProcessStartInfo(file, args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        if (workDir is not null) psi.WorkingDirectory = workDir;

        var output = new StringBuilder();
        var sync = new object();
        void Append(string? line)
        {
            if (line is null) return;
            lock (sync) output.AppendLine(line);
        }

        using var p = new Process { StartInfo = psi };
        p.OutputDataReceived += (_, e) => Append(e.Data);
        p.ErrorDataReceived += (_, e) => Append(e.Data);
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();

        if (!p.WaitForExit(TimeoutMs))
        {
            try { p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            return new CommandResult(-1, "Zaman aşımı");
        }
        p.WaitForExit(); // asenkron çıktı okumalarının bitmesini bekle
        lock (sync) return new CommandResult(p.ExitCode, output.ToString().TrimEnd());
    }
}
