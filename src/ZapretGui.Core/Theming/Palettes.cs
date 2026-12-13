namespace ZapretGui.Core.Theming;

/// <summary>Bir paletin bir moddaki 10 rengi (hepsi "#RRGGBB").</summary>
public sealed record PaletteColors(string Bg, string Card, string CardHover, string Input, string Border,
    string Text, string Muted, string Accent, string Accent2, string AccentFg)
{
    /// <summary>"F1F5F9, FFFFFF, ..." biçimindeki 10 değerli listeyi okur (sıra: Bg, Card, CardHover, Input, Border, Text, Muted, Accent, Accent2, AccentFg).</summary>
    public static PaletteColors Parse(string csv)
    {
        var v = csv.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(Hex.Normalize).ToArray();
        if (v.Length != 10) throw new ArgumentException($"Palet 10 renk içermeli, {v.Length} bulundu.", nameof(csv));
        return new(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], v[9]);
    }

    public IReadOnlyList<string> All => [Bg, Card, CardHover, Input, Border, Text, Muted, Accent, Accent2, AccentFg];
}

/// <summary>Bir palet: açık ve koyu mod renkleri ile kutucukta gösterilen renk noktaları.</summary>
public sealed record Palette(string Id, string Name, PaletteColors Light, PaletteColors Dark, IReadOnlyList<string> Swatches);

public static class Palettes
{
    public const string DefaultId = "gece";

    private static Palette P(string id, string name, string light, string dark, string swatches) =>
        new(id, name, PaletteColors.Parse(light), PaletteColors.Parse(dark),
            swatches.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Hex.Normalize).ToArray());

    public static IReadOnlyList<Palette> All { get; } =
    [
        P("gece", "Gece",
            "F1F5F9, FFFFFF, E2E8F0, F8FAFC, CBD5E1, 0F172A, 475569, 0284C7, 7C3AED, FFFFFF",
            "0F172A, 1E293B, 273449, 0B1222, 334155, E2E8F0, 94A3B8, 38BDF8, 8B5CF6, 0F172A",
            "0F172A 1E293B 38BDF8 8B5CF6 E2E8F0"),
        P("latte", "Latte",
            "EDE0D4, F6EEE6, E6CCB2, FBF7F2, DDB892, 3B2A1E, 7F5539, 9C6644, B08968, FFFFFF",
            "2A1D14, 3A291D, 4A3426, 22170F, 7F5539, EDE0D4, C9A887, DDB892, B08968, 2A1D14",
            "ede0d4 e6ccb2 ddb892 b08968 7f5539 9c6644"),
        P("kum", "Kum",
            "EDEDE9, F5EBE0, E3D5CA, FBF8F4, D6CCC2, 3D3530, 6E625A, 8A7462, D5BDAF, FFFFFF",
            "24201D, 322C28, 3E3732, 1C1916, 5A4F47, EDEDE9, D6CCC2, D5BDAF, E3D5CA, 24201D",
            "edede9 d6ccc2 f5ebe0 e3d5ca d5bdaf"),
        P("seftali", "Şeftali",
            "FFF3EC, FFFFFF, FFE3D6, FFFAF7, FFB4A2, 3F3B47, 6D6875, A36F7A, E5989B, FFFFFF",
            "2B2830, 3A3640, 47424E, 232027, 6D6875, FFE9DE, D9B8B2, FFB4A2, E5989B, 2B2830",
            "ffcdb2 ffb4a2 e5989b b5838d 6d6875"),
        P("bordo", "Bordo",
            "FFF6DF, FFFBEF, FFE6A7, FFFDF6, E3C98A, 432818, 7A5236, 6F1D1B, 99582A, FFE6A7",
            "241509, 432818, 54331F, 1C1007, 6E4A2E, FFE6A7, BB9457, BB9457, 99582A, 241509",
            "6f1d1b bb9457 432818 99582a ffe6a7"),
        P("zeytin", "Zeytin",
            "FEFAE0, FFFDF0, F3EBC4, FFFEF7, DDD3A6, 283618, 5A6434, 606C38, BC6C25, FEFAE0",
            "1A2310, 283618, 344522, 141B0C, 4A5A2C, FEFAE0, C9C49A, DDA15E, BC6C25, 1A2310",
            "606c38 283618 fefae0 dda15e bc6c25"),
        P("lacivert", "Lacivert",
            "E0E1DD, F2F3F0, D3D6D6, FAFAF8, C2C8CF, 0D1B2A, 415A77, 415A77, 778DA9, FFFFFF",
            "0D1B2A, 1B263B, 253350, 091420, 415A77, E0E1DD, 8FA2BC, 778DA9, 415A77, 0D1B2A",
            "0d1b2a 1b263b 415a77 778da9 e0e1dd"),
        P("kizil", "Kızıl",
            "F5F3F4, FFFFFF, EBE7E8, FFFFFF, D3D3D3, 161A1D, 5F5859, A4161A, E5383B, FFFFFF",
            "0B090A, 161A1D, 22272B, 070607, 3A3436, F5F3F4, B1A7A6, E5383B, BA181B, FFFFFF",
            "0b090a 161a1d 660708 a4161a ba181b e5383b"),
        P("komur", "Kömür",
            "EAE0D5, F5EFE8, DED0C0, FBF8F4, C6AC8F, 0A0908, 5E503F, 22333B, 5E503F, EAE0D5",
            "0A0908, 22333B, 2C414B, 060505, 3D4F57, EAE0D5, C6AC8F, C6AC8F, 5E503F, 0A0908",
            "0a0908 22333b eae0d5 c6ac8f 5e503f"),
    ];

    /// <summary>Bilinmeyen, boş ya da null kimlik için varsayılan palet ("gece") döner.</summary>
    public static Palette Get(string? id) =>
        All.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) ?? All[0];
}

internal static class Hex
{
    /// <summary>"#abc123" / "ABC123" → "#ABC123"; geçersizse ArgumentException.</summary>
    public static string Normalize(string s)
    {
        var t = s.Trim().TrimStart('#');
        if (t.Length != 6 || !t.All(Uri.IsHexDigit)) throw new ArgumentException($"Geçersiz renk: {s}", nameof(s));
        return "#" + t.ToUpperInvariant();
    }
}
