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

    private readonly List<(string Prefix, Queue<CommandResult> Queue)> _sequences = new();

    /// <summary>Aynı önek her çağrıldığında sıradaki sonucu verir; sıra bitince sonuncuyu tekrarlar.</summary>
    public ScriptedRunner WhenSequence(string prefix, params (int Exit, string Output)[] results)
    {
        _sequences.Add((prefix, new Queue<CommandResult>(results.Select(r => new CommandResult(r.Exit, r.Output)))));
        return this;
    }

    public CommandResult Run(string file, string args, string? workDir = null)
    {
        var line = file + " " + args;
        Calls.Add(line);
        WorkDirs.Add(workDir);
        foreach (var (p, q) in _sequences)
            if (line.StartsWith(p, StringComparison.Ordinal))
                return q.Count > 1 ? q.Dequeue() : q.Peek();
        foreach (var (p, r) in _script)
            if (line.StartsWith(p, StringComparison.Ordinal)) return r;
        return new CommandResult(0, "");
    }
}
