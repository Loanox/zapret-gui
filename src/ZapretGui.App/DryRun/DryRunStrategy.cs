using ZapretGui.Core.Probe;

namespace ZapretGui.App.DryRun;

/// <summary>Otomatik bul için sahte ağ: yalnız "Vodafone 2" (6 tekrar) etkinken siteler açılır.</summary>
public sealed class DryRunNetwork
{
    private volatile IReadOnlyList<string>? _active;

    public IReadOnlyList<string>? Active { get => _active; set => _active = value; }
}

public sealed class DryRunStrategyRunner(DryRunNetwork network, Action<string> log) : IStrategyRunner
{
    public IDisposable Start(IReadOnlyList<string> args)
    {
        log("[deneme] winws " + string.Join(" ", args));
        network.Active = args;
        return new Handle(network);
    }

    private sealed class Handle(DryRunNetwork network) : IDisposable
    {
        public void Dispose() => network.Active = null;
    }
}

public sealed class DryRunProbe(DryRunNetwork network) : IProbe
{
    public async Task<bool> CheckAsync(Uri target, CancellationToken ct)
    {
        await Task.Delay(250, ct);
        return network.Active?.Contains("--dpi-desync-repeats=6") == true && network.Active?.Contains("--dpi-desync-fooling=badseq,md5sig") == true;
    }
}
