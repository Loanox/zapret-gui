using ZapretGui.Core.SystemOps;

namespace ZapretGui.Core.Tests.Fakes;

public sealed class FakeRegistryReader : IRegistryReader
{
    public Dictionary<(string Key, string Value), string?> Values { get; } = new();

    public string? GetString(string keyPath, string valueName)
        => Values.TryGetValue((keyPath, valueName), out var v) ? v : null;
}
