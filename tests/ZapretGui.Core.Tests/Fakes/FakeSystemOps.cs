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
    public int ResolveFailures { get; set; }
    public bool DeleteScheduledOnly { get; set; }
    public bool PendingDelete { get; set; }
    /// <summary>true: DeleteService servisi gerçekten kaldırır, kur.bat da yeniden RUNNING yapar.</summary>
    public bool RealisticServices { get; set; } = true;
    /// <summary>DeleteService'ten sonra servis bu kadar ServiceState sorgusu boyunca görünmeye devam eder.</summary>
    public int LingerPolls { get; set; }
    public Dictionary<string, Queue<string?>> StateSequences { get; } = new();
    private readonly Dictionary<string, int> _lingering = new();

    private void Rec(string call)
    {
        Calls.Add(call);
        if (ThrowOn.Contains(call)) throw new InvalidOperationException("fake hata: " + call);
    }

    public void AddDefenderExclusion(string path) => Rec("AddDefenderExclusion:" + path);
    public bool HasDefenderExclusion(string path) { Rec("HasDefenderExclusion:" + path); return DefenderVerified; }
    public void RemoveDefenderExclusion(string path) => Rec("RemoveDefenderExclusion:" + path);
    public CommandResult RunBat(string batPath)
    {
        Rec("RunBat:" + batPath);
        if (RealisticServices && BatResult.ExitCode == 0 && Path.GetFileName(batPath) is "kur.bat" or "baslat.bat") ServiceStates["zapretgui"] = "RUNNING";
        return BatResult;
    }
    public void DeleteService(string name)
    {
        Rec("DeleteService:" + name);
        if (!RealisticServices) return;
        if (LingerPolls > 0 && ServiceStates.ContainsKey(name)) _lingering[name] = LingerPolls;
        else ServiceStates.Remove(name);
    }
    public string? ServiceState(string name)
    {
        Rec("ServiceState:" + name);
        if (StateSequences.TryGetValue(name, out var seq) && seq.Count > 0) ServiceStates[name] = seq.Dequeue();
        if (_lingering.TryGetValue(name, out var left))
        {
            if (left > 0) { _lingering[name] = left - 1; return ServiceStates.GetValueOrDefault(name); }
            _lingering.Remove(name);
            ServiceStates.Remove(name);
        }
        return ServiceStates.TryGetValue(name, out var s) ? s : null;
    }
    public IReadOnlyList<string> ConflictingWinDivertServices() { Rec("ConflictingWinDivertServices"); return ConflictingServices; }
    public IReadOnlyList<DnsChanged> CaptureDns() { Rec("CaptureDns"); return DnsSnapshot; }
    public void SetDnsLocal(int ifIndex) => Rec("SetDnsLocal:" + ifIndex);
    public void RestoreDns(DnsChanged d) => Rec("RestoreDns:" + d.IfIndex);
    public void InstallDnsCrypt(string dnsDir) => Rec("InstallDnsCrypt:" + dnsDir);
    public void UninstallDnsCrypt(string dnsDir) => Rec("UninstallDnsCrypt:" + dnsDir);
    public bool DeleteFolderOrScheduleOnReboot(string path)
    {
        Rec("DeleteFolderOrScheduleOnReboot:" + path);
        OnDeleteFolder?.Invoke(path);
        return !DeleteScheduledOnly;
    }
    public bool HasPendingDeleteUnder(string root) { Rec("HasPendingDeleteUnder:" + root); return PendingDelete; }
    public bool LocalDnsResolves()
    {
        Rec("LocalDnsResolves");
        if (ResolveFailures > 0) { ResolveFailures--; return false; }
        return true;
    }
}
