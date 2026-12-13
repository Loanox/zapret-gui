using System.Text.RegularExpressions;

namespace ZapretGui.Core.Strategy;

public static class ArgValidator
{
    private static readonly HashSet<string> Methods = ["fake", "multisplit", "multidisorder", "fakedsplit", "fakeddisorder", "hostfakesplit", "syndata"];
    private static readonly HashSet<string> FoolingValues = ["md5sig", "badseq", "badsum", "datanoack"];
    private static readonly HashSet<string> FakeTlsModValues = ["none", "rnd", "rndsni", "dupsid", "padencap"];
    private static readonly Regex DomainRegex = new(@"\A[a-zA-Z0-9]([a-zA-Z0-9-]*[a-zA-Z0-9])?(\.[a-zA-Z0-9]([a-zA-Z0-9-]*[a-zA-Z0-9])?)+\z", RegexOptions.Compiled);
    private static readonly Regex SplitPosRegex = new(@"\A[a-z0-9+,-]+\z", RegexOptions.Compiled);

    public static void Validate(Preset p)
    {
        if (string.IsNullOrEmpty(p.Method))
            throw new ArgumentException("Yöntem boş olamaz.");
        foreach (var m in p.Method.Split(','))
            if (!Methods.Contains(m))
                throw new ArgumentException($"Geçersiz yöntem: {m}");

        if (p.SplitPos is not null && !SplitPosRegex.IsMatch(p.SplitPos))
            throw new ArgumentException($"Geçersiz bölme konumu: {p.SplitPos}");

        if (p.Ttl is not null and (< 1 or > 64))
            throw new ArgumentException("TTL 1-64 arasında olmalı.");
        if (p.AutoTtl is not null and (< 1 or > 64))
            throw new ArgumentException("Otomatik TTL 1-64 arasında olmalı.");
        if (p.Repeats is not null and (< 1 or > 20))
            throw new ArgumentException("Tekrar sayısı 1-20 arasında olmalı.");
        if (p.Ttl is not null && p.AutoTtl is not null)
            throw new ArgumentException("TTL ile otomatik TTL birlikte verilemez.");

        if (p.Fooling is not null)
        {
            if (p.Fooling.Length == 0)
                throw new ArgumentException("Fooling boş olamaz.");
            foreach (var f in p.Fooling.Split(','))
                if (!FoolingValues.Contains(f))
                    throw new ArgumentException($"Geçersiz fooling: {f}");
        }

        if (p.FakeTlsMod is not null)
        {
            if (p.FakeTlsMod.Length == 0)
                throw new ArgumentException("Sahte TLS değişikliği boş olamaz.");
            foreach (var m in p.FakeTlsMod.Split(','))
            {
                var ok = FakeTlsModValues.Contains(m)
                    || (m.StartsWith("sni=", StringComparison.Ordinal) && m.Length <= 4 + 253 && DomainRegex.IsMatch(m[4..]));
                if (!ok) throw new ArgumentException($"Geçersiz sahte TLS değişikliği: {m}");
            }
        }
    }
}
