using System.IO;
using System.Net.Http;
using ZapretGui.App.DryRun;
using ZapretGui.App.Infrastructure;
using ZapretGui.Core;
using ZapretGui.Core.Download;
using ZapretGui.Core.Install;
using ZapretGui.Core.Journal;
using ZapretGui.Core.Logging;
using ZapretGui.Core.Probe;
using ZapretGui.Core.SystemOps;

namespace ZapretGui.App;

/// <summary>
/// Gerçek ya da deneme modundaki Core nesneleri. <see cref="JournalError"/> doluysa değişiklik kaydı okunamamıştır:
/// uygulama güvenli modda açılır, sistem düğmeleri pasif olur ve bozuk dosyaya dokunulmaz.
/// </summary>
public sealed record AppServices(bool DryRun, bool IsAdmin, Paths Paths, ISystemOps Ops, ChangeJournal Journal, Installer Installer,
    AutoFinder Finder, AutoSetup Setup, TemporaryRun Temp, string? JournalError)
{
    /// <summary>Görünüm dosyası: gerçek modda %APPDATA%\ZapretGUI\gorunum.json (yönetici gerekmez), deneme modunda geçici klasör.</summary>
    public string AppearanceFile => DryRun
        ? Path.Combine(Paths.Root, "gorunum.json")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZapretGUI", "gorunum.json");

    public static AppServices CreateReal(bool isAdmin, ILog log)
    {
        var paths = Paths.Default;
        var ops = new WindowsSystemOps(new LoggingCommandRunner(new ProcessRunner(), log), new RegistryReader());
        var (journal, error) = OpenJournal(paths);
        var installer = new Installer(paths, ops, new ArtifactFetcher(new HttpClientHandler()), journal);
        var finder = new AutoFinder(new WinwsRunner(paths, log), new HttpsProbe(), TimeSpan.FromMilliseconds(500), log);
        return new AppServices(false, isAdmin, paths, ops, journal, installer, finder, new AutoSetup(finder, installer, paths),
            new TemporaryRun(new WinwsRunner(paths, log), paths), error);
    }

    public static AppServices CreateDryRun(bool isAdmin, ILog log)
    {
        DryRunPaths.Reset();
        var paths = DryRunPaths.Create();
        Action<string> write = m => log.Command(m);
        var ops = new DryRunSystemOps(log);
        var (journal, error) = OpenJournal(paths);
        var installer = new Installer(paths, ops, new DryRunFetcher(m => log.Info(m)), journal);
        var network = new DryRunNetwork();
        var finder = new AutoFinder(new DryRunStrategyRunner(network, write), new DryRunProbe(network), default, log);
        return new AppServices(true, isAdmin, paths, ops, journal, installer, finder, new AutoSetup(finder, installer, paths),
            new TemporaryRun(new DryRunStrategyRunner(new DryRunNetwork(), write), paths), error);
    }

    private static (ChangeJournal Journal, string? Error) OpenJournal(Paths paths)
    {
        try { return (new ChangeJournal(paths.JournalFile), null); }
        catch (Exception e) when (e is JournalCorruptException or IOException or UnauthorizedAccessException)
        {
            // Güvenli modda hiçbir işlem çalışmadığı için bu boş kayıt hiç yazılmaz; asıl dosya korunur.
            var unused = Path.Combine(Path.GetTempPath(), "ZapretGUI-guvenli-mod-" + Guid.NewGuid().ToString("N"), "kullanilmaz.json");
            return (new ChangeJournal(unused), e is JournalCorruptException c ? c.Path : paths.JournalFile);
        }
    }
}
