using ZapretGui.Core.Install;
using ZapretGui.Core.Settings;
using ZapretGui.Core.Strategy;

namespace ZapretGui.Core.Probe;

public enum AutoSetupOutcome { NoBlock, AppliedFull, AppliedPartial, Declined, NothingFound }

public record AutoSetupResult(AutoSetupOutcome Outcome, FindResult Find, string Message);

/// <summary>
/// Otomatik bul akışı: servisi durdurur, adayları dener, bulunanı uygular; her yolda (iptal ve hata dahil)
/// servisi eski haliyle çalışır bırakır.
/// </summary>
public class AutoSetup(AutoFinder finder, Installer installer, Paths paths)
{
    /// <param name="installed">Servis kurulu mu; kuruluysa denemeler için durdurulur ve sonunda yeniden başlatılır/uygulanır.</param>
    /// <param name="confirmPartial">Yalnız bazı siteler açılıyorsa "yine de uygula" sorusu; true = uygula.</param>
    public async Task<AutoSetupResult> RunAsync(AppSettings s, bool installed, bool deep, bool skipPresets,
        Func<FindResult, Task<bool>> confirmPartial, IProgress<FindProgress>? progress, IProgress<string> log, CancellationToken ct)
    {
        if (installed)
        {
            log.Report("Denemeler için servis durduruluyor.");
            await installer.StopAsync();
        }

        FindResult r;
        try { r = await finder.FindAsync(s, paths, deep, progress, ct, skipPresets); }
        catch
        {
            if (installed) Restore(log);
            throw;
        }

        if (r.NoBlock)
        {
            if (installed) Restore(log);
            return new(AutoSetupOutcome.NoBlock, r, "Engel bulunamadı: siteler zaten açılıyor. Ayar değiştirilmedi.");
        }

        if (r.Best is null)
        {
            if (installed) Restore(log);
            return new(AutoSetupOutcome.NothingFound, r,
                $"Hiçbir yöntem işe yaramadı (0/{r.Total} site açıldı). Eski ayar korundu, servis eskisi gibi çalışıyor.");
        }

        if (!r.Complete)
        {
            var yes = false;
            try { yes = await confirmPartial(r); }
            catch { if (installed) Restore(log); throw; }
            if (!yes)
            {
                if (installed) Restore(log);
                return new(AutoSetupOutcome.Declined, r, "Vazgeçildi. Eski ayar korundu.");
            }
        }

        await ApplyAsync(s, r.Best, installed, log);
        var summary = $"{r.Passed}/{r.Total} site açıldı";
        return r.Complete
            ? new(AutoSetupOutcome.AppliedFull, r, $"Bulundu ve uygulandı: {r.Best.Name} ({summary}).")
            : new(AutoSetupOutcome.AppliedPartial, r,
                $"Kısmen uygulandı: {r.Best.Name} ({summary}). Açılmayanlar: {NotOpenedText(r)}.");
    }

    public static string NotOpenedText(FindResult r) => string.Join(", ", r.NotOpened.Select(u => u.Host));

    private async Task ApplyAsync(AppSettings original, Preset best, bool installed, IProgress<string> log)
    {
        var s = original.Clone();
        if (PresetCatalog.All.Any(p => p.Id == best.Id))
        {
            s.PresetId = best.Id;
            s.Custom = null;
            s.CustomNote = null;
        }
        else
        {
            s.Custom = new CustomStrategy(best.Method, best.SplitPos, best.SplitSeqOvl, best.Ttl, best.AutoTtl,
                best.Fooling, best.Repeats, best.FakeTlsMod);
            s.CustomNote = "Tarama ile bulundu: " + StrategyMatrix.Describe(s.Custom);
        }

        if (!installed)
        {
            SettingsStore.Save(paths.SettingsFile, s);
            log.Report("Ayar kaydedildi; Kur'a basınca kullanılacak.");
            return;
        }

        try { await installer.ApplyAsync(s, log, CancellationToken.None); }
        catch
        {
            log.Report("Bulunan ayar uygulanamadı; eski ayar geri yükleniyor.");
            try { await installer.ApplyAsync(original, log, CancellationToken.None); }
            catch (Exception e) { log.Report("Eski ayar geri yüklenemedi: " + e.Message); }
            throw;
        }
        log.Report("Bulunan ayar uygulandı.");
    }

    private void Restore(IProgress<string> log)
    {
        try
        {
            installer.Start();
            log.Report("Servis eski haliyle yeniden başlatıldı.");
        }
        catch (Exception e) { log.Report("Servis yeniden başlatılamadı: " + e.Message); }
    }
}
