namespace ZapretGui.Core.SystemOps;

/// <summary>Masaüstüne "Zapret GUI.lnk" kısayolu (WScript.Shell COM; Windows'un kendi kısayol yazıcısı).</summary>
public static class DesktopShortcut
{
    public const string FileName = "Zapret GUI.lnk";

    public static string PathOn(string desktopDir) => Path.Combine(desktopDir, FileName);

    /// <summary>Kısayolu yazar; aynı yolda varsa üzerine yazar. Simge exe'nin kendi simgesidir.</summary>
    public static void Create(string lnkPath, string exePath)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("WScript.Shell bu bilgisayarda bulunamadı.");
        dynamic shell = Activator.CreateInstance(type)!;
        try
        {
            dynamic lnk = shell.CreateShortcut(lnkPath);
            try
            {
                lnk.TargetPath = exePath;
                lnk.WorkingDirectory = Path.GetDirectoryName(exePath) ?? "";
                lnk.IconLocation = exePath + ",0";
                lnk.Description = "Zapret GUI";
                lnk.Save();
            }
            finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(lnk); }
        }
        finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
    }

    /// <summary>Test için: kısayolun hedefini okur.</summary>
    public static string? ReadTarget(string lnkPath)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell");
        if (type is null) return null;
        dynamic shell = Activator.CreateInstance(type)!;
        try
        {
            dynamic lnk = shell.CreateShortcut(lnkPath);
            try { return (string)lnk.TargetPath; }
            finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(lnk); }
        }
        finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
    }
}
