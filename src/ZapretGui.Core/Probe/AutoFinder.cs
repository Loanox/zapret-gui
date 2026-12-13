using System.Diagnostics;
using ZapretGui.Core.Logging;
using ZapretGui.Core.Settings;
using ZapretGui.Core.Sites;
using ZapretGui.Core.Strategy;

namespace ZapretGui.Core.Probe;

/// <param name="Done">Biten deneme sayısı (ölçüm dahil değil).</param>
/// <param name="Total">Planlanan toplam deneme: hazır ayarlar + (derin ise) matris.</param>
/// <param name="CurrentName">Şu an denenen yöntemin adı ya da özeti.</param>
/// <param name="Phase">"Ölçüm", "Hazır ayarlar" ya da "Derin tarama".</param>
public record FindProgress(int Done, int Total, string CurrentName, string Phase);

/// <param name="Best">En çok siteyi açan yöntem; hiçbir site açılmadıysa ya da engel yoksa null.</param>
/// <param name="Opened">Engelli olup <paramref name="Best"/> ile açılan siteler.</param>
/// <param name="NotOpened">Engelli olup <paramref name="Best"/> ile de açılmayan siteler (en iyi yoksa tüm engelliler).</param>
/// <param name="NoBlock">Zapret kapalıyken tüm siteler zaten açılıyor; hiçbir aday denenmedi.</param>
/// <param name="Complete">En iyi yöntem engelli tüm siteleri açtı.</param>
/// <param name="Stop">Taramanın tam başarı dışında neden durduğu.</param>
/// <param name="Detail">Stop için ayrıntı (ör. winws başlatma hatası).</param>
public record FindResult(Preset? Best, IReadOnlyList<Uri> Opened, IReadOnlyList<Uri> NotOpened, bool NoBlock, bool Complete,
    IReadOnlyList<(string PresetId, int Passed)> All, FindStop Stop = FindStop.None, string? Detail = null)
{
    public int Passed => Opened.Count;
    public int Total => Opened.Count + NotOpened.Count;
}

public enum FindStop
{
    None,
    /// <summary>Hiçbir site (kontrol siteleri dahil) açılmıyor; internet yok.</summary>
    NoInternet,
    /// <summary>Üst üste winws hiç başlatılamadı (başka WinDivert aracı, antivirüs, eksik dosya).</summary>
    StartFailed,
    /// <summary>Bir kısmı açılıyor ama <see cref="AutoFinder.Patience"/> derin aday boyunca iyileşme olmadı.</summary>
    NoImprovement,
}

public class AutoFinder(IStrategyRunner runner, IProbe probe, TimeSpan settle = default, ILog? log = null)
{
    private readonly ILog _log = log ?? NullLog.Instance;

    /// <summary>Bir siteyi dener ve sonucu (açıldı/kesildi, süre ms) kayda yazar.</summary>
    private async Task<bool> CheckAsync(Uri target, string context, CancellationToken ct)
    {
        var clock = Stopwatch.StartNew();
        var ok = await probe.CheckAsync(target, ct);
        _log.Output($"{context}: {target.Host} {(ok ? "açıldı" : "kesildi")} ({clock.ElapsedMilliseconds} ms)");
        return ok;
    }

    /// <summary>Engelsiz kontrol siteleri: bunlardan biri (ya da herhangi bir hedef) açılmıyorsa internet yok demektir.</summary>
    public static readonly IReadOnlyList<Uri> ControlTargets = [new("https://www.cloudflare.com/"), new("https://www.microsoft.com/")];

    /// <summary>Hazır ayar aşamasından sonra bir kısmı açılıyorsa, bu kadar derin aday iyileşme olmadan taramayı keser
    /// (yalnız otomatik modda; açık "Derin tarama" tüm matrisi dener). 40 aday ~ 6-7 dk; matrisin ilk kümelerini (bilinen aileler,
    /// 30 yöntem, TTL taraması) kapsar.</summary>
    public const int Patience = 40;

    /// <summary>Hiç winws başlamadan üst üste bu kadar başlatma hatası olursa tarama durdurulur.</summary>
    public const int MaxStartFailures = 3;

    /// <param name="deep">Hazır ayarlar tutmazsa <see cref="StrategyMatrix"/> adaylarını da dene.</param>
    /// <param name="skipPresets">Hazır ayarları atla, doğrudan matrisi dene (<paramref name="deep"/> ile birlikte).</param>
    public async Task<FindResult> FindAsync(AppSettings s, Paths p, bool deep, IProgress<FindProgress>? progress,
        CancellationToken ct, bool skipPresets = false)
    {
        // Özel yöntem aday ayarını ezmesin; çağıranın ayarına dokunma.
        var settings = s.Clone();
        settings.Custom = null;

        var targets = settings.Groups.OrderBy(g => g)
            .SelectMany(SiteGroups.ProbeTargets).Distinct().Select(t => new Uri(t)).ToList();

        var presets = skipPresets ? [] : PresetCatalog.All;
        IReadOnlyList<Preset> matrix = [];
        if (deep || skipPresets)
        {
            // Hazır ayarla aynı argümanları üreten adaylar tekrar denenmez.
            var tried = presets.Select(x => string.Join(' ', ArgumentBuilder.Build(settings, x, p))).ToHashSet();
            matrix = [.. StrategyMatrix.Deep().Where(x => !tried.Contains(string.Join(' ', ArgumentBuilder.Build(settings, x, p))))];
        }
        var total = presets.Count + matrix.Count;

        progress?.Report(new FindProgress(0, total, "Engelsiz durum ölçülüyor", "Ölçüm"));
        _log.Info($"Engelsiz durum ölçülüyor: {targets.Count} site + {ControlTargets.Count} kontrol sitesi.");
        var baseline = await Task.WhenAll(targets.Concat(ControlTargets).Select(t => CheckAsync(t, "ölçüm", ct)));
        var blocked = targets.Where((_, i) => !baseline[i]).ToList();
        if (!baseline.Any(b => b))
            return new FindResult(null, [], blocked, NoBlock: false, Complete: false, [], FindStop.NoInternet);
        if (blocked.Count == 0)
            return new FindResult(null, [], [], NoBlock: true, Complete: true, []);

        var all = new List<(string PresetId, int Passed)>();
        Preset? best = null;
        List<Uri> bestOpened = [];
        var done = 0;
        var stop = FindStop.None;
        string? detail = null;
        var everStarted = false;
        var startFailures = 0;
        var deepNoGain = 0;

        foreach (var (candidate, phase) in presets.Select(x => (x, "Hazır ayarlar")).Concat(matrix.Select(x => (x, "Derin tarama"))))
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report(new FindProgress(done, total, candidate.Name + " · " + candidate.Description, phase));
            _log.Info($"Aday {done + 1}/{total} ({phase}): {candidate.Name}");

            var opened = new List<Uri>();
            IDisposable? handle = null;
            try
            {
                try { handle = runner.Start(ArgumentBuilder.Build(settings, candidate, p)); }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    handle = null;
                    detail = e.Message;
                    _log.Error("Aday başlatılamadı: " + e.Message);
                    if (!everStarted) startFailures++;
                }

                if (handle is not null)
                {
                    everStarted = true;
                    startFailures = 0;
                    var results = await Task.WhenAll(blocked.Select(t => CheckAsync(t, "deneme", ct)));
                    opened.AddRange(blocked.Where((_, i) => results[i]));
                    _log.Info($"Sonuç: {opened.Count}/{blocked.Count} engelli site açıldı.");
                }
            }
            finally
            {
                handle?.Dispose();
                // Süreç kapanışı beklenir: sıradaki aday aynı WinDivert sürücüsünü kullanır.
                if (settle > TimeSpan.Zero) await Task.Delay(settle, CancellationToken.None);
            }

            done++;
            all.Add((candidate.Id, opened.Count));
            var improved = opened.Count > bestOpened.Count;
            if (improved) { best = candidate; bestOpened = opened; }
            if (opened.Count == blocked.Count) break;
            if (!everStarted && startFailures >= MaxStartFailures) { stop = FindStop.StartFailed; break; }
            if (phase == "Derin tarama" && !skipPresets)
            {
                deepNoGain = improved ? 0 : deepNoGain + 1;
                if (bestOpened.Count > 0 && deepNoGain >= Patience) { stop = FindStop.NoImprovement; break; }
            }
        }

        progress?.Report(new FindProgress(done, total, best?.Name ?? "", "Bitti"));
        var notOpened = blocked.Where(t => !bestOpened.Contains(t)).ToList();
        return new FindResult(best, bestOpened, notOpened, NoBlock: false, Complete: best is not null && notOpened.Count == 0, all, stop, stop == FindStop.StartFailed ? detail : null);
    }
}
