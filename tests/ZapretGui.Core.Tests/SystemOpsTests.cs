using ZapretGui.Core.Journal;
using ZapretGui.Core.SystemOps;
using ZapretGui.Core.Tests.Fakes;

namespace ZapretGui.Core.Tests;

public class SystemOpsTests
{
    private const string IfaceKey = @"HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\";

    private static WindowsSystemOps Make(ICommandRunner r, IRegistryReader? reg = null)
        => new(r, reg ?? new FakeRegistryReader());

    [Fact]
    public void Defender_add_command_exact()
    {
        var dry = new DryRunRunner();
        var ops = Make(dry);
        ops.AddDefenderExclusion(@"C:\Program Files\ZapretGUI");
        ops.RemoveDefenderExclusion(@"C:\Program Files\ZapretGUI");
        Assert.Equal(new[]
        {
            "powershell.exe -NoProfile -NonInteractive -Command \"Add-MpPreference -ExclusionPath 'C:\\Program Files\\ZapretGUI'\"",
            "powershell.exe -NoProfile -NonInteractive -Command \"Remove-MpPreference -ExclusionPath 'C:\\Program Files\\ZapretGUI'\"",
        }, dry.Log);
    }

    [Fact]
    public void Defender_has_and_quote_escaping()
    {
        var r = new ScriptedRunner().When("powershell.exe", 0, "True\r\n");
        var ops = Make(r);
        Assert.True(ops.HasDefenderExclusion(@"C:\a'b"));
        Assert.Equal("powershell.exe -NoProfile -NonInteractive -Command \"(Get-MpPreference).ExclusionPath -contains 'C:\\a''b'\"", r.Calls[0]);
        var r2 = new ScriptedRunner().When("powershell.exe", 0, "False");
        Assert.False(Make(r2).HasDefenderExclusion("x"));
    }

    [Fact]
    public void Delete_service_treats_1060_as_success()
    {
        var r = new ScriptedRunner().When("sc stop", 1060).When("sc delete", 1060);
        Make(r).DeleteService("WinDivert");
        Assert.Equal(new[] { "sc stop WinDivert", "sc query WinDivert", "sc delete WinDivert" }, r.Calls);

        var bad = new ScriptedRunner().When("sc stop", 1062).When("sc delete", 5, "Erişim engellendi");
        var ex = Assert.Throws<InvalidOperationException>(() => Make(bad).DeleteService("x"));
        Assert.Contains("Erişim engellendi", ex.Message);
    }

    [Fact]
    public void Dns_revert_restores_dhcp_or_static()
    {
        var dry = new DryRunRunner();
        var ops = Make(dry);
        ops.RestoreDns(new DnsChanged("g1", 7, true, new[] { "1.1.1.1" }, Array.Empty<string>()));
        ops.RestoreDns(new DnsChanged("g2", 9, false, new[] { "8.8.8.8", "8.8.4.4" }, new[] { "2001:4860:4860::8888" }));
        ops.RestoreDns(new DnsChanged("g3", 3, false, Array.Empty<string>(), Array.Empty<string>()));
        ops.SetDnsLocal(7);
        const string p = "powershell.exe -NoProfile -NonInteractive -Command \"";
        string Find(string g) => $"$a = Get-NetAdapter -IncludeHidden | Where-Object {{ $_.InterfaceGuid -eq '{g}' }} | Select-Object -First 1; if (-not $a) {{ Write-Output 'ADAPTER_YOK'; exit 0 }}; $i = $a.ifIndex; ";
        Assert.Equal(new[]
        {
            p + Find("g1") + "Set-DnsClientServerAddress -InterfaceIndex $i -ResetServerAddresses\"",
            p + Find("g2") + "Set-DnsClientServerAddress -InterfaceIndex $i -ResetServerAddresses; Set-DnsClientServerAddress -InterfaceIndex $i -ServerAddresses ('8.8.8.8','8.8.4.4','2001:4860:4860::8888')\"",
            p + Find("g3") + "Set-DnsClientServerAddress -InterfaceIndex $i -ResetServerAddresses\"",
            p + "Set-DnsClientServerAddress -InterfaceIndex 7 -ServerAddresses ('127.0.0.1','::1')\"",
        }, dry.Log);
    }

    [Fact]
    public void DnsCrypt_toml_written_and_service_installed()
    {
        var dir = Path.Combine(Path.GetTempPath(), "zgui-dns-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var dry = new DryRunRunner();
            var ops = Make(dry);
            ops.InstallDnsCrypt(dir);
            var toml = File.ReadAllText(Path.Combine(dir, "dnscrypt-proxy.toml"));
            Assert.StartsWith("listen_addresses = ['127.0.0.1:53', '[::1]:53']", toml);
            Assert.Contains("server_names = ['cloudflare', 'cloudflare-ipv6', 'quad9-doh-ip4-port443-filter-pri']", toml);
            Assert.Contains("minisign_key = 'RWQf6LRCGA9i53mlYecO4IzT51TGPpvWucNSCh1CBM0QTaLn73Y7GFO3'", toml);
            Assert.Contains("[sources.public-resolvers]", toml);
            Assert.NotEqual(0xEF, File.ReadAllBytes(Path.Combine(dir, "dnscrypt-proxy.toml"))[0]);
            var exe = Path.Combine(dir, "dnscrypt-proxy.exe");
            Assert.Equal(new[]
            {
                exe + " -service install (dizin: " + dir + ")",
                exe + " -service start (dizin: " + dir + ")",
            }, dry.Log);

            dry.Log.Clear();
            ops.UninstallDnsCrypt(dir);
            Assert.Equal(new[]
            {
                exe + " -service stop (dizin: " + dir + ")",
                exe + " -service uninstall (dizin: " + dir + ")",
            }, dry.Log);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Conflicts_exclude_own_service()
    {
        var r = new ScriptedRunner()
            .When("sc query GoodbyeDPI", 0, "        STATE              : 4  RUNNING")
            .When("sc query zapretgui", 0, "        STATE              : 4  RUNNING")
            .When("sc query Monkey64", 0, "        STATE              : 1  STOPPED")
            .When("sc query", 1060);
        var found = Make(r).ConflictingWinDivertServices();
        Assert.Equal(new[] { "GoodbyeDPI", "Monkey64" }, found);
        Assert.DoesNotContain(r.Calls, c => c.Contains("zapretgui"));
    }

    [Fact]
    public void ServiceState_parses_running_and_missing()
    {
        var r = new ScriptedRunner()
            .When("sc query run", 0, "SERVICE_NAME: run\r\n        TYPE               : 10  WIN32_OWN_PROCESS\r\n        STATE              : 4  RUNNING\r\n                                (STOPPABLE)\r\n")
            .When("sc query stp", 0, "        STATE              : 1  STOPPED")
            .When("sc query weird", 0, "garbage")
            .When("sc query none", 1060, "[SC] OpenService FAILED 1060");
        var ops = Make(r);
        Assert.Equal("RUNNING", ops.ServiceState("run"));
        Assert.Equal("STOPPED", ops.ServiceState("stp"));
        Assert.Equal("UNKNOWN", ops.ServiceState("weird"));
        Assert.Null(ops.ServiceState("none"));
    }

    [Fact]
    public void CaptureDns_parses_single_object_and_array()
    {
        var reg = new FakeRegistryReader();
        reg.Values[(IfaceKey + "{G1}", "NameServer")] = "";
        reg.Values[(IfaceKey + "{G2}", "NameServer")] = "8.8.8.8,8.8.4.4";

        var single = new ScriptedRunner().When("powershell.exe", 0,
            "{\"IfIndex\":7,\"Guid\":\"{G1}\",\"V4\":[\"192.168.1.1\"],\"V6\":[]}");
        var one = Make(single, reg).CaptureDns();
        var d = Assert.Single(one);
        Assert.Equal(new DnsChanged("{G1}", 7, true, new[] { "192.168.1.1" }, Array.Empty<string>()).InterfaceGuid, d.InterfaceGuid);
        Assert.Equal(7, d.IfIndex);
        Assert.True(d.WasDhcp);
        Assert.Equal(new[] { "192.168.1.1" }, d.PreviousV4);
        Assert.Empty(d.PreviousV6);

        var arr = new ScriptedRunner().When("powershell.exe", 0,
            "[{\"IfIndex\":7,\"Guid\":\"{G1}\",\"V4\":\"192.168.1.1\",\"V6\":null},{\"IfIndex\":9,\"Guid\":\"{G2}\",\"V4\":[\"8.8.8.8\",\"8.8.4.4\"],\"V6\":[\"::1\"]}]");
        var two = Make(arr, reg).CaptureDns();
        Assert.Equal(2, two.Count);
        Assert.False(two[1].WasDhcp);
        Assert.Equal(new[] { "8.8.8.8", "8.8.4.4" }, two[1].PreviousV4);
        Assert.Equal(new[] { "::1" }, two[1].PreviousV6);
        Assert.Equal(new[] { "192.168.1.1" }, two[0].PreviousV4);
        Assert.Contains("Get-NetIPConfiguration", arr.Calls[0]);
    }

    [Fact]
    public void RunBat_runs_cmd_and_does_not_throw()
    {
        var r = new ScriptedRunner().When("cmd.exe", 3, "hata");
        var res = Make(r).RunBat(@"C:\a b\x.bat");
        Assert.Equal(3, res.ExitCode);
        Assert.Equal("cmd.exe /c \"C:\\a b\\x.bat\"", r.Calls[0]);
    }

    [Fact]
    public void Nonzero_exit_throws_with_output()
    {
        var r = new ScriptedRunner().When("powershell.exe", 1, "boom");
        var ex = Assert.Throws<InvalidOperationException>(() => Make(r).AddDefenderExclusion("x"));
        Assert.Contains("boom", ex.Message);
    }

    [Fact]
    public void DeleteFolder_missing_is_noop_and_existing_is_removed()
    {
        var ops = Make(new DryRunRunner());
        var dir = Path.Combine(Path.GetTempPath(), "zgui-del-" + Guid.NewGuid().ToString("N"));
        ops.DeleteFolderOrScheduleOnReboot(dir);
        Directory.CreateDirectory(Path.Combine(dir, "sub"));
        File.WriteAllText(Path.Combine(dir, "sub", "a.txt"), "x");
        ops.DeleteFolderOrScheduleOnReboot(dir);
        Assert.False(Directory.Exists(dir));
    }

    [Fact]
    public void Delete_service_treats_1072_marked_for_delete_as_success()
    {
        var r = new ScriptedRunner().When("sc stop", 1062).When("sc delete", 1072);
        Make(r).DeleteService("WinDivert");
        Assert.Equal(new[] { "sc stop WinDivert", "sc query WinDivert", "sc delete WinDivert" }, r.Calls);
    }

    [Fact]
    public void CaptureDns_skips_null_elements()
    {
        var r = new ScriptedRunner().When("powershell.exe", 0,
            "{\"IfIndex\":7,\"Guid\":\"{G1}\",\"V4\":[\"1.1.1.1\",null,\"\"],\"V6\":[null]}");
        var d = Assert.Single(Make(r).CaptureDns());
        Assert.Equal(new[] { "1.1.1.1" }, d.PreviousV4);
        Assert.Empty(d.PreviousV6);
    }

    [Fact]
    public void CaptureDns_throws_on_unexpected_json_shape()
    {
        var r = new ScriptedRunner().When("powershell.exe", 0,
            "{\"IfIndex\":7,\"Guid\":\"{G1}\",\"V4\":{\"value\":[\"8.8.8.8\"],\"Count\":1},\"V6\":[]}");
        var ex = Assert.Throws<InvalidOperationException>(() => Make(r).CaptureDns());
        Assert.Contains("V4", ex.Message);
    }

    private static WindowsSystemOps MakeFast(ICommandRunner r, List<TimeSpan>? sleeps = null, IRegistryReader? reg = null)
        => new(r, reg ?? new FakeRegistryReader(), d => sleeps?.Add(d));

    [Fact]
    public void Delete_service_waits_for_stopped_before_sc_delete()
    {
        var r = new ScriptedRunner()
            .When("sc stop", 0)
            .WhenSequence("sc query", (0, "STATE : 3  STOP_PENDING"), (0, "STATE : 3  STOP_PENDING"), (0, "        STATE              : 1  STOPPED"));
        var sleeps = new List<TimeSpan>();
        MakeFast(r, sleeps).DeleteService("zapretgui");
        Assert.Equal(new[] { "sc stop zapretgui", "sc query zapretgui", "sc query zapretgui", "sc query zapretgui", "sc delete zapretgui" }, r.Calls);
        Assert.Equal(2, sleeps.Count);
    }

    [Fact]
    public void Delete_service_that_never_stops_is_not_deleted_and_reports()
    {
        var r = new ScriptedRunner().When("sc stop", 0).When("sc query", 0, "        STATE              : 3  STOP_PENDING");
        var ex = Assert.Throws<InvalidOperationException>(() => MakeFast(r).DeleteService("zapretgui"));
        Assert.Contains("durmadı", ex.Message);
        Assert.DoesNotContain(r.Calls, c => c.StartsWith("sc delete"));
    }

    [Fact]
    public void Dns_revert_without_guid_falls_back_to_recorded_index_and_resets_before_static()
    {
        var dry = new DryRunRunner();
        var ops = Make(dry);
        ops.RestoreDns(new DnsChanged("", 5, false, new[] { "9.9.9.9" }, Array.Empty<string>()));
        Assert.Single(dry.Log);
        Assert.Contains("$i = 5; Set-DnsClientServerAddress -InterfaceIndex $i -ResetServerAddresses; Set-DnsClientServerAddress -InterfaceIndex $i -ServerAddresses ('9.9.9.9')", dry.Log[0]);
        Assert.DoesNotContain("Get-NetAdapter", dry.Log[0]);
    }

    [Fact]
    public void Dns_revert_resolves_current_index_from_recorded_guid()
    {
        var dry = new DryRunRunner();
        Make(dry).RestoreDns(new DnsChanged("{abc-1}", 14, true, Array.Empty<string>(), Array.Empty<string>()));
        Assert.Contains("InterfaceGuid -eq '{abc-1}'", dry.Log[0]);
        Assert.DoesNotContain("InterfaceIndex 14", dry.Log[0]);
    }

    [Fact]
    public void Local_dns_resolves_reflects_probe_output()
    {
        Assert.True(MakeFast(new ScriptedRunner().When("powershell.exe", 0, "OK\r\n")).LocalDnsResolves());
        Assert.False(MakeFast(new ScriptedRunner().When("powershell.exe", 0, "FAIL")).LocalDnsResolves());
        Assert.False(MakeFast(new ScriptedRunner().When("powershell.exe", 1, "OK")).LocalDnsResolves());
        var r = new ScriptedRunner().When("powershell.exe", 0, "OK");
        MakeFast(r).LocalDnsResolves();
        Assert.Contains("-Server 127.0.0.1", r.Calls[0]);
    }

    [Fact]
    public void Pending_delete_is_detected_from_registry()
    {
        const string key = @"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager";
        var reg = new FakeRegistryReader();
        var ops = MakeFast(new ScriptedRunner(), reg: reg);
        Assert.False(ops.HasPendingDeleteUnder(@"C:\Program Files\ZapretGUI"));
        reg.Multi[(key, "PendingFileRenameOperations")] = new[] { @"\??\C:\Windows\Temp\x", "", @"\??\C:\PROGRAM FILES\ZapretGUI\engine\winws.exe", "" };
        Assert.True(ops.HasPendingDeleteUnder(@"C:\Program Files\ZapretGUI"));
        Assert.False(ops.HasPendingDeleteUnder(@"C:\Other"));
    }

    [Fact]
    public void Capture_reads_adapter_name()
    {
        var json = "{\"IfIndex\":14,\"Name\":\"Wi-Fi\",\"Guid\":\"{g}\",\"V4\":[\"1.1.1.1\"],\"V6\":[]}";
        var r = new ScriptedRunner().When("powershell.exe", 0, json);
        var d = Assert.Single(MakeFast(r).CaptureDns());
        Assert.Equal("Wi-Fi", d.Name);
    }
}
