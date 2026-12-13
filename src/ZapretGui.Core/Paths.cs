namespace ZapretGui.Core;

public record Paths(string Root)
{
    public static Paths Default { get; } = new(@"C:\Program Files\ZapretGUI");

    public string Engine => Path.Combine(Root, "engine");
    public string Dns => Path.Combine(Root, "dns");
    public string Lists => Path.Combine(Root, "lists");
    public string Scripts => Path.Combine(Root, "scripts");
    public string Downloads => Path.Combine(Root, "indirilen");
    public string SettingsFile => Path.Combine(Root, "ayarlar.json");
    public string JournalFile => Path.Combine(Root, "degisiklikler.json");
    public string WinwsExe => Path.Combine(Engine, "winws.exe");
}
