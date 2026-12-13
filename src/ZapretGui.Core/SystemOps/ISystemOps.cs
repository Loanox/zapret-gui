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
    /// <summary>true: klasör şimdi silindi (ya da yoktu). false: kilitli dosyalar yeniden başlatmada silinecek.</summary>
    bool DeleteFolderOrScheduleOnReboot(string path);

    /// <summary>Bu klasör için yeniden başlatmada silinmeyi bekleyen kayıt var mı?</summary>
    bool HasPendingDeleteUnder(string root);

    /// <summary>dnscrypt-proxy (127.0.0.1:53) gerçekten bir adı çözüyor mu?</summary>
    bool LocalDnsResolves();
}
