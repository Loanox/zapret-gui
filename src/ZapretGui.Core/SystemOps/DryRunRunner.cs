namespace ZapretGui.Core.SystemOps;

public sealed class DryRunRunner : ICommandRunner
{
    public List<string> Log { get; } = new();

    public CommandResult Run(string file, string args, string? workDir = null)
    {
        Log.Add($"{file} {args}" + (workDir is null ? "" : $" (dizin: {workDir})"));
        return new CommandResult(0, "");
    }
}
