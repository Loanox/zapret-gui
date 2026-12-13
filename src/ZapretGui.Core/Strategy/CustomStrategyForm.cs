using System.Globalization;

namespace ZapretGui.Core.Strategy;

public record CustomStrategyFormResult(CustomStrategy? Strategy, IReadOnlyDictionary<string, string> Errors);

/// <summary>Gelişmiş sekmedeki metin alanlarını doğrulanmış bir <see cref="CustomStrategy"/>'ye çevirir.</summary>
public sealed class CustomStrategyForm
{
    public const string MethodField = "Method";
    public const string SplitPosField = "SplitPos";
    public const string TtlField = "Ttl";
    public const string AutoTtlField = "AutoTtl";
    public const string FoolingField = "Fooling";
    public const string RepeatsField = "Repeats";

    public static IReadOnlyList<string> MethodOptions { get; } =
        ["syndata", "fake", "multisplit", "multidisorder", "fakedsplit", "fakeddisorder", "hostfakesplit"];

    public static IReadOnlyList<string> FoolingOptions { get; } = ["badseq", "md5sig", "badsum", "datanoack"];

    private const string KnownMethod = "fake";

    public IReadOnlyCollection<string> Methods { get; init; } = [];
    public string SplitPos { get; init; } = "";
    public string Ttl { get; init; } = "";
    public string AutoTtl { get; init; } = "";
    public IReadOnlyCollection<string> Fooling { get; init; } = [];
    public string Repeats { get; init; } = "";

    /// <summary>Formda alanı olmayan değer; olduğu gibi korunur.</summary>
    public int? SplitSeqOvl { get; init; }
    public string? FakeTlsMod { get; init; }

    public static CustomStrategyForm From(CustomStrategy c) => new()
    {
        Methods = c.Method.Split(',', StringSplitOptions.RemoveEmptyEntries),
        SplitPos = c.SplitPos ?? "",
        Ttl = c.Ttl?.ToString(CultureInfo.InvariantCulture) ?? "",
        AutoTtl = c.AutoTtl?.ToString(CultureInfo.InvariantCulture) ?? "",
        Fooling = c.Fooling?.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? [],
        Repeats = c.Repeats?.ToString(CultureInfo.InvariantCulture) ?? "",
        SplitSeqOvl = c.SplitSeqOvl,
        FakeTlsMod = c.FakeTlsMod,
    };

    public CustomStrategyFormResult Parse()
    {
        var errors = new Dictionary<string, string>();

        var method = JoinOrdered(Methods, MethodOptions);
        Check(errors, MethodField, new Preset("x", "x", "x", method ?? ""));

        var splitPos = NullIfBlank(SplitPos);
        if (splitPos is not null) Check(errors, SplitPosField, new Preset("x", "x", "x", KnownMethod, SplitPos: splitPos));

        var ttl = ParseInt(errors, TtlField, Ttl);
        if (ttl is not null) Check(errors, TtlField, new Preset("x", "x", "x", KnownMethod, Ttl: ttl));

        var autoTtl = ParseInt(errors, AutoTtlField, AutoTtl);
        if (autoTtl is not null) Check(errors, AutoTtlField, new Preset("x", "x", "x", KnownMethod, AutoTtl: autoTtl));

        var fooling = JoinOrdered(Fooling, FoolingOptions);
        if (fooling is not null) Check(errors, FoolingField, new Preset("x", "x", "x", KnownMethod, Fooling: fooling));

        var repeats = ParseInt(errors, RepeatsField, Repeats);
        if (repeats is not null) Check(errors, RepeatsField, new Preset("x", "x", "x", KnownMethod, Repeats: repeats));

        if (errors.Count > 0) return new CustomStrategyFormResult(null, errors);

        var strategy = new CustomStrategy(method!, splitPos, SplitSeqOvl, ttl, autoTtl, fooling, repeats, FakeTlsMod);
        // Alan alan geçen değerlerde kalan tek kural TTL ile otomatik TTL'nin birlikte verilmemesi.
        Check(errors, TtlField, new Preset("x", "x", "x", strategy.Method, strategy.SplitPos, strategy.SplitSeqOvl,
            strategy.Ttl, strategy.AutoTtl, strategy.Fooling, strategy.Repeats, strategy.FakeTlsMod));
        return errors.Count > 0 ? new CustomStrategyFormResult(null, errors) : new CustomStrategyFormResult(strategy, errors);
    }

    private static void Check(Dictionary<string, string> errors, string field, Preset p)
    {
        try { ArgValidator.Validate(p); }
        catch (ArgumentException e) { errors.TryAdd(field, e.Message); }
    }

    private static int? ParseInt(Dictionary<string, string> errors, string field, string raw)
    {
        var s = NullIfBlank(raw);
        if (s is null) return null;
        if (int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var v)) return v;
        errors[field] = "Bir tam sayı girin.";
        return null;
    }

    /// <summary>Bilinen değerleri sabit sırayla, bilinmeyenleri sonda birleştirir; boşsa null.</summary>
    private static string? JoinOrdered(IReadOnlyCollection<string> selected, IReadOnlyList<string> order)
    {
        var items = selected.Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().ToList();
        if (items.Count == 0) return null;
        var known = order.Where(items.Contains);
        var unknown = items.Where(x => !order.Contains(x));
        return string.Join(",", known.Concat(unknown));
    }

    private static string? NullIfBlank(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
