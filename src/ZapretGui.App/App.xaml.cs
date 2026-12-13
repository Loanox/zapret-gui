using ThemeChoice = ZapretGui.Core.Settings.ThemeMode; // Application.ThemeMode ile çakışmasın
using System.IO;
using System.Security.Principal;
using System.Windows;
using ZapretGui.App.Infrastructure;
using ZapretGui.App.ViewModels;
using ZapretGui.Core.Settings;
using ZapretGui.Core.Theming;

namespace ZapretGui.App;

public partial class App : Application
{
    public ThemeManager Theme { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var dryRun = e.Args.Any(a => string.Equals(a, "--dry-run", StringComparison.OrdinalIgnoreCase));
        var isAdmin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

        var log = new LogSink(Dispatcher);
        var services = dryRun ? AppServices.CreateDryRun(isAdmin, log) : AppServices.CreateReal(isAdmin);
        // Tema pencere açılmadan uygulanır (titreme olmasın). --palette= / --theme= yalnız bu oturum içindir, dosyaya yazılmaz.
        var persisted = ReadAppearance(services.Paths.SettingsFile);
        Theme = new ThemeManager(this);
        Theme.Apply(ArgMode(e.Args) ?? persisted.Theme, ArgValue(e.Args, "--palette") ?? persisted.PaletteId);

        if (services.JournalError is { } path)
        {
            var answer = MessageBox.Show(
                $"Değişiklik kaydı okunamadı, dosya bozuk:\n{path}\n\n" +
                "Tamamen kaldır bu kayda dayandığı için Kur, Uygula, Durdur/Başlat, Otomatik bul ve Tamamen kaldır kapatıldı. " +
                "Dosya silinmedi ve üzerine yazılmadı; yedeğini alıp inceleyebilirsiniz.\n\n" +
                "Yalnız görüntüleme modunda devam edilsin mi? (Hayır programı kapatır.)",
                "Zapret GUI · Değişiklik kaydı bozuk", MessageBoxButton.YesNo, MessageBoxImage.Error, MessageBoxResult.Yes);
            if (answer != MessageBoxResult.Yes)
            {
                Shutdown();
                return;
            }
        }

        var vm = new MainViewModel(services, log, Theme, persisted.Theme, Palettes.Get(persisted.PaletteId).Id);
        var window = new MainWindow(vm, Theme);
        MainWindow = window;
        window.Show();
    }

    private static AppSettings ReadAppearance(string file)
    {
        try { return File.Exists(file) ? SettingsStore.Load(file) : new AppSettings(); }
        catch { return new AppSettings(); }
    }

    private static string? ArgValue(string[] args, string name) =>
        args.Select(a => a.Split('=', 2)).Where(p => p.Length == 2 && string.Equals(p[0], name, StringComparison.OrdinalIgnoreCase))
            .Select(p => p[1]).FirstOrDefault();

    private static ThemeChoice? ArgMode(string[] args) => ArgValue(args, "--theme")?.ToLowerInvariant() switch
    {
        "light" => ThemeChoice.Light,
        "dark" => ThemeChoice.Dark,
        "system" => ThemeChoice.System,
        _ => null,
    };
}
