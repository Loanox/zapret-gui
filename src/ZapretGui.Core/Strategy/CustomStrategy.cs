namespace ZapretGui.Core.Strategy;

public record CustomStrategy(string Method, string? SplitPos = null, int? SplitSeqOvl = null, int? Ttl = null, int? AutoTtl = null, string? Fooling = null, int? Repeats = null, string? FakeTlsMod = null);
