using ZapretGui.Core.Journal;

namespace ZapretGui.Core.SystemOps;

public interface ISystemOps
{
    void AddDefenderExclusion(string path);
    bool HasDefenderExclusion(string path);
    void RemoveDefenderExclusion(string path);
    CommandResult RunBat(string batPath);
    void DeleteService(string name);
    string? ServiceState(string name);
    IReadOnlyList<string> ConflictingWinDivertServices();
    IReadOnlyList<DnsChanged> CaptureDns();
    void SetDnsLocal(int ifIndex);
    void RestoreDns(DnsChanged d);
    void InstallDnsCrypt(string dnsDir);
    void UninstallDnsCrypt(string dnsDir);
    void DeleteFolderOrScheduleOnReboot(string path);
}
