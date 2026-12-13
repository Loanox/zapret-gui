using ZapretGui.Core.Settings;
using ZapretGui.Core.Sites;
using ZapretGui.Core.Strategy;

namespace ZapretGui.Core.Probe;

/// <summary>
/// Servis kurmadan winws'yi şimdiki ayarla çalıştırır. Süreç uygulamanın "kapanınca öldür" iş nesnesi altında
/// başlar (bkz. <see cref="WinwsRunner"/>), bu yüzden uygulama kapanınca ya da çökünce kendiliğinden biter.
/// Servise, DNS'e ve Defender'a dokunmaz; site listelerini kurulu servisin dosyalarına değil ayrı bir klasöre yazar.
/// </summary>
public sealed class TemporaryRun(IStrategyRunner runner, Paths paths)
{
    private IDisposable? _handle;

    /// <summary>Geçici çalıştırmanın liste dosyaları: servisin kendi listelerine karışmaz.</summary>
    public Paths ListPaths => new(Path.Combine(paths.Root, "gecici"));

    public IReadOnlyList<string> LastArgs { get; private set; } = [];

    public bool IsRunning => _handle is not null;

    /// <summary>winws başlatılamazsa (hemen çıkarsa) <see cref="InvalidOperationException"/> fırlatır.</summary>
    public IReadOnlyList<string> Start(AppSettings s)
    {
        if (_handle is not null) throw new InvalidOperationException("Geçici çalıştırma zaten açık.");
        var lp = ListPaths;
        ListWriter.Write(s, lp);
        var args = ArgumentBuilder.Build(s, PresetCatalog.Get(s.PresetId), lp);
        _handle = runner.Start(args);
        LastArgs = args;
        return args;
    }

    /// <summary>Süreç kendiliğinden kapandıysa (çökme) temizler ve true döner.</summary>
    public bool CheckExited()
    {
        if (_handle is not IRunningProcess { HasExited: true } p) return false;
        _handle = null;
        p.Dispose();
        return true;
    }

    public void Stop()
    {
        var h = Interlocked.Exchange(ref _handle, null);
        h?.Dispose();
    }
}
