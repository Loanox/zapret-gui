using ZapretGui.Core.Probe;

namespace ZapretGui.App.DryRun;

/// <summary>
/// Otomatik bul için sahte ağ: hazır ayarların hiçbiri işe yaramaz; yalnız derin tarama matrisindeki
/// "fake, TTL 7" adayı etkinken siteler açılır. Böylece akış uçtan uca (hazır ayarlar → matris → uygula) görülür.
/// </summary>
public sealed class DryRunNetwork
{
    private volatile IReadOnlyList<string>? _active;

    public IReadOnlyList<string>? Active { get => _active; set => _active = value; }

    public bool OpensEverything =>
        _active is { } a && a.Contains("--dpi-desync=fake") && a.Contains("--dpi-desync-ttl=7");
}

public sealed class DryRunStrategyRunner(DryRunNetwork network, Action<string> log) : IStrategyRunner
{
    public IDisposable Start(IReadOnlyList<string> args)
    {
        log("[deneme] winws " + string.Join(" ", args));
        network.Active = args;
        return new Handle(network);
    }

    private sealed class Handle(DryRunNetwork network) : IRunningProcess
    {
        public bool HasExited => false;
        public void Dispose() => network.Active = null;
    }
}

public sealed class DryRunProbe(DryRunNetwork network) : IProbe
{
    public async Task<bool> CheckAsync(Uri target, CancellationToken ct)
    {
        await Task.Delay(120, ct);
        if (AutoFinder.ControlTargets.Contains(target)) return true;
        return network.OpensEverything;
    }
}
