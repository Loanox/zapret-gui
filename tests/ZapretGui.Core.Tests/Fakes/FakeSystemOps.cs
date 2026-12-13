using ZapretGui.Core.Journal;
using ZapretGui.Core.SystemOps;

namespace ZapretGui.Core.Tests.Fakes;

public sealed class FakeSystemOps : ISystemOps
{
    public List<string> Calls { get; } = new();
    public HashSet<string> ThrowOn { get; } = new();
    public Dictionary<string, string?> ServiceStates { get; } = new();
    public List<DnsChanged> DnsSnapshot { get; } = new();
    public List<string> ConflictingServices { get; } = new();
    public Action<string>? OnDeleteFolder { get; set; }
    public bool DefenderVerified { get; set; } = true;
    public CommandResult BatResult { get; set; } = new(0, "");

    private void Rec(string call)
    {
        Calls.Add(call);
        if (ThrowOn.Contains(call)) throw new InvalidOperationException("fake hata: " + call);
    }

    public void AddDefenderExclusion(string path) => Rec("AddDefenderExclusion:" + path);
    public bool HasDefenderExclusion(string path) { Rec("HasDefenderExclusion:" + path); return DefenderVerified; }
    public void RemoveDefenderExclusion(string path) => Rec("RemoveDefenderExclusion:" + path);
    public CommandResult RunBat(string batPath) { Rec("RunBat:" + batPath); return BatResult; }
    public void DeleteService(string name) => Rec("DeleteService:" + name);
    public string? ServiceState(string name)
    {
        Rec("ServiceState:" + name);
        return ServiceStates.TryGetValue(name, out var s) ? s : null;
    }
    public IReadOnlyList<string> ConflictingWinDivertServices() { Rec("ConflictingWinDivertServices"); return ConflictingServices; }
    public IReadOnlyList<DnsChanged> CaptureDns() { Rec("CaptureDns"); return DnsSnapshot; }
    public void SetDnsLocal(int ifIndex) => Rec("SetDnsLocal:" + ifIndex);
    public void RestoreDns(DnsChanged d) => Rec("RestoreDns:" + d.IfIndex);
    public void InstallDnsCrypt(string dnsDir) => Rec("InstallDnsCrypt:" + dnsDir);
    public void UninstallDnsCrypt(string dnsDir) => Rec("UninstallDnsCrypt:" + dnsDir);
    public void DeleteFolderOrScheduleOnReboot(string path) { Rec("DeleteFolderOrScheduleOnReboot:" + path); OnDeleteFolder?.Invoke(path); }
}
