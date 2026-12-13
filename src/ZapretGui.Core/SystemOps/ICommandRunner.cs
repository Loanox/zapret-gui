namespace ZapretGui.Core.SystemOps;

public record CommandResult(int ExitCode, string Output);

public interface ICommandRunner
{
    CommandResult Run(string file, string args, string? workDir = null);
}
