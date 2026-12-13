using Microsoft.Win32;

namespace ZapretGui.Core.SystemOps;

public interface IRegistryReader
{
    /// <summary>keyPath "HKLM\..." biçimindedir; değer yoksa null döner.</summary>
    string? GetString(string keyPath, string valueName);

    /// <summary>REG_MULTI_SZ değerini okur; değer yoksa null döner.</summary>
    string[]? GetStrings(string keyPath, string valueName);
}

public sealed class RegistryReader : IRegistryReader
{
    public string? GetString(string keyPath, string valueName)
    {
        const string hklm = @"HKLM\";
        if (!keyPath.StartsWith(hklm, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Yalnız HKLM desteklenir: " + keyPath, nameof(keyPath));
        using var key = Registry.LocalMachine.OpenSubKey(keyPath[hklm.Length..]);
        return key?.GetValue(valueName) as string;
    }

    public string[]? GetStrings(string keyPath, string valueName)
    {
        const string hklm = @"HKLM\";
        if (!keyPath.StartsWith(hklm, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Yalnız HKLM desteklenir: " + keyPath, nameof(keyPath));
        using var key = Registry.LocalMachine.OpenSubKey(keyPath[hklm.Length..]);
        return key?.GetValue(valueName) as string[];
    }
}
