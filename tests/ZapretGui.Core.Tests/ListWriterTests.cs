using ZapretGui.Core.Settings;
using ZapretGui.Core.Sites;

namespace ZapretGui.Core.Tests;

public class ListWriterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "zgui-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Theory]
    [InlineData("https://discord.com/app", "discord.com")]
    [InlineData(" Discord.COM ", "discord.com")]
    [InlineData("http://Foo.Example.com:8080/a/b?x=1", "foo.example.com")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("a b.com", null)]
    [InlineData("localhost", null)]
    [InlineData("discord.com\n", "discord.com")]
    [InlineData("a.com\nb.com", null)]
    public void User_domains_are_normalized_or_rejected(string raw, string? expected)
    {
        Assert.Equal(expected, ListWriter.NormalizeDomain(raw));
    }

    [Fact]
    public void Secili_contains_groups_and_user_domains_deduped()
    {
        var s = new AppSettings
        {
            Groups = [SiteGroup.Wattpad, SiteGroup.OnlyFans],
            UserDomains = ["https://WATTPAD.com/x", "example.org", "bad domain", "example.org"]
        };
        var p = new Paths(_root);
        ListWriter.Write(s, p);

        var text = File.ReadAllText(Path.Combine(p.Lists, "secili.txt"));
        Assert.DoesNotContain('\uFEFF', text);
        var lines = text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(["example.org", "ofcdn.net", "onlyfans.com", "wattpad.com", "wattpad.dev"], lines);
    }

    [Fact]
    public void Default_list_has_every_group_except_youtube_plus_user_domains()
    {
        var p = new Paths(_root);
        ListWriter.Write(new AppSettings { UserDomains = ["example.org"] }, p);
        var lines = File.ReadAllText(Path.Combine(p.Lists, "secili.txt")).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        foreach (var d in new[] { "discord.com", "steampowered.com", "pornhub.com", "wattpad.com", "onlyfans.com", "example.org" })
            Assert.Contains(d, lines);
        foreach (var d in SiteGroups.Domains(SiteGroup.YouTube)) Assert.DoesNotContain(d, lines);
    }

    [Fact]
    public void Haric_contains_banks()
    {
        var p = new Paths(_root);
        ListWriter.Write(new AppSettings(), p);
        var lines = File.ReadAllText(Path.Combine(p.Lists, "haric.txt"))
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        foreach (var d in new[] { "turkiye.gov.tr", "gib.gov.tr", "sgk.gov.tr", "ziraatbank.com.tr", "isbank.com.tr",
                     "garantibbva.com.tr", "akbank.com", "yapikredi.com.tr", "vakifbank.com.tr", "halkbank.com.tr", "qnb.com.tr" })
            Assert.Contains(d, lines);
    }

    [Fact]
    public void Discord_voice_matches_discord_and_probe_targets()
    {
        Assert.Equal(SiteGroups.Domains(SiteGroup.Discord), SiteGroups.Domains(SiteGroup.DiscordVoice));
        Assert.Empty(SiteGroups.ProbeTargets(SiteGroup.DiscordVoice));
        Assert.Equal(["https://discord.com/", "https://gateway.discord.gg/"], SiteGroups.ProbeTargets(SiteGroup.Discord));
    }
}
