using ZapretGui.Core;
using ZapretGui.Core.Settings;
using ZapretGui.Core.Strategy;

namespace ZapretGui.Core.Tests;

public class ArgumentBuilderTests
{
    private static readonly Paths P = Paths.Default;

    private static AppSettings S(bool quic = false, params SiteGroup[] groups) =>
        new() { Quic = quic, Groups = [.. groups] };

    private static IReadOnlyList<string> B(AppSettings s, string preset = "vodafone-1") =>
        ArgumentBuilder.Build(s, PresetCatalog.Get(preset), P);

    [Fact]
    public void Every_preset_validates()
    {
        Assert.Equal(7, PresetCatalog.All.Count);
        foreach (var p in PresetCatalog.All) ArgValidator.Validate(p);
    }

    [Fact]
    public void Wf_filter_always_present()
    {
        foreach (var p in PresetCatalog.All)
            Assert.Equal("--wf-tcp=80,443", B(S(false, SiteGroup.Steam), p.Id)[0]);
    }

    [Fact]
    public void Vodafone1_all_sites_exact_args()
    {
        var hx = $@"--hostlist-exclude={P.Lists}\haric.txt";
        Assert.Equal(
            ["--wf-tcp=80,443", "--filter-tcp=80", hx, "--dpi-desync=fake,multisplit", "--dpi-desync-autottl=2", "--dpi-desync-fooling=md5sig", "--new",
             "--filter-tcp=443", hx, "--dpi-desync=fake,multidisorder", "--dpi-desync-split-pos=1,midsld", "--dpi-desync-fooling=badseq"],
            B(S(false, SiteGroup.Discord)));
    }

    [Fact]
    public void Voice_adds_udp_filter_and_profile()
    {
        var a = B(S(false, SiteGroup.DiscordVoice));
        Assert.Contains("--wf-udp=19294-19344,50000-50100", a);
        Assert.Contains("--filter-udp=19294-19344,50000-50100", a);
        Assert.Contains("--filter-l7=discord,stun", a);
        Assert.Equal("--dpi-desync-repeats=6", a[^1]);
        Assert.DoesNotContain(a.Skip(a.ToList().IndexOf("--filter-udp=19294-19344,50000-50100")), x => x.StartsWith("--hostlist"));
    }

    [Fact]
    public void Quic_and_voice_udp_ports_merged()
    {
        var a = B(S(true, SiteGroup.DiscordVoice));
        Assert.Contains("--wf-udp=443,19294-19344,50000-50100", a);
        Assert.Contains("--filter-l7=quic", a);
    }

    [Fact]
    public void Wf_udp_absent_when_quic_and_voice_off()
    {
        Assert.DoesNotContain(B(S(false, SiteGroup.Steam)), x => x.StartsWith("--wf-udp"));
    }

    [Fact]
    public void Listed_only_uses_hostlist()
    {
        var s = S(true, SiteGroup.Steam);
        s.Scope = Scope.ListedOnly;
        var a = B(s);
        Assert.DoesNotContain(a, x => x.StartsWith("--hostlist-exclude"));
        Assert.Equal(3, a.Count(x => x == $@"--hostlist={P.Lists}\secili.txt"));
    }

    [Fact]
    public void Custom_is_used_and_validated()
    {
        var s = S(false, SiteGroup.Steam);
        s.Custom = new CustomStrategy("fake", Ttl: 3);
        Assert.Contains("--dpi-desync-ttl=3", B(s));
        s.Custom = new CustomStrategy("fake", Ttl: 0);
        Assert.Throws<ArgumentException>(() => B(s));
    }

    [Fact]
    public void Validator_rejects_bad_values()
    {
        Assert.Throws<ArgumentException>(() => ArgValidator.Validate(new Preset("x", "x", "x", "fake", SplitPos: "2%")));
        Assert.Throws<ArgumentException>(() => ArgValidator.Validate(new Preset("x", "x", "x", "fake&calc")));
        Assert.Throws<ArgumentException>(() => ArgValidator.Validate(new Preset("x", "x", "x", "fake", Ttl: 0)));
        Assert.Throws<ArgumentException>(() => ArgValidator.Validate(new Preset("x", "x", "x", "fake", Ttl: 4, AutoTtl: 2)));
        Assert.Throws<ArgumentException>(() => ArgValidator.Validate(new Preset("x", "x", "x", "fake", Fooling: "bogus")));
        Assert.Throws<ArgumentException>(() => ArgValidator.Validate(new Preset("x", "x", "x", "fake", Repeats: 21)));
        Assert.Throws<ArgumentException>(() => ArgValidator.Validate(new Preset("x", "x", "x", "fake", SplitPos: "2\n")));
        Assert.Throws<ArgumentException>(() => ArgValidator.Validate(new Preset("x", "x", "x", "fake", SplitPos: "2\r\n")));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void No_trailing_new(bool quic, bool voice)
    {
        var s = S(quic, voice ? [SiteGroup.DiscordVoice] : [SiteGroup.Steam]);
        Assert.NotEqual("--new", B(s)[^1]);
    }
}
