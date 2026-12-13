using System.Security.Principal;
using System.Windows;
using ZapretGui.App.Infrastructure;
using ZapretGui.App.ViewModels;

namespace ZapretGui.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var dryRun = e.Args.Any(a => string.Equals(a, "--dry-run", StringComparison.OrdinalIgnoreCase));
        var isAdmin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

        var log = new LogSink(Dispatcher);
        var services = dryRun ? AppServices.CreateDryRun(isAdmin, log) : AppServices.CreateReal(isAdmin);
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

        var vm = new MainViewModel(services, log);
        var window = new MainWindow(vm);
        MainWindow = window;
        window.Show();
    }
}
