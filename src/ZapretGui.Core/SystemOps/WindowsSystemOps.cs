using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using ZapretGui.Core.Journal;

namespace ZapretGui.Core.SystemOps;

public sealed class WindowsSystemOps : ISystemOps
{
    private const string InterfacesKey = @"HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\";
    private const int ServiceDoesNotExist = 1060;
    private const int ServiceMarkedForDelete = 1072;

    private static readonly string[] KnownConflicts =
        { "GoodbyeDPI", "zapret", "winws1", "winws2", "Monkey", "Monkey64", "dnsredir" };

    private const string CaptureScript =
        "Get-NetIPConfiguration | Where-Object { $_.IPv4DefaultGateway } | ForEach-Object { [pscustomobject]@{ IfIndex = $_.InterfaceIndex; Guid = $_.NetAdapter.InterfaceGuid; V4 = @((Get-DnsClientServerAddress -InterfaceIndex $_.InterfaceIndex -AddressFamily IPv4).ServerAddresses | Where-Object { $_ }); V6 = @((Get-DnsClientServerAddress -InterfaceIndex $_.InterfaceIndex -AddressFamily IPv6).ServerAddresses | Where-Object { $_ }) } } | ConvertTo-Json -Depth 3 -Compress";

    private const string DnsCryptToml =
        "listen_addresses = ['127.0.0.1:53', '[::1]:53']\n" +
        "server_names = ['cloudflare', 'cloudflare-ipv6', 'quad9-doh-ip4-port443-filter-pri']\n" +
        "ipv6_servers = true\n" +
        "doh_servers = true\n" +
        "require_dnssec = false\n" +
        "bootstrap_resolvers = ['9.9.9.11:53', '1.1.1.1:53']\n" +
        "[sources.public-resolvers]\n" +
        "urls = ['https://raw.githubusercontent.com/DNSCrypt/dnscrypt-resolvers/master/v3/public-resolvers.md', 'https://download.dnscrypt.info/resolvers-list/v3/public-resolvers.md']\n" +
        "cache_file = 'public-resolvers.md'\n" +
        "minisign_key = 'RWQf6LRCGA9i53mlYecO4IzT51TGPpvWucNSCh1CBM0QTaLn73Y7GFO3'\n";

    private readonly ICommandRunner _runner;
    private readonly IRegistryReader _registry;

    public WindowsSystemOps(ICommandRunner runner, IRegistryReader registry)
    {
        _runner = runner;
        _registry = registry;
    }

    // ---- Defender ----
    public void AddDefenderExclusion(string path) => Ps($"Add-MpPreference -ExclusionPath '{Q(path)}'");

    public bool HasDefenderExclusion(string path)
        => Ps($"(Get-MpPreference).ExclusionPath -contains '{Q(path)}'").Output.Trim() == "True";

    public void RemoveDefenderExclusion(string path) => Ps($"Remove-MpPreference -ExclusionPath '{Q(path)}'");

    // ---- Bat / servis ----
    public CommandResult RunBat(string batPath) => _runner.Run("cmd.exe", $"/c \"{batPath}\"");

    public void DeleteService(string name)
    {
        _runner.Run("sc", $"stop {name}"); // 1060 yok, 1062 çalışmıyor: ikisi de sorun değil
        var r = _runner.Run("sc", $"delete {name}");
        if (r.ExitCode != 0 && r.ExitCode != ServiceDoesNotExist && r.ExitCode != ServiceMarkedForDelete)
            throw Fail($"'{name}' servisi silinemedi", r);
    }

    public string? ServiceState(string name)
    {
        var r = _runner.Run("sc", $"query {name}");
        if (r.ExitCode == ServiceDoesNotExist) return null;
        foreach (var raw in r.Output.Split('\n'))
        {
            var line = raw.Trim();
            if (!line.StartsWith("STATE", StringComparison.Ordinal)) continue;
            var parts = line[(line.IndexOf(':') + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (line.Contains(':') && parts.Length >= 2) return parts[1];
        }
        return "UNKNOWN";
    }

    public IReadOnlyList<string> ConflictingWinDivertServices()
        => KnownConflicts.Where(n => ServiceState(n) != null).ToList();

    // ---- DNS ----
    public IReadOnlyList<DnsChanged> CaptureDns()
    {
        var json = Ps(CaptureScript).Output.Trim();
        if (json.Length == 0) return Array.Empty<DnsChanged>();
        using var doc = JsonDocument.Parse(json);
        var items = doc.RootElement.ValueKind == JsonValueKind.Array
            ? doc.RootElement.EnumerateArray().ToList()
            : new List<JsonElement> { doc.RootElement };
        var result = new List<DnsChanged>();
        foreach (var e in items)
        {
            var guid = e.GetProperty("Guid").GetString() ?? "";
            var nameServer = _registry.GetString(InterfacesKey + guid, "NameServer");
            result.Add(new DnsChanged(guid, e.GetProperty("IfIndex").GetInt32(),
                string.IsNullOrEmpty(nameServer), Strings(e, "V4"), Strings(e, "V6")));
        }
        return result;
    }

    public void SetDnsLocal(int ifIndex)
        => Ps($"Set-DnsClientServerAddress -InterfaceIndex {ifIndex} -ServerAddresses ('127.0.0.1','::1')");

    public void RestoreDns(DnsChanged d)
    {
        var all = d.PreviousV4.Concat(d.PreviousV6).ToList();
        if (d.WasDhcp || all.Count == 0)
            Ps($"Set-DnsClientServerAddress -InterfaceIndex {d.IfIndex} -ResetServerAddresses");
        else
            Ps($"Set-DnsClientServerAddress -InterfaceIndex {d.IfIndex} -ServerAddresses ({string.Join(",", all.Select(a => $"'{Q(a)}'"))})");
    }

    // ---- dnscrypt-proxy ----
    public void InstallDnsCrypt(string dnsDir)
    {
        File.WriteAllText(Path.Combine(dnsDir, "dnscrypt-proxy.toml"), DnsCryptToml, new UTF8Encoding(false));
        var exe = Path.Combine(dnsDir, "dnscrypt-proxy.exe");
        Check(_runner.Run(exe, "-service install", dnsDir), "dnscrypt-proxy servisi kurulamadı");
        Check(_runner.Run(exe, "-service start", dnsDir), "dnscrypt-proxy servisi başlatılamadı");
    }

    public void UninstallDnsCrypt(string dnsDir)
    {
        var exe = Path.Combine(dnsDir, "dnscrypt-proxy.exe");
        _runner.Run(exe, "-service stop", dnsDir); // zaten durmuş olabilir
        Check(_runner.Run(exe, "-service uninstall", dnsDir), "dnscrypt-proxy servisi kaldırılamadı");
    }

    // ---- Klasör silme ----
    public void DeleteFolderOrScheduleOnReboot(string path)
    {
        if (!Directory.Exists(path)) return;
        try
        {
            Directory.Delete(path, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Kalanları (en derinden başlayarak) yeniden başlatmada silinmek üzere kaydet.
            var files = Directory.Exists(path)
                ? Directory.EnumerateFileSystemEntries(path, "*", SearchOption.AllDirectories)
                    .OrderByDescending(p => p.Length).ToList()
                : new List<string>();
            files.Add(path);
            foreach (var f in files)
                if (!MoveFileEx(f, null, MoveFileDelayUntilReboot))
                    throw new InvalidOperationException(
                        $"'{f}' yeniden başlatmada silinmek üzere kaydedilemedi (Win32 hata {Marshal.GetLastWin32Error()}).");
        }
    }

    private const int MoveFileDelayUntilReboot = 0x4;

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool MoveFileEx(string existing, string? newName, int flags);

    // ---- yardımcılar ----
    private static string Q(string s) => s.Replace("'", "''");

    private CommandResult Ps(string script)
    {
        var r = _runner.Run("powershell.exe", $"-NoProfile -NonInteractive -Command \"{script}\"");
        return Check(r, "PowerShell komutu başarısız oldu");
    }

    private static CommandResult Check(CommandResult r, string message)
        => r.ExitCode == 0 ? r : throw Fail(message, r);

    private static InvalidOperationException Fail(string message, CommandResult r)
        => new($"{message} (çıkış kodu {r.ExitCode}): {r.Output}");

    private static string[] Strings(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var p)) return Array.Empty<string>();
        return p.ValueKind switch
        {
            JsonValueKind.String => NonEmpty(new[] { p.GetString() }),
            JsonValueKind.Array => NonEmpty(p.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() : null)),
            JsonValueKind.Null or JsonValueKind.Undefined => Array.Empty<string>(),
            _ => throw new InvalidOperationException(
                $"DNS bilgisi ({name}) beklenmeyen biçimde geldi, DNS'e dokunulmadı: {p.GetRawText()}"),
        };
    }

    private static string[] NonEmpty(IEnumerable<string?> items)
        => items.Where(s => !string.IsNullOrEmpty(s)).Select(s => s!).ToArray();
}
