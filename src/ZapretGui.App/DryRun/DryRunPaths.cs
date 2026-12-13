using System.IO;
using ZapretGui.Core;

namespace ZapretGui.App.DryRun;

public static class DryRunPaths
{
    public static string Root { get; } = Path.Combine(Path.GetTempPath(), "ZapretGUI-dryrun");

    public static Paths Create() => new(Root);

    public static bool IsUnderTemp(string path)
    {
        var temp = Path.GetFullPath(Path.GetTempPath());
        var full = Path.GetFullPath(path);
        return full.Length > temp.Length && full.StartsWith(temp, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Önceki deneme oturumundan kalan kayıt ve ayarları siler; sahte servis durumu bellekte olduğu için gerekir.</summary>
    public static void Reset()
    {
        if (IsUnderTemp(Root) && Directory.Exists(Root)) Directory.Delete(Root, recursive: true);
    }
}
