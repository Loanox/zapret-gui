using ZapretGui.Core.SystemOps;

namespace ZapretGui.Core.Tests.Fakes;

public sealed class ScriptedRunner : ICommandRunner
{
    public List<string> Calls { get; } = new();
    public List<string?> WorkDirs { get; } = new();
    private readonly List<(string Prefix, CommandResult Result)> _script = new();

    public ScriptedRunner When(string prefix, int exit, string output = "")
    {
        _script.Add((prefix, new CommandResult(exit, output)));
        return this;
    }

    public CommandResult Run(string file, string args, string? workDir = null)
    {
        var line = file + " " + args;
        Calls.Add(line);
        WorkDirs.Add(workDir);
        foreach (var (p, r) in _script)
            if (line.StartsWith(p, StringComparison.Ordinal)) return r;
        return new CommandResult(0, "");
    }
}
