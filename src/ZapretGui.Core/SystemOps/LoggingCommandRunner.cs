using System.Diagnostics;
using ZapretGui.Core.Logging;

namespace ZapretGui.Core.SystemOps;

/// <summary>Çalışan her dış komutu tam komut satırıyla (KOMUT), çıktısını ve çıkış kodunu (ÇIKTI) kayda yazar.</summary>
public sealed class LoggingCommandRunner(ICommandRunner inner, ILog log) : ICommandRunner
{
    public CommandResult Run(string file, string args, string? workDir = null)
    {
        if (LogScope.IsQuiet) return inner.Run(file, args, workDir);
        log.Command($"{file} {args}" + (workDir is null ? "" : $"   (dizin: {workDir})"));
        var clock = Stopwatch.StartNew();
        CommandResult r;
        try { r = inner.Run(file, args, workDir); }
        catch (Exception e)
        {
            log.Error($"{file} çalıştırılamadı: {e.Message}");
            throw;
        }
        if (r.Output.Length > 0) log.Output(r.Output);
        log.Output($"çıkış kodu {r.ExitCode} ({clock.ElapsedMilliseconds} ms)");
        return r;
    }
}
