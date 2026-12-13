namespace ZapretGui.App.ViewModels;

/// <summary>Ana ekran düğmesi ve durum özeti için saf (WPF'siz) kurallar; testlenebilir olsun diye ayrı tutulur.</summary>
public enum PrimaryAction { Install, Start, Stop }

public enum StatusKind { Unknown, NotInstalled, Running, Stopped, Temporary }

public static class MainActions
{
    public static PrimaryAction Primary(bool installed, bool running) =>
        !installed ? PrimaryAction.Install : running ? PrimaryAction.Stop : PrimaryAction.Start;

    public static string PrimaryText(PrimaryAction a) => a switch
    {
        PrimaryAction.Install => "Kur",
        PrimaryAction.Start => "Başlat",
        _ => "Durdur",
    };

    /// <summary>Segoe MDL2 simgesi: indir / oynat / durdur.</summary>
    public static string PrimaryGlyph(PrimaryAction a) => a switch
    {
        PrimaryAction.Install => "",
        PrimaryAction.Start => "",
        _ => "",
    };

    /// <summary>Uygula yalnızca kurulu servisi etkileyebilir ve yalnız kaydedilmemiş değişiklik varken görünür.</summary>
    public static bool ShowApply(bool installed, bool hasPendingChanges) => installed && hasPendingChanges;

    /// <summary>Durum kartı: geçici çalışma her şeyden önce gelir (servis kurulu olmasa da "Geçici çalışıyor" görünür).</summary>
    public static StatusKind Kind(bool installed, bool serviceRunning, bool tempRunning) =>
        tempRunning ? StatusKind.Temporary
        : !installed ? StatusKind.NotInstalled
        : serviceRunning ? StatusKind.Running
        : StatusKind.Stopped;

    public const string TemporaryTitle = "Geçici çalışıyor";
    public const string TemporaryDetail = "Program kapanınca durur.";

    public const string TempToolTip = "Servis kurmadan şimdiki ayarla çalıştırır. Program kapanınca kendiliğinden durur.";
    public const string TempStopToolTip = "Geçici çalıştırmayı durdurur.";

    /// <summary>İkincil "Geçici çalıştır" düğmesinin metni, simgesi, etkinliği ve ipucu.</summary>
    public sealed record TempButton(string Text, string Glyph, bool Enabled, string ToolTip);

    /// <param name="hasAdmin">Yönetici (ya da deneme modu).</param>
    /// <param name="systemOk">Değişiklik kaydı sağlam; sistem düğmeleri açık.</param>
    /// <param name="filesPresent">winws.exe (engine) diskte var.</param>
    public static TempButton Temporary(bool hasAdmin, bool systemOk, bool busy, bool filesPresent, bool serviceRunning, bool tempRunning)
    {
        var access = hasAdmin && systemOk;
        if (tempRunning)
            return new("Geçiciyi durdur", "\uE71A", access && !busy, TempStopToolTip);
        const string text = "Geçici çalıştır";
        const string glyph = "\uE916";
        if (!hasAdmin) return new(text, glyph, false, "Yönetici izni gerekli");
        if (!systemOk) return new(text, glyph, false, "Değişiklik kaydı bozuk; sistem düğmeleri kapalı");
        if (serviceRunning) return new(text, glyph, false, "Servis zaten çalışıyor");
        if (!filesPresent) return new(text, glyph, false, "Önce Kur ile dosyaları kur");
        return new(text, glyph, !busy, TempToolTip);
    }

    public static string Summary(bool dnsEncrypted, bool defenderExcluded, string? serviceState) =>
        $"DNS {(dnsEncrypted ? "şifreli" : "normal")} · Defender istisnası {(defenderExcluded ? "var" : "yok")} · Servis " +
        serviceState switch
        {
            "RUNNING" => "çalışıyor",
            "STOPPED" => "durdu",
            null => "yok",
            var other => other.ToLowerInvariant(),
        };
}
