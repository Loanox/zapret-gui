using ZapretGui.Core.SystemOps;

namespace ZapretGui.Core.Tests.Fakes;

public sealed class FakeRegistryReader : IRegistryReader
{
    public Dictionary<(string Key, string Value), string?> Values { get; } = new();

    public string? GetString(string keyPath, string valueName)
        => Values.TryGetValue((keyPath, valueName), out var v) ? v : null;

    public Dictionary<(string Key, string Value), string[]?> Multi { get; } = new();

    public string[]? GetStrings(string keyPath, string valueName)
        => Multi.TryGetValue((keyPath, valueName), out var v) ? v : null;
}
