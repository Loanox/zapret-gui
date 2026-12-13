namespace ZapretGui.Core.Probe;

public interface IProbe
{
    Task<bool> CheckAsync(Uri target, CancellationToken ct);
}

public interface IStrategyRunner
{
    IDisposable Start(IReadOnlyList<string> args);
}
