namespace ZapretGui.App.ViewModels;

/// <summary>Ana ekran düğmesi ve durum özeti için saf (WPF'siz) kurallar; testlenebilir olsun diye ayrı tutulur.</summary>
public enum PrimaryAction { Install, Start, Stop }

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
