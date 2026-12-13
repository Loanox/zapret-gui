using ZapretGui.Core.Settings;

namespace ZapretGui.Core.Theming;

/// <summary>Palete bağlı olmayan, yalnız moda bağlı anlamsal renkler; AmberFg, uyarı düğmesinin yazı rengidir.</summary>
public sealed record SemanticColors(string Green, string Amber, string Red, string Gray, string AmberFg);

/// <summary>Seçilen mod ve paletin çözülmüş hali.</summary>
public sealed record ResolvedTheme(string PaletteId, bool IsDark, PaletteColors Colors, SemanticColors Semantic,
    string WindowStart, string WindowMid, string WindowEnd);

public static class ThemeResolver
{
    public const byte SoftAlpha = 0x26;
    public const byte PurpleSoftAlpha = 0x33;

    public static readonly SemanticColors DarkSemantic = new("#22C55E", "#F59E0B", "#EF4444", "#64748B", "#3B2303");
    public static readonly SemanticColors LightSemantic = new("#16A34A", "#B45309", "#DC2626", "#64748B", "#FFFFFF");

    /// <summary>Light/Dark sabittir; System için Windows'un AppsUseLightTheme değeri (1 = açık) kullanılır, okunamazsa (null) koyu.</summary>
    public static bool IsDark(ThemeMode mode, int? appsUseLightTheme) => mode switch
    {
        ThemeMode.Light => false,
        ThemeMode.Dark => true,
        _ => appsUseLightTheme != 1,
    };

    public static ResolvedTheme Resolve(ThemeMode mode, string? paletteId, int? appsUseLightTheme)
    {
        var palette = Palettes.Get(paletteId);
        var dark = IsDark(mode, appsUseLightTheme);
        var c = dark ? palette.Dark : palette.Light;
        var (start, mid, end) = WindowGradient(c.Bg, dark);
        return new(palette.Id, dark, c, dark ? DarkSemantic : LightSemantic, start, mid, end);
    }

    /// <summary>"#RRGGBB" + alfa → "#AARRGGBB".</summary>
    public static string Soft(string hex, byte alpha = SoftAlpha) => "#" + alpha.ToString("X2") + Hex.Normalize(hex)[1..];

    /// <summary>Pencere zemini: Bg → Bg'nin %4 açık (koyu mod) / koyu (açık mod) tonu → Bg.</summary>
    public static (string Start, string Mid, string End) WindowGradient(string bg, bool dark)
    {
        var b = Hex.Normalize(bg);
        return (b, Mix(b, dark ? 255 : 0, 0.04), b);
    }

    private static string Mix(string hex, int target, double amount)
    {
        string Ch(int i)
        {
            var v = Convert.ToInt32(hex.Substring(1 + i * 2, 2), 16);
            return ((int)Math.Round(v + (target - v) * amount)).ToString("X2");
        }
        return "#" + Ch(0) + Ch(1) + Ch(2);
    }
}
