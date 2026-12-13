using ZapretGui.Core.Strategy;

namespace ZapretGui.Core.Settings;

public enum Scope { AllSites, ListedOnly }

public enum ThemeMode { Light, Dark, System }

public enum SiteGroup { Discord, DiscordVoice, Steam, Pornhub, Wattpad, OnlyFans, YouTube }

public class AppSettings
{
    public string PresetId { get; set; } = "vodafone-1";
    public Scope Scope { get; set; } = Scope.AllSites;
    /// <summary>Arayüzden değişmez; kayıtlı dosyada farklıysa okunurken <see cref="Sites.SiteGroups.Default"/> ile değiştirilir.</summary>
    public HashSet<SiteGroup> Groups { get; set; } = Sites.SiteGroups.Default();
    public List<string> UserDomains { get; set; } = [];
    public bool AutoStart { get; set; } = true;
    public bool Quic { get; set; } = false;
    public bool DnsCrypt { get; set; } = true;
    public CustomStrategy? Custom { get; set; } = null;
    /// <summary>Özel yöntem tarama ile bulunduysa kısa açıklaması ("Tarama ile bulundu: ..."); elle girilende null.</summary>
    public string? CustomNote { get; set; } = null;

    /// <summary>Görünüm: açık, koyu ya da Windows'un uygulama teması. Servisle ilgisi yok.</summary>
    public ThemeMode Theme { get; set; } = ThemeMode.System;
    public string PaletteId { get; set; } = "gece";

    public AppSettings Clone() => new()
    {
        PresetId = PresetId, Scope = Scope, Groups = [.. Groups], UserDomains = [.. UserDomains],
        AutoStart = AutoStart, Quic = Quic, DnsCrypt = DnsCrypt, Custom = Custom, CustomNote = CustomNote,
        Theme = Theme, PaletteId = PaletteId,
    };
}
