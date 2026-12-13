using System.Text;
using ZapretGui.Core.Settings;
using ZapretGui.Core.Strategy;

namespace ZapretGui.Core.Scripts;

public static class ScriptWriter
{
    private const int MaxBinPathLength = 8000;
    private const string Header = "@echo off\r\nchcp 65001 >nul\r\n";

    public static string BuildBinPath(Paths p, IReadOnlyList<string> args)
    {
        var bin = BatQuoting.ForScBinPath(p.WinwsExe, args);
        if (bin.Length >= MaxBinPathLength)
            throw new InvalidOperationException($"sc binPath çok uzun ({bin.Length} karakter, sınır {MaxBinPathLength}).");
        return bin;
    }

    public static string BuildCreateLine(Paths p, IReadOnlyList<string> args, bool autoStart) =>
        $"sc create zapretgui binPath= \"{BuildBinPath(p, args)}\" DisplayName= \"Zapret GUI\" start= {(autoStart ? "auto" : "demand")}";

    public static void WriteAll(AppSettings s, Preset p, Paths paths)
    {
        var args = ArgumentBuilder.Build(s, p, paths);
        var create = BuildCreateLine(paths, args, s.AutoStart);

        Directory.CreateDirectory(paths.Scripts);
        Write(paths, "kur.bat",
            "sc stop zapretgui >nul 2>&1",
            "sc delete zapretgui >nul 2>&1",
            create,
            "if errorlevel 1 exit /b 1",
            "sc description zapretgui \"Zapret GUI - DPI aşma\"",
            "sc start zapretgui");
        Write(paths, "baslat.bat", "sc start zapretgui");
        Write(paths, "durdur.bat", "sc stop zapretgui");
        Write(paths, "dene.bat", string.Join(' ', args.Select(BatQuoting.Arg).Prepend("\"" + paths.WinwsExe + "\"")));
    }

    private static void Write(Paths paths, string name, params string[] lines) =>
        File.WriteAllText(Path.Combine(paths.Scripts, name),
            Header + string.Join("\r\n", lines) + "\r\n",
            new UTF8Encoding(false));
}
