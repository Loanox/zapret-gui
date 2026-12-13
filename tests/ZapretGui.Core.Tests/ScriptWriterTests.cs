using ZapretGui.Core.Scripts;
using ZapretGui.Core.Settings;
using ZapretGui.Core.Strategy;

namespace ZapretGui.Core.Tests;

public class ScriptWriterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "zgui-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private static AppSettings Settings(bool autoStart = true) => new()
    {
        Groups = [SiteGroup.Discord],
        Quic = false,
        AutoStart = autoStart,
    };

    private static string[] Lines(string file) => File.ReadAllText(file).Split("\r\n");

    [Fact]
    public void Kur_bat_quotes_program_files_paths()
    {
        var paths = Paths.Default;
        var s = Settings();
        var args = ArgumentBuilder.Build(s, PresetCatalog.Get(s.PresetId), paths);

        var bin = ScriptWriter.BuildBinPath(paths, args);
        var excl = @"--hostlist-exclude=\""C:\Program Files\ZapretGUI\lists\haric.txt\""";
        var expectedInner = @"\""C:\Program Files\ZapretGUI\engine\winws.exe\"" --wf-tcp=80,443 --filter-tcp=80 " + excl +
            " --dpi-desync=fake,multisplit --dpi-desync-autottl=2 --dpi-desync-fooling=md5sig --new --filter-tcp=443 " + excl +
            " --dpi-desync=fake,multidisorder --dpi-desync-split-pos=1,midsld --dpi-desync-fooling=badseq";
        Assert.Equal(expectedInner, bin);

        var paths2 = new Paths(_root);
        ScriptWriter.WriteAll(s, PresetCatalog.Get(s.PresetId), paths2);
        // temp root has no spaces; line shape is still binPath= "<inner>"
        var line = Lines(Path.Combine(paths2.Scripts, "kur.bat")).Single(l => l.StartsWith("sc create"));
        Assert.StartsWith("sc create zapretgui binPath= \"", line);
        Assert.EndsWith("\" DisplayName= \"Zapret GUI\" start= auto", line);
    }

    [Fact]
    public void Kur_bat_line_is_exact_for_program_files()
    {
        var paths = Paths.Default;
        var s = Settings();
        var args = ArgumentBuilder.Build(s, PresetCatalog.Get(s.PresetId), paths);
        var line = ScriptWriter.BuildCreateLine(paths, args, autoStart: true);
        var excl = @"--hostlist-exclude=\""C:\Program Files\ZapretGUI\lists\haric.txt\""";
        Assert.Equal(
            @"sc create zapretgui binPath= ""\""C:\Program Files\ZapretGUI\engine\winws.exe\"" --wf-tcp=80,443 --filter-tcp=80 " + excl +
            " --dpi-desync=fake,multisplit --dpi-desync-autottl=2 --dpi-desync-fooling=md5sig --new --filter-tcp=443 " + excl +
            @" --dpi-desync=fake,multidisorder --dpi-desync-split-pos=1,midsld --dpi-desync-fooling=badseq"" DisplayName= ""Zapret GUI"" start= auto",
            line);
    }

    [Fact]
    public void BatQuoting_quotes_value_only_for_name_value_args()
    {
        Assert.Equal("--a=1", BatQuoting.Arg("--a=1"));
        Assert.Equal("--hostlist=\"C:\\P F\\x.txt\"", BatQuoting.Arg(@"--hostlist=C:\P F\x.txt"));
        Assert.Equal("\"a b\"", BatQuoting.Arg("a b"));
    }

    [Fact]
    public void AutoStart_false_uses_demand()
    {
        var s = Settings(autoStart: false);
        var paths = new Paths(_root);
        ScriptWriter.WriteAll(s, PresetCatalog.Get(s.PresetId), paths);
        var line = Lines(Path.Combine(paths.Scripts, "kur.bat")).Single(l => l.StartsWith("sc create"));
        Assert.EndsWith("start= demand", line);
    }

    [Fact]
    public void Scripts_start_with_utf8_codepage_and_crlf()
    {
        var s = Settings();
        var paths = new Paths(_root);
        ScriptWriter.WriteAll(s, PresetCatalog.Get(s.PresetId), paths);
        foreach (var name in new[] { "kur.bat", "baslat.bat", "durdur.bat", "dene.bat" })
        {
            var bytes = File.ReadAllBytes(Path.Combine(paths.Scripts, name));
            Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, name + " has BOM");
            var text = File.ReadAllText(Path.Combine(paths.Scripts, name));
            Assert.StartsWith("@echo off\r\nchcp 65001 >nul\r\n", text);
            Assert.DoesNotContain("\n", text.Replace("\r\n", ""));
        }
        Assert.Contains("sc start zapretgui", File.ReadAllText(Path.Combine(paths.Scripts, "baslat.bat")));
        Assert.Contains("sc stop zapretgui", File.ReadAllText(Path.Combine(paths.Scripts, "durdur.bat")));
        Assert.Contains("DPI aşma", File.ReadAllText(Path.Combine(paths.Scripts, "kur.bat")));
        var kur = Lines(Path.Combine(paths.Scripts, "kur.bat"));
        var createAt = Array.FindIndex(kur, l => l.StartsWith("sc create"));
        Assert.Equal("if errorlevel 1 exit /b 1", kur[createAt + 1]);
        var dene = Lines(Path.Combine(paths.Scripts, "dene.bat"));
        Assert.Contains(dene, l => l.StartsWith("\"" + paths.WinwsExe + "\" --wf-tcp=80,443"));
    }

    [Fact]
    public void Too_long_binpath_throws()
    {
        var paths = Paths.Default;
        var longArgs = new List<string> { new string('a', 8000) };
        Assert.Throws<InvalidOperationException>(() => ScriptWriter.BuildBinPath(paths, longArgs));

        // 400 user domains live in the list file, not in args: length stays constant
        var s = Settings();
        s.UserDomains = Enumerable.Range(0, 400).Select(i => $"site{i}.example.com").ToList();
        var args = ArgumentBuilder.Build(s, PresetCatalog.Get(s.PresetId), paths);
        Assert.True(ScriptWriter.BuildBinPath(paths, args).Length < 8000);
    }
}
