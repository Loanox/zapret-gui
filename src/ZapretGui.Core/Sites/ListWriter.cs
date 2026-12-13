using System.Text;
using System.Text.RegularExpressions;
using ZapretGui.Core.Settings;

namespace ZapretGui.Core.Sites;

public static partial class ListWriter
{
    private static readonly string[] Excluded =
    [
        "turkiye.gov.tr", "gib.gov.tr", "sgk.gov.tr",
        "ziraatbank.com.tr", "isbank.com.tr", "garantibbva.com.tr", "akbank.com",
        "yapikredi.com.tr", "vakifbank.com.tr", "halkbank.com.tr", "qnb.com.tr"
    ];

    [GeneratedRegex(@"\A[a-z0-9-]+(\.[a-z0-9-]+)+\z")]
    private static partial Regex DomainRegex();

    [GeneratedRegex(@"\A[a-z][a-z0-9+.-]*://")]
    private static partial Regex SchemeRegex();

    public static string? NormalizeDomain(string raw)
    {
        if (raw is null) return null;
        var s = raw.Trim().ToLowerInvariant();
        s = SchemeRegex().Replace(s, "");
        var end = s.IndexOfAny(['/', '?', '#']);
        if (end >= 0) s = s[..end];
        var colon = s.IndexOf(':');
        if (colon >= 0) s = s[..colon];
        return DomainRegex().IsMatch(s) ? s : null;
    }

    public static void Write(AppSettings s, Paths p)
    {
        var domains = s.Groups.SelectMany(SiteGroups.Domains)
            .Concat(s.UserDomains.Select(NormalizeDomain).Where(d => d is not null).Select(d => d!))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(d => d, StringComparer.Ordinal);

        Directory.CreateDirectory(p.Lists);
        WriteLines(Path.Combine(p.Lists, "secili.txt"), domains);
        WriteLines(Path.Combine(p.Lists, "haric.txt"), Excluded);
    }

    private static void WriteLines(string path, IEnumerable<string> lines)
    {
        var sb = new StringBuilder();
        foreach (var l in lines) sb.Append(l).Append("\r\n");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
    }
}
