namespace ZapretGui.Core.Strategy;

/// <summary>Derin tarama için aday yöntemler: bilinen iyi aileler önde, basitten karmaşığa.</summary>
public static class StrategyMatrix
{
    private sealed record Cand(string Method, string? SplitPos = null, int? SeqOvl = null, int? Ttl = null,
        int? AutoTtl = null, string? Fooling = null, int? Repeats = null, string? TlsMod = null);

    private const string Google = "rnd,dupsid,sni=www.google.com";

    private static readonly string[] SplitPositions = ["1", "2", "midsld", "sniext+1", "1,midsld", "1,sniext+1,host+1,midsld"];
    private static readonly string[] Foolings = ["badseq", "md5sig", "badsum", "badseq,md5sig"];

    private static readonly Lazy<IReadOnlyList<Preset>> DeepList = new(Generate);

    public static IReadOnlyList<Preset> Deep() => DeepList.Value;

    private static IReadOnlyList<Preset> Generate()
    {
        var list = new List<Cand>
        {
            // Evde ölçülen aile (Vodafone): tüm siteleri açan iki yöntem, sonra kısmi açan.
            new("fake,multidisorder", "1,midsld", Fooling: "badseq"),
            new("fake,multidisorder", "1,midsld", Fooling: "badseq,md5sig", Repeats: 6),
            new("fake", Fooling: "badseq", TlsMod: Google),
        };

        // strateji-tara.ps1'deki 30 yöntem.
        list.AddRange(
        [
            new("multisplit", "1"),
            new("multisplit", "1,midsld"),
            new("multisplit", "sniext+1"),
            new("multisplit", "1", SeqOvl: 681),
            new("multisplit", "2,sld", SeqOvl: 652),
            new("multidisorder", "1,midsld"),
            new("multidisorder", "1,sniext+1,host+1,midsld"),
            new("fake", Fooling: "badseq"),
            new("fake", Fooling: "md5sig"),
            new("fake", Fooling: "badsum"),
            new("fake", Ttl: 1), new("fake", Ttl: 2), new("fake", Ttl: 3), new("fake", Ttl: 4),
            new("fake", Ttl: 6), new("fake", Ttl: 8),
            new("fake", AutoTtl: 2),
            new("fake", Fooling: "badseq", Repeats: 6),
            new("fake,multisplit", "1", Fooling: "badseq"),
            new("fake,multisplit", "1", Fooling: "md5sig"),
            new("fake,multisplit", "1", Ttl: 3),
            new("fake,multidisorder", "1,midsld", Fooling: "badseq"),
            new("fakedsplit", "1", Fooling: "badseq"),
            new("fakedsplit", "1", Ttl: 3),
            new("fakeddisorder", "1", Fooling: "badseq"),
            new("hostfakesplit", Fooling: "badseq"),
            new("syndata"),
            new("syndata,multisplit", "1"),
        ]);

        // Genişletme: sahte paketin ömrü.
        for (var t = 1; t <= 12; t++) list.Add(new("fake", Ttl: t));
        for (var a = 1; a <= 3; a++) list.Add(new("fake", AutoTtl: a));

        // Genişletme: sahte TLS değişikliği.
        foreach (var f in Foolings) list.Add(new("fake", Fooling: f, TlsMod: Google));
        list.Add(new("fake,multidisorder", "1,midsld", Fooling: "badseq", TlsMod: Google));
        list.Add(new("fake,multisplit", "1", Fooling: "badseq", TlsMod: Google));

        // Genişletme: bölme + ters sıra, bozma yöntemsiz.
        foreach (var m in new[] { "multisplit", "multidisorder" })
            foreach (var sp in SplitPositions)
                list.Add(new(m, sp));

        // Genişletme: çakışma (seqovl).
        foreach (var m in new[] { "multisplit", "multidisorder" })
            foreach (var sp in new[] { "1", "2" })
                foreach (var ov in new[] { 1, 652, 681 })
                    list.Add(new(m, sp, SeqOvl: ov));

        // Genişletme: sahte paket içeren yöntemler x bölme konumu x bozma yöntemi.
        foreach (var m in new[] { "fake,multidisorder", "fake,multisplit", "fakedsplit", "fakeddisorder" })
            foreach (var sp in SplitPositions)
                foreach (var f in Foolings)
                    list.Add(new(m, sp, Fooling: f));

        // Genişletme: 6 tekrarlı güçlü hali.
        foreach (var m in new[] { "fake,multidisorder", "fake,multisplit" })
            foreach (var sp in SplitPositions)
                foreach (var f in Foolings)
                    list.Add(new(m, sp, Fooling: f, Repeats: 6));

        var seen = new HashSet<Cand>();
        var result = new List<Preset>();
        foreach (var c in list)
        {
            if (!seen.Add(c)) continue;
            var n = result.Count + 1;
            result.Add(new Preset($"deep-{n:000}", $"Tarama {n:000}", Describe(c), c.Method, c.SplitPos, c.SeqOvl,
                c.Ttl, c.AutoTtl, c.Fooling, c.Repeats, c.TlsMod));
        }
        return result;
    }

    /// <summary>Kayıtlı özel yöntemin kısa özeti.</summary>
    public static string Describe(CustomStrategy c) =>
        Describe(new Cand(c.Method, c.SplitPos, c.SplitSeqOvl, c.Ttl, c.AutoTtl, c.Fooling, c.Repeats, c.FakeTlsMod));

    /// <summary>Yöntemin kısa, sade Türkçe özeti (ör. "fake, TTL 4").</summary>
    private static string Describe(Cand c)
    {
        var parts = new List<string> { c.Method.Replace(",", "+") };
        if (c.SplitPos is not null) parts.Add($"bölme {c.SplitPos}");
        if (c.SeqOvl is not null) parts.Add($"çakışma {c.SeqOvl}");
        if (c.Ttl is not null) parts.Add($"TTL {c.Ttl}");
        if (c.AutoTtl is not null) parts.Add($"otomatik TTL {c.AutoTtl}");
        if (c.Fooling is not null) parts.Add($"bozma {c.Fooling}");
        if (c.Repeats is not null) parts.Add($"{c.Repeats} tekrar");
        if (c.TlsMod is not null) parts.Add("sahte TLS değişik");
        return string.Join(", ", parts);
    }
}
