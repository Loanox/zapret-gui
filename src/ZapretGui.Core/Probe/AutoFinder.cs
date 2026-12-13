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
public record FindResult(Preset? Best, IReadOnlyList<Uri> Opened, IReadOnlyList<Uri> NotOpened, bool NoBlock, bool Complete,
    IReadOnlyList<(string PresetId, int Passed)> All)
{
    public int Passed => Opened.Count;
    public int Total => Opened.Count + NotOpened.Count;
}

public class AutoFinder(IStrategyRunner runner, IProbe probe, TimeSpan settle = default)
{
    /// <param name="deep">Hazır ayarlar tutmazsa <see cref="StrategyMatrix"/> adaylarını da dene.</param>
    /// <param name="skipPresets">Hazır ayarları atla, doğrudan matrisi dene (<paramref name="deep"/> ile birlikte).</param>
    public async Task<FindResult> FindAsync(AppSettings s, Paths p, bool deep, IProgress<FindProgress>? progress,
        CancellationToken ct, bool skipPresets = false)
    {
        // Özel yöntem aday ayarını ezmesin; çağıranın ayarına dokunma.
        var settings = new AppSettings
        {
            PresetId = s.PresetId, Scope = s.Scope, Groups = [.. s.Groups], UserDomains = [.. s.UserDomains],
            AutoStart = s.AutoStart, Quic = s.Quic, DnsCrypt = s.DnsCrypt, Custom = null
        };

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
        var baseline = await Task.WhenAll(targets.Select(t => probe.CheckAsync(t, ct)));
        var blocked = targets.Where((_, i) => !baseline[i]).ToList();
        if (blocked.Count == 0)
            return new FindResult(null, [], [], NoBlock: true, Complete: true, []);

        var all = new List<(string PresetId, int Passed)>();
        Preset? best = null;
        List<Uri> bestOpened = [];
        var done = 0;

        foreach (var (candidate, phase) in presets.Select(x => (x, "Hazır ayarlar")).Concat(matrix.Select(x => (x, "Derin tarama"))))
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report(new FindProgress(done, total, candidate.Name + " · " + candidate.Description, phase));

            var opened = new List<Uri>();
            IDisposable? handle = null;
            try
            {
                try { handle = runner.Start(ArgumentBuilder.Build(settings, candidate, p)); }
                catch (InvalidOperationException) { handle = null; }

                if (handle is not null)
                {
                    var results = await Task.WhenAll(blocked.Select(t => probe.CheckAsync(t, ct)));
                    opened.AddRange(blocked.Where((_, i) => results[i]));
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
            if (opened.Count > bestOpened.Count) { best = candidate; bestOpened = opened; }
            if (opened.Count == blocked.Count) break;
        }

        progress?.Report(new FindProgress(done, total, best?.Name ?? "", "Bitti"));
        var notOpened = blocked.Where(t => !bestOpened.Contains(t)).ToList();
        return new FindResult(best, bestOpened, notOpened, NoBlock: false, Complete: best is not null && notOpened.Count == 0, all);
    }
}
