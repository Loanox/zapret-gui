using ZapretGui.Core;
using ZapretGui.Core.Settings;
using ZapretGui.Core.Strategy;

namespace ZapretGui.Core.Tests;

public class StrategyMatrixTests
{
    [Fact]
    public void Deep_has_sane_size_and_unique_ids()
    {
        var d = StrategyMatrix.Deep();
        Assert.InRange(d.Count, 120, 300);
        Assert.Equal(d.Count, d.Select(p => p.Id).Distinct().Count());
        Assert.Equal("deep-001", d[0].Id);
        Assert.Equal("Tarama 001", d[0].Name);
        Assert.All(d, p => Assert.False(string.IsNullOrWhiteSpace(p.Description)));
    }

    [Fact]
    public void Every_candidate_validates()
    {
        foreach (var p in StrategyMatrix.Deep()) ArgValidator.Validate(p);
    }

    [Fact]
    public void Known_good_families_come_first()
    {
        var d = StrategyMatrix.Deep();
        Assert.Equal("fake,multidisorder", d[0].Method);
        Assert.Equal("1,midsld", d[0].SplitPos);
        Assert.Equal("badseq", d[0].Fooling);
        Assert.Null(d[0].Repeats);
        Assert.Equal("fake,multidisorder", d[1].Method);
        Assert.Equal("1,midsld", d[1].SplitPos);
        Assert.Equal("badseq,md5sig", d[1].Fooling);
        Assert.Equal(6, d[1].Repeats);
    }

    [Fact]
    public void Argument_lists_do_not_repeat()
    {
        var s = new AppSettings();
        var args = StrategyMatrix.Deep().Select(p => string.Join(" ", ArgumentBuilder.Build(s, p, Paths.Default))).ToList();
        Assert.Equal(args.Count, args.Distinct().Count());
    }

    [Fact]
    public void Matrix_covers_requested_dimensions()
    {
        var d = StrategyMatrix.Deep();
        for (var t = 1; t <= 12; t++) Assert.Contains(d, p => p.Method == "fake" && p.Ttl == t);
        for (var a = 1; a <= 3; a++) Assert.Contains(d, p => p.AutoTtl == a);
        Assert.Contains(d, p => p.FakeTlsMod == "rnd,dupsid,sni=www.google.com");
        Assert.Contains(d, p => p.SplitSeqOvl == 652);
        Assert.Contains(d, p => p.Method == "syndata");
    }

    [Theory]
    [InlineData("rnd,dupsid,sni=www.google.com", true)]
    [InlineData("none", true)]
    [InlineData("padencap,rndsni", true)]
    [InlineData("sni=a b", false)]
    [InlineData("rm -rf", false)]
    [InlineData("rnd;calc", false)]
    [InlineData("sni=", false)]
    [InlineData("sni=nodot", false)]
    [InlineData("", false)]
    public void FakeTlsMod_validation(string v, bool ok)
    {
        var p = new Preset("x", "x", "x", "fake", FakeTlsMod: v);
        if (ok) ArgValidator.Validate(p);
        else Assert.Throws<ArgumentException>(() => ArgValidator.Validate(p));
    }

    [Fact]
    public void ArgumentBuilder_adds_fake_tls_mod_after_fooling()
    {
        var p = new Preset("x", "x", "x", "fake", Fooling: "badseq", Repeats: 6, FakeTlsMod: "rnd,dupsid,sni=www.google.com");
        var a = ArgumentBuilder.Build(new AppSettings(), p, Paths.Default).ToList();
        var f = a.IndexOf("--dpi-desync-fooling=badseq");
        Assert.Equal("--dpi-desync-fake-tls-mod=rnd,dupsid,sni=www.google.com", a[f + 1]);
    }

    [Fact]
    public void Custom_keeps_fake_tls_mod_through_builder_and_form()
    {
        var c = new CustomStrategy("fake", Fooling: "badseq", FakeTlsMod: "rnd");
        var s = new AppSettings { Custom = c };
        Assert.Contains("--dpi-desync-fake-tls-mod=rnd", ArgumentBuilder.Build(s, PresetCatalog.All[0], Paths.Default));
        var r = CustomStrategyForm.From(c).Parse();
        Assert.Equal("rnd", r.Strategy!.FakeTlsMod);
    }

    [Fact]
    public void Every_candidate_survives_form_round_trip_unchanged()
    {
        foreach (var p in StrategyMatrix.Deep())
        {
            var c = new CustomStrategy(p.Method, p.SplitPos, p.SplitSeqOvl, p.Ttl, p.AutoTtl, p.Fooling, p.Repeats, p.FakeTlsMod);
            var r = CustomStrategyForm.From(c).Parse();
            Assert.True(r.Strategy is not null, $"{p.Id}: {string.Join(";", r.Errors.Values)}");
            Assert.Equal(c, r.Strategy);
        }
    }
}
