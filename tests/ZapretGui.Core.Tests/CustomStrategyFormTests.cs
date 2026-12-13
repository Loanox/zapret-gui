using ZapretGui.Core.Strategy;

namespace ZapretGui.Core.Tests;

public class CustomStrategyFormTests
{
    private static CustomStrategyForm F(string[]? methods = null, string splitPos = "", string ttl = "", string autoTtl = "",
        string[]? fooling = null, string repeats = "") =>
        new()
        {
            Methods = methods ?? ["multisplit"],
            SplitPos = splitPos,
            Ttl = ttl,
            AutoTtl = autoTtl,
            Fooling = fooling ?? [],
            Repeats = repeats,
        };

    [Fact]
    public void Valid_fields_become_strategy()
    {
        var r = F(["multisplit", "fake"], " 2 ", "5", "", ["md5sig", "badseq"], "6").Parse();

        Assert.Empty(r.Errors);
        Assert.Equal(new CustomStrategy("fake,multisplit", "2", null, 5, null, "badseq,md5sig", 6), r.Strategy);
    }

    [Fact]
    public void Empty_fields_become_null()
    {
        var r = F().Parse();

        Assert.Empty(r.Errors);
        Assert.Equal(new CustomStrategy("multisplit"), r.Strategy);
    }

    [Fact]
    public void Ttl_zero_is_rejected_on_ttl_field()
    {
        var r = F(ttl: "0").Parse();

        Assert.Null(r.Strategy);
        Assert.Equal("TTL 1-64 arasında olmalı.", r.Errors[CustomStrategyForm.TtlField]);
    }

    [Fact]
    public void Non_numbers_are_rejected_per_field()
    {
        var r = F(ttl: "abc", autoTtl: "x", repeats: "1.5").Parse();

        Assert.Null(r.Strategy);
        Assert.Equal("Bir tam sayı girin.", r.Errors[CustomStrategyForm.TtlField]);
        Assert.Equal("Bir tam sayı girin.", r.Errors[CustomStrategyForm.AutoTtlField]);
        Assert.Equal("Bir tam sayı girin.", r.Errors[CustomStrategyForm.RepeatsField]);
    }

    [Fact]
    public void Every_bad_field_gets_its_own_error()
    {
        var r = F(methods: [], splitPos: "2%", autoTtl: "99", repeats: "0").Parse();

        Assert.Null(r.Strategy);
        Assert.Equal("Yöntem boş olamaz.", r.Errors[CustomStrategyForm.MethodField]);
        Assert.Equal("Geçersiz bölme konumu: 2%", r.Errors[CustomStrategyForm.SplitPosField]);
        Assert.Equal("Otomatik TTL 1-64 arasında olmalı.", r.Errors[CustomStrategyForm.AutoTtlField]);
        Assert.Equal("Tekrar sayısı 1-20 arasında olmalı.", r.Errors[CustomStrategyForm.RepeatsField]);
    }

    [Fact]
    public void Ttl_and_autottl_together_error_on_ttl_field()
    {
        var r = F(ttl: "4", autoTtl: "2").Parse();

        Assert.Null(r.Strategy);
        Assert.Equal("TTL ile otomatik TTL birlikte verilemez.", r.Errors[CustomStrategyForm.TtlField]);
        Assert.False(r.Errors.ContainsKey(CustomStrategyForm.AutoTtlField));
    }

    [Fact]
    public void Unknown_method_or_fooling_is_rejected()
    {
        var r = F(methods: ["split"], fooling: ["evil"]).Parse();

        Assert.Equal("Geçersiz yöntem: split", r.Errors[CustomStrategyForm.MethodField]);
        Assert.Equal("Geçersiz fooling: evil", r.Errors[CustomStrategyForm.FoolingField]);
    }

    [Fact]
    public void From_round_trips_strategy()
    {
        var c = new CustomStrategy("fake,multidisorder", "midsld", null, null, 2, "md5sig", 6);

        var form = CustomStrategyForm.From(c);

        Assert.Equal(["fake", "multidisorder"], form.Methods);
        Assert.Equal("midsld", form.SplitPos);
        Assert.Equal("", form.Ttl);
        Assert.Equal("2", form.AutoTtl);
        Assert.Equal("6", form.Repeats);
        Assert.Equal(c, form.Parse().Strategy);
    }
}
