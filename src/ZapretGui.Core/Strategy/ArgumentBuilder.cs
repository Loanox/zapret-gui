using ZapretGui.Core.Settings;

namespace ZapretGui.Core.Strategy;

public static class ArgumentBuilder
{
    private const string VoicePorts = "19294-19344,50000-50100";

    public static IReadOnlyList<string> Build(AppSettings s, Preset p, Paths paths)
    {
        if (s.Custom is { } c)
            p = new Preset("custom", "Özel", "Elle girilen yöntem", c.Method, c.SplitPos, c.SplitSeqOvl, c.Ttl, c.AutoTtl, c.Fooling, c.Repeats, c.FakeTlsMod);
        ArgValidator.Validate(p);

        var voice = s.Groups.Contains(SiteGroup.DiscordVoice);
        var scope = s.Scope == Scope.AllSites
            ? $"--hostlist-exclude={Path.Combine(paths.Lists, "haric.txt")}"
            : $"--hostlist={Path.Combine(paths.Lists, "secili.txt")}";

        var args = new List<string> { "--wf-tcp=80,443" };
        var udp = new List<string>();
        if (s.Quic) udp.Add("443");
        if (voice) udp.Add(VoicePorts);
        if (udp.Count > 0) args.Add($"--wf-udp={string.Join(",", udp)}");

        args.AddRange(["--filter-tcp=80", scope, "--dpi-desync=fake,multisplit", "--dpi-desync-autottl=2", "--dpi-desync-fooling=md5sig", "--new"]);

        args.AddRange(["--filter-tcp=443", scope, $"--dpi-desync={p.Method}"]);
        if (p.SplitPos is not null) args.Add($"--dpi-desync-split-pos={p.SplitPos}");
        if (p.SplitSeqOvl is not null) args.Add($"--dpi-desync-split-seqovl={p.SplitSeqOvl}");
        if (p.Ttl is not null) args.Add($"--dpi-desync-ttl={p.Ttl}");
        if (p.AutoTtl is not null) args.Add($"--dpi-desync-autottl={p.AutoTtl}");
        if (p.Fooling is not null) args.Add($"--dpi-desync-fooling={p.Fooling}");
        if (p.FakeTlsMod is not null) args.Add($"--dpi-desync-fake-tls-mod={p.FakeTlsMod}");
        if (p.Repeats is not null) args.Add($"--dpi-desync-repeats={p.Repeats}");

        if (s.Quic)
        {
            args.Add("--new");
            args.AddRange(["--filter-udp=443", "--filter-l7=quic", scope, "--dpi-desync=fake", "--dpi-desync-repeats=6"]);
        }
        if (voice)
        {
            args.Add("--new");
            args.AddRange([$"--filter-udp={VoicePorts}", "--filter-l7=discord,stun", "--dpi-desync=fake", "--dpi-desync-repeats=6"]);
        }
        return args;
    }
}
