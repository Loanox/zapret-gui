using ZapretGui.Core.SystemOps;

namespace ZapretGui.Core.Tests;

public class DesktopShortcutTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zgui-" + Guid.NewGuid().ToString("N"));

    public DesktopShortcutTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void Shortcut_is_named_after_the_app_on_the_desktop() =>
        Assert.Equal(Path.Combine(@"C:\Users\a\Desktop", "Zapret GUI.lnk"), DesktopShortcut.PathOn(@"C:\Users\a\Desktop"));

    [Fact]
    public void Create_writes_a_lnk_pointing_to_the_exe_and_overwrites_an_existing_one()
    {
        var lnk = DesktopShortcut.PathOn(_dir);
        var exe1 = Path.Combine(_dir, "a.exe");
        var exe2 = Path.Combine(_dir, "b.exe");
        DesktopShortcut.Create(lnk, exe1);
        Assert.Equal(exe1, DesktopShortcut.ReadTarget(lnk));
        DesktopShortcut.Create(lnk, exe2);
        Assert.Equal(exe2, DesktopShortcut.ReadTarget(lnk));
        Assert.Single(Directory.GetFiles(_dir, "*.lnk"));
    }
}
