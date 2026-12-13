using ZapretGui.Core.Settings;
using ZapretGui.Core.Theming;

namespace ZapretGui.Core.Tests;

public class ThemeTests
{
    private static readonly string[] ExpectedIds = ["gece", "latte", "kum", "seftali", "bordo", "zeytin", "lacivert", "kizil", "komur"];

    [Fact]
    public void Table_has_nine_unique_palettes_with_ten_valid_colors_per_mode()
    {
        Assert.Equal(ExpectedIds, Palettes.All.Select(p => p.Id));
        Assert.Equal(9, Palettes.All.Select(p => p.Id).Distinct().Count());
        foreach (var p in Palettes.All)
        {
            Assert.Equal(10, p.Light.All.Count);
            Assert.Equal(10, p.Dark.All.Count);
            Assert.All(p.Light.All.Concat(p.Dark.All).Concat(p.Swatches), c => Assert.Matches("^#[0-9A-F]{6}$", c));
            Assert.InRange(p.Swatches.Count, 5, 6);
            Assert.False(string.IsNullOrWhiteSpace(p.Name));
        }
    }

    [Fact]
    public void Table_values_match_spec_spot_checks()
    {
        var gece = Palettes.Get("gece");
        Assert.Equal("#F1F5F9", gece.Light.Bg);
        Assert.Equal("#0284C7", gece.Light.Accent);
        Assert.Equal("#0B1222", gece.Dark.Input);
        Assert.Equal("#8B5CF6", gece.Dark.Accent2);
        var komur = Palettes.Get("komur");
        Assert.Equal("#22333B", komur.Dark.Card);
        Assert.Equal("#0A0908", komur.Dark.AccentFg);
        Assert.Equal("Şeftali", Palettes.Get("seftali").Name);
        Assert.Equal("Kızıl", Palettes.Get("kizil").Name);
        Assert.Equal("#FFFFFF", Palettes.Get("kizil").Dark.AccentFg);
        Assert.Equal("#BB9457", Palettes.Get("bordo").Dark.Accent);
    }

    [Theory]
    [InlineData("nope")]
    [InlineData("")]
    [InlineData(null)]
    public void Unknown_palette_falls_back_to_gece(string? id) => Assert.Equal("gece", Palettes.Get(id).Id);

    [Fact]
    public void Palette_lookup_is_case_insensitive() => Assert.Equal("latte", Palettes.Get("LATTE").Id);

    [Theory]
    [InlineData(ThemeMode.Light, null, false)]
    [InlineData(ThemeMode.Light, 0, false)]
    [InlineData(ThemeMode.Dark, 1, true)]
    [InlineData(ThemeMode.Dark, null, true)]
    [InlineData(ThemeMode.System, 1, false)]
    [InlineData(ThemeMode.System, 0, true)]
    [InlineData(ThemeMode.System, null, true)]
    public void Mode_resolution(ThemeMode mode, int? registry, bool dark) => Assert.Equal(dark, ThemeResolver.IsDark(mode, registry));

    [Fact]
    public void Resolve_picks_mode_colors_and_semantics()
    {
        var light = ThemeResolver.Resolve(ThemeMode.System, "latte", 1);
        Assert.False(light.IsDark);
        Assert.Equal("#EDE0D4", light.Colors.Bg);
        Assert.Equal("#16A34A", light.Semantic.Green);
        var dark = ThemeResolver.Resolve(ThemeMode.System, "latte", 0);
        Assert.True(dark.IsDark);
        Assert.Equal("#2A1D14", dark.Colors.Bg);
        Assert.Equal("#22C55E", dark.Semantic.Green);
        Assert.Equal("gece", ThemeResolver.Resolve(ThemeMode.Dark, "yok", null).PaletteId);
    }

    [Fact]
    public void Semantic_colors_match_spec()
    {
        Assert.Equal(("#22C55E", "#F59E0B", "#EF4444", "#64748B"),
            (ThemeResolver.DarkSemantic.Green, ThemeResolver.DarkSemantic.Amber, ThemeResolver.DarkSemantic.Red, ThemeResolver.DarkSemantic.Gray));
        Assert.Equal(("#16A34A", "#B45309", "#DC2626", "#64748B"),
            (ThemeResolver.LightSemantic.Green, ThemeResolver.LightSemantic.Amber, ThemeResolver.LightSemantic.Red, ThemeResolver.LightSemantic.Gray));
    }

    [Fact]
    public void Soft_adds_alpha()
    {
        Assert.Equal("#2622C55E", ThemeResolver.Soft("#22C55E"));
        Assert.Equal("#338B5CF6", ThemeResolver.Soft("8B5CF6", ThemeResolver.PurpleSoftAlpha));
    }

    [Fact]
    public void Window_gradient_lightens_dark_and_darkens_light()
    {
        var (s, m, e) = ThemeResolver.WindowGradient("#0F172A", dark: true);
        Assert.Equal("#0F172A", s);
        Assert.Equal("#0F172A", e);
        Assert.Equal("#192033", m);
        var (_, ml, _) = ThemeResolver.WindowGradient("#F1F5F9", dark: false);
        Assert.Equal("#E7EBEF", ml);
    }

    [Fact]
    public void Settings_defaults_and_clone_include_theme()
    {
        var s = new AppSettings();
        Assert.Equal(ThemeMode.System, s.Theme);
        Assert.Equal("gece", s.PaletteId);
        var c = new AppSettings { Theme = ThemeMode.Dark, PaletteId = "kum" }.Clone();
        Assert.Equal(ThemeMode.Dark, c.Theme);
        Assert.Equal("kum", c.PaletteId);
    }

    [Fact]
    public void Old_settings_file_without_theme_fields_loads_with_defaults()
    {
        var path = Path.Combine(Path.GetTempPath(), "zgui-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, "{ \"PresetId\": \"vodafone-1\", \"Quic\": true }");
            var s = SettingsStore.Load(path);
            Assert.True(s.Quic);
            Assert.Equal(ThemeMode.System, s.Theme);
            Assert.Equal("gece", s.PaletteId);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Theme_roundtrips_through_store()
    {
        var path = Path.Combine(Path.GetTempPath(), "zgui-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            SettingsStore.Save(path, new AppSettings { Theme = ThemeMode.Light, PaletteId = "zeytin" });
            var s = SettingsStore.Load(path);
            Assert.Equal(ThemeMode.Light, s.Theme);
            Assert.Equal("zeytin", s.PaletteId);
        }
        finally { File.Delete(path); }
    }
}

public class AppearanceStoreTests
{
    private static string TempDir()
    {
        var d = Path.Combine(Path.GetTempPath(), "zgui-ap-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    [Fact]
    public void Roundtrip_creates_missing_folder()
    {
        var d = TempDir();
        try
        {
            var f = Path.Combine(d, "alt", "gorunum.json");
            AppearanceStore.Save(f, new Appearance(ThemeMode.Dark, "kum"));
            Assert.Equal(new Appearance(ThemeMode.Dark, "kum"), AppearanceStore.Load(f));
        }
        finally { Directory.Delete(d, true); }
    }

    [Fact]
    public void Missing_file_gives_defaults()
    {
        var d = TempDir();
        try { Assert.Equal(new Appearance(), AppearanceStore.Load(Path.Combine(d, "yok.json"))); }
        finally { Directory.Delete(d, true); }
    }

    [Fact]
    public void Missing_file_falls_back_to_legacy_settings()
    {
        var d = TempDir();
        try
        {
            var legacy = Path.Combine(d, "ayarlar.json");
            SettingsStore.Save(legacy, new AppSettings { Theme = ThemeMode.Light, PaletteId = "latte" });
            Assert.Equal(new Appearance(ThemeMode.Light, "latte"), AppearanceStore.Load(Path.Combine(d, "gorunum.json"), legacy));
        }
        finally { Directory.Delete(d, true); }
    }

    [Fact]
    public void Own_file_wins_over_legacy()
    {
        var d = TempDir();
        try
        {
            var legacy = Path.Combine(d, "ayarlar.json");
            var f = Path.Combine(d, "gorunum.json");
            SettingsStore.Save(legacy, new AppSettings { Theme = ThemeMode.Light, PaletteId = "latte" });
            AppearanceStore.Save(f, new Appearance(ThemeMode.Dark, "komur"));
            Assert.Equal(new Appearance(ThemeMode.Dark, "komur"), AppearanceStore.Load(f, legacy));
        }
        finally { Directory.Delete(d, true); }
    }

    [Fact]
    public void Corrupt_files_give_defaults()
    {
        var d = TempDir();
        try
        {
            var f = Path.Combine(d, "gorunum.json");
            File.WriteAllText(f, "{ bozuk");
            Assert.Equal(new Appearance(), AppearanceStore.Load(f));
            File.Delete(f);
            var legacy = Path.Combine(d, "ayarlar.json");
            File.WriteAllText(legacy, "{ bozuk");
            Assert.Equal(new Appearance(), AppearanceStore.Load(f, legacy));
        }
        finally { Directory.Delete(d, true); }
    }
}
