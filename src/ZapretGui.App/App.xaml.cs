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
        var vm = new MainViewModel(services, log);

        var window = new MainWindow(vm);
        MainWindow = window;
        window.Show();
    }
}
