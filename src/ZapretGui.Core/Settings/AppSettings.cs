using ZapretGui.Core.Strategy;

namespace ZapretGui.Core.Settings;

public enum Scope { AllSites, ListedOnly }

public enum SiteGroup { Discord, DiscordVoice, Steam, Pornhub, Wattpad, OnlyFans, YouTube }

public class AppSettings
{
    public string PresetId { get; set; } = "vodafone-1";
    public Scope Scope { get; set; } = Scope.AllSites;
    public HashSet<SiteGroup> Groups { get; set; } =
        [SiteGroup.Discord, SiteGroup.DiscordVoice, SiteGroup.Steam, SiteGroup.Pornhub, SiteGroup.Wattpad, SiteGroup.OnlyFans];
    public List<string> UserDomains { get; set; } = [];
    public bool AutoStart { get; set; } = true;
    public bool Quic { get; set; } = false;
    public bool DnsCrypt { get; set; } = true;
    public CustomStrategy? Custom { get; set; } = null;
}
