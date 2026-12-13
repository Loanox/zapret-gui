using ZapretGui.Core.Install;
using ZapretGui.Core.Settings;
using ZapretGui.Core.Strategy;

namespace ZapretGui.Core.Probe;

public enum AutoSetupOutcome { NoBlock, AppliedFull, AppliedPartial, Declined, NothingFound, NoInternet, StartFailed, Cancelled }

/// <param name="Find">İptal ya da hata ile bitenlerde null olabilir.</param>
/// <param name="ServiceRunning">Servis kurulu değilse true; kuruluysa işlem sonunda gerçekten çalışıyor mu.</param>
public record AutoSetupResult(AutoSetupOutcome Outcome, FindResult? Find, string Message, bool ServiceRunning = true);

/// <summary>
/// Otomatik bul akışı: servisi durdurur, adayları dener, bulunanı uygular; her yolda (iptal ve hata dahil)
/// servisi eski haliyle çalışır bırakmaya çalışır ve sonucu doğrular.
/// </summary>
public class AutoSetup(AutoFinder finder, Installer installer, Paths paths)
{
    private const string StartHint = " Servis şu an KAPALI olabilir: ana ekrandan Başlat'a basın.";

    /// <param name="installed">Servis kurulu mu; kuruluysa denemeler için durdurulur ve sonunda yeniden başlatılır/uygulanır.</param>
    /// <param name="confirmPartial">Yalnız bazı siteler açılıyorsa "yine de uygula" sorusu; true = uygula. Servis o sırada çalışır durumdadır.</param>
    public async Task<AutoSetupResult> RunAsync(AppSettings s, bool installed, bool deep, bool skipPresets,
        Func<FindResult, Task<bool>> confirmPartial, IProgress<FindProgress>? progress, IProgress<string> log, CancellationToken ct)
    {
        FindResult r;
        try
        {
            if (installed)
            {
                log.Report("Denemeler için servis durduruluyor.");
                await installer.StopAsync();
            }
            r = await finder.FindAsync(s, paths, deep, progress, ct, skipPresets);
        }
        catch (OperationCanceledException)
        {
            var ok = !installed || await RestoreAsync(log);
            return new(AutoSetupOutcome.Cancelled, null,
                "Tarama iptal edildi; " + (ok ? "servis eski haliyle çalışıyor." : "eski ayar korundu." + StartHint), ok);
        }
        catch
        {
            if (installed) await RestoreAsync(log);
            throw;
        }

        if (r.Stop == FindStop.NoInternet)
            return await Done(AutoSetupOutcome.NoInternet, r, installed, log,
                "İnternet bağlantısı yok; tarama yapılamadı. Bağlantıyı kontrol edip yeniden dene. Ayar değiştirilmedi.");

        if (r.Stop == FindStop.StartFailed)
            return await Done(AutoSetupOutcome.StartFailed, r, installed, log,
                "winws başlatılamadı" + (string.IsNullOrEmpty(r.Detail) ? "" : $" ({r.Detail})") + ". Büyük olasılıkla başka bir WinDivert/VPN/" +
                "GoodbyeDPI programı çalışıyor ya da antivirüs winws.exe'yi engelledi. Onları kapatıp yeniden dene. Ayar değiştirilmedi.");

        if (r.NoBlock)
            return await Done(AutoSetupOutcome.NoBlock, r, installed, log, "Engel bulunamadı: siteler zaten açılıyor. Ayar değiştirilmedi.");

        if (r.Best is null)
            return await Done(AutoSetupOutcome.NothingFound, r, installed, log,
                $"Hiçbir yöntem işe yaramadı (0/{r.Total} site açıldı). Eski ayar korundu.");

        if (!r.Complete)
        {
            // Soru sorulurken kullanıcı internetsiz kalmasın: önce servis eski haliyle geri gelir.
            var running = !installed || await RestoreAsync(log);
            var yes = await confirmPartial(r);
            if (!yes)
                return new(AutoSetupOutcome.Declined, r, "Vazgeçildi. Eski ayar korundu." + (running ? "" : StartHint), running);
        }

        await ApplyAsync(s, r.Best, installed, log);
        var summary = $"{r.Passed}/{r.Total} site açıldı";
        var stopNote = r.Stop == FindStop.NoImprovement ? " Tarama, iyileşme olmadığı için erken bitirildi; tüm yöntemleri denemek için Ayarlar > Gelişmiş > Derin tarama." : "";
        return r.Complete
            ? new(AutoSetupOutcome.AppliedFull, r, $"Bulundu ve uygulandı: {r.Best.Name} ({summary}).")
            : new(AutoSetupOutcome.AppliedPartial, r,
                $"Kısmen uygulandı: {r.Best.Name} ({summary}). Açılmayanlar: {NotOpenedText(r)}.{stopNote}");
    }

    private async Task<AutoSetupResult> Done(AutoSetupOutcome outcome, FindResult r, bool installed, IProgress<string> log, string message)
    {
        var ok = !installed || await RestoreAsync(log);
        return new(outcome, r, message + (ok ? (installed ? " Servis eski haliyle çalışıyor." : "") : StartHint), ok);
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

    /// <summary>Servisi başlatır ve gerçekten çalıştığını doğrular; olmadıysa false (nedeni log'a yazılır).</summary>
    private async Task<bool> RestoreAsync(IProgress<string> log)
    {
        try
        {
            if (await installer.StartAndWaitAsync())
            {
                log.Report("Servis eski haliyle yeniden başlatıldı.");
                return true;
            }
            log.Report("Servis başlatıldı ama çalışır duruma geçmedi.");
        }
        catch (Exception e) { log.Report("Servis yeniden başlatılamadı: " + e.Message); }
        return false;
    }
}
