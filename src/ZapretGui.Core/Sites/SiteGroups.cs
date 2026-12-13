using ZapretGui.Core.Settings;

namespace ZapretGui.Core.Sites;

public static class SiteGroups
{
    /// <summary>Arayüzden değişmeyen sabit küme: YouTube hariç tüm gruplar ("Yalnız listedekiler" listesi bunlar + Kendi sitelerim).</summary>
    public static HashSet<SiteGroup> Default() =>
        [SiteGroup.Discord, SiteGroup.DiscordVoice, SiteGroup.Steam, SiteGroup.Pornhub, SiteGroup.Wattpad, SiteGroup.OnlyFans];

    private static readonly string[] DiscordDomains =
    [
        "discord.com", "discord.gg", "discordapp.com", "discordapp.net", "discord.media",
        "discordcdn.com", "discord.dev", "discord.new", "discord.gift", "discordstatus.com", "dis.gd"
    ];

    public static IReadOnlyList<string> Domains(SiteGroup g) => g switch
    {
        SiteGroup.Discord or SiteGroup.DiscordVoice => DiscordDomains,
        SiteGroup.Steam =>
        [
            "steampowered.com", "steamcommunity.com", "steamstatic.com", "steamcontent.com",
            "steamserver.net", "steam-chat.com", "steamusercontent.com"
        ],
        SiteGroup.Pornhub => ["pornhub.com", "phncdn.com", "pornhub.org"],
        SiteGroup.Wattpad => ["wattpad.com", "wattpad.dev"],
        SiteGroup.OnlyFans => ["onlyfans.com", "ofcdn.net"],
        SiteGroup.YouTube =>
        [
            "youtube.com", "googlevideo.com", "ytimg.com", "youtubei.googleapis.com", "ggpht.com", "youtu.be"
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(g))
    };

    public static IReadOnlyList<string> ProbeTargets(SiteGroup g) => g switch
    {
        SiteGroup.Discord => ["https://discord.com/", "https://gateway.discord.gg/"],
        SiteGroup.Steam => ["https://steamcommunity.com/"],
        SiteGroup.Pornhub => ["https://www.pornhub.com/"],
        SiteGroup.Wattpad => ["https://www.wattpad.com/"],
        SiteGroup.OnlyFans => ["https://onlyfans.com/"],
        SiteGroup.YouTube => ["https://www.youtube.com/"],
        SiteGroup.DiscordVoice => [],
        _ => throw new ArgumentOutOfRangeException(nameof(g))
    };
}
