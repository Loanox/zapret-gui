using System.IO;
using ZapretGui.Core.Journal;
using ZapretGui.Core.Logging;
using ZapretGui.Core.SystemOps;

namespace ZapretGui.App.DryRun;

/// <summary>Sisteme dokunmadan her çağrıyı Kayıt paneline yazar ve başarı taklidi yapar.</summary>
public sealed class DryRunSystemOps(ILog log) : ISystemOps
{
    private readonly object _gate = new();
    private readonly HashSet<string> _exclusions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _services = new(StringComparer.OrdinalIgnoreCase);

    private void Log(string text) => log.Command("[deneme] " + text);

    public void AddDefenderExclusion(string path)
    {
        Log($"AddDefenderExclusion {path}");
        lock (_gate) _exclusions.Add(path);
    }

    public bool HasDefenderExclusion(string path)
    {
        lock (_gate) return _exclusions.Contains(path);
    }

    public void RemoveDefenderExclusion(string path)
    {
        Log($"RemoveDefenderExclusion {path}");
        lock (_gate) _exclusions.Remove(path);
    }

    public CommandResult RunBat(string batPath)
    {
        Log($"RunBat {batPath}");
        var name = Path.GetFileName(batPath).ToLowerInvariant();
        lock (_gate)
        {
            switch (name)
            {
                case "kur.bat":
                case "baslat.bat":
                    _services["zapretgui"] = "RUNNING";
                    break;
                case "durdur.bat":
                    if (_services.ContainsKey("zapretgui")) _services["zapretgui"] = "STOPPED";
                    break;
            }
        }
        var head = File.Exists(batPath) ? string.Join(Environment.NewLine, File.ReadLines(batPath).Take(3)) : "(bat bulunamadı)";
        log.Output(head);
        log.Output("çıkış kodu 0 (sahte)");
        return new CommandResult(0, head);
    }

    public void DeleteService(string name)
    {
        Log($"DeleteService {name}");
        lock (_gate) _services.Remove(name);
    }

    public string? ServiceState(string name)
    {
        lock (_gate) return _services.GetValueOrDefault(name);
    }

    public IReadOnlyList<string> ConflictingWinDivertServices()
    {
        Log("ConflictingWinDivertServices → yok");
        return [];
    }

    public IReadOnlyList<DnsChanged> CaptureDns()
    {
        Log("CaptureDns → arayüz 12 (statik 8.8.8.8, 1.1.1.1)");
        return [new DnsChanged("{00000000-0000-0000-0000-000000000012}", 12, false, ["8.8.8.8", "1.1.1.1"], [])];
    }

    public void SetDnsLocal(int ifIndex) => Log($"SetDnsLocal arayüz {ifIndex} → 127.0.0.1, ::1");

    public void RestoreDns(DnsChanged d) =>
        Log($"RestoreDns arayüz {d.IfIndex} → " + (d.WasDhcp ? "DHCP" : string.Join(", ", d.PreviousV4.Concat(d.PreviousV6))));

    public void InstallDnsCrypt(string dnsDir)
    {
        Log($"InstallDnsCrypt {dnsDir}");
        lock (_gate) _services["dnscrypt-proxy"] = "RUNNING";
    }

    public void UninstallDnsCrypt(string dnsDir)
    {
        Log($"UninstallDnsCrypt {dnsDir}");
        lock (_gate) _services.Remove("dnscrypt-proxy");
    }

    public bool DeleteFolderOrScheduleOnReboot(string path)
    {
        if (!DryRunPaths.IsUnderTemp(path))
        {
            Log($"DeleteFolderOrScheduleOnReboot {path} → TEMP dışında, silinmedi");
            return true;
        }
        Log($"DeleteFolderOrScheduleOnReboot {path}");
        if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        return true;
    }

    public bool HasPendingDeleteUnder(string root) => false;

    public bool LocalDnsResolves()
    {
        Log("LocalDnsResolves → evet");
        return true;
    }
}
