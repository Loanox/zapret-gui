using System.Net.Http;
using ZapretGui.App.DryRun;
using ZapretGui.App.Infrastructure;
using ZapretGui.Core;
using ZapretGui.Core.Download;
using ZapretGui.Core.Install;
using ZapretGui.Core.Journal;
using ZapretGui.Core.Probe;
using ZapretGui.Core.SystemOps;

namespace ZapretGui.App;

/// <summary>Gerçek ya da deneme modundaki Core nesneleri.</summary>
public sealed record AppServices(bool DryRun, bool IsAdmin, Paths Paths, ChangeJournal Journal, Installer Installer, AutoFinder Finder)
{
    public static AppServices CreateReal(bool isAdmin)
    {
        var paths = Paths.Default;
        var journal = new ChangeJournal(paths.JournalFile);
        var ops = new WindowsSystemOps(new ProcessRunner(), new RegistryReader());
        var installer = new Installer(paths, ops, new ArtifactFetcher(new HttpClientHandler()), journal);
        return new AppServices(false, isAdmin, paths, journal, installer, new AutoFinder(new WinwsRunner(paths), new HttpsProbe()));
    }

    public static AppServices CreateDryRun(bool isAdmin, LogSink log)
    {
        DryRunPaths.Reset();
        var paths = DryRunPaths.Create();
        Action<string> write = m => log.Write(m, LogKind.DryRun);
        var journal = new ChangeJournal(paths.JournalFile);
        var installer = new Installer(paths, new DryRunSystemOps(write), new DryRunFetcher(write), journal);
        var network = new DryRunNetwork();
        var finder = new AutoFinder(new DryRunStrategyRunner(network, write), new DryRunProbe(network));
        return new AppServices(true, isAdmin, paths, journal, installer, finder);
    }
}
