using ZapretGui.Core;
using ZapretGui.Core.Settings;
using ZapretGui.Core.Sites;

namespace ZapretGui.Core.Tests;

public class SettingsTests
{
    private static string TempFile() => Path.Combine(Path.GetTempPath(), "zgui-" + Guid.NewGuid().ToString("N") + ".json");

    [Fact]
    public void Defaults_match_spec()
    {
        var s = new AppSettings();
        Assert.Equal("vodafone-1", s.PresetId);
        Assert.Equal(Scope.AllSites, s.Scope);
        Assert.Equal(new[] { SiteGroup.Discord, SiteGroup.DiscordVoice, SiteGroup.Steam, SiteGroup.Pornhub, SiteGroup.Wattpad, SiteGroup.OnlyFans }.ToHashSet(), s.Groups);
        Assert.Empty(s.UserDomains);
        Assert.True(s.AutoStart);
        Assert.False(s.Quic);
        Assert.True(s.DnsCrypt);
        Assert.Null(s.Custom);
        var p = Paths.Default;
        Assert.Equal(@"C:\Program Files\ZapretGUI", p.Root);
        Assert.Equal(@"C:\Program Files\ZapretGUI\engine\winws.exe", p.WinwsExe);
        Assert.Equal(@"C:\Program Files\ZapretGUI\ayarlar.json", p.SettingsFile);
        Assert.Equal(@"C:\Program Files\ZapretGUI\degisiklikler.json", p.JournalFile);
        Assert.Equal(@"C:\Program Files\ZapretGUI\indirilen", p.Downloads);
    }

    [Fact]
    public void Roundtrip_preserves_values()
    {
        var path = TempFile();
        try
        {
            var s = new AppSettings
            {
                PresetId = "x", Scope = Scope.ListedOnly,
                UserDomains = { "a.com" }, AutoStart = false, Quic = true, DnsCrypt = false,
                Custom = new Core.Strategy.CustomStrategy("fake", SplitPos: "2", Ttl: 5),
            };
            SettingsStore.Save(path, s);
            Assert.Contains("\"ListedOnly\"", File.ReadAllText(path));
            var r = SettingsStore.Load(path);
            Assert.Equal(s.PresetId, r.PresetId);
            Assert.Equal(s.Scope, r.Scope);
            Assert.Equal(s.UserDomains, r.UserDomains);
            Assert.Equal(s.AutoStart, r.AutoStart);
            Assert.Equal(s.Quic, r.Quic);
            Assert.Equal(s.DnsCrypt, r.DnsCrypt);
            Assert.Equal(s.Custom, r.Custom);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Saved_groups_are_ignored_and_fixed_set_is_used()
    {
        var path = TempFile();
        try
        {
            SettingsStore.Save(path, new AppSettings { Groups = [SiteGroup.YouTube, SiteGroup.Steam] });
            var r = SettingsStore.Load(path);
            Assert.Equal(SiteGroups.Default(), r.Groups);
            Assert.DoesNotContain(SiteGroup.YouTube, r.Groups);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Missing_file_returns_defaults()
    {
        var r = SettingsStore.Load(TempFile());
        Assert.Equal("vodafone-1", r.PresetId);
        Assert.Equal(6, r.Groups.Count);
    }

    [Fact]
    public void Corrupt_file_throws()
    {
        var path = TempFile();
        try
        {
            File.WriteAllText(path, "{ bozuk");
            Assert.Throws<SettingsCorruptException>(() => SettingsStore.Load(path));
        }
        finally { File.Delete(path); }
    }
}
