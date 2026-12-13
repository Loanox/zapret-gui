namespace ZapretGui.Core.Probe;

public interface IProbe
{
    Task<bool> CheckAsync(Uri target, CancellationToken ct);
}

public interface IStrategyRunner
{
    IDisposable Start(IReadOnlyList<string> args);
}

/// <summary><see cref="IStrategyRunner.Start"/> bu arayüzü de uygulayabilir: süreç kendiliğinden kapandı mı bilinebilsin.</summary>
public interface IRunningProcess : IDisposable
{
    bool HasExited { get; }
}
