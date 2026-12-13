namespace ZapretGui.Core.Download;

public record PinnedFile(string ZipEntry, string TargetName, string? Sha256);

public record Artifact
{
    public string Url { get; }
    public string? ZipSha256 { get; }
    public IReadOnlyList<PinnedFile> Files { get; }

    public Artifact(string url, string? zipSha256, IReadOnlyList<PinnedFile> files)
    {
        if (zipSha256 is null && (files.Count == 0 || files.Any(f => f.Sha256 is null)))
            throw new ArgumentException("Her indirmenin zip hash'i ya da tüm dosya hash'leri olmalı.", nameof(files));
        Url = url;
        ZipSha256 = zipSha256;
        Files = files;
    }
}

public static class PinnedArtifacts
{
    private const string ZapretPrefix = "zapret-v72.13/binaries/windows-x86_64/";

    private static PinnedFile Z(string name, string sha) => new(ZapretPrefix + name, name, sha);

    public static readonly Artifact Zapret = new(
        "https://github.com/bol-van/zapret/releases/download/v72.13/zapret-v72.13.zip",
        null,
        [
            Z("winws.exe", "a14bff1df6234ea555d2e0c61b589f0707c0b12d6c9b7eeccda76012154996e8"),
            Z("WinDivert.dll", "c1e060ee19444a259b2162f8af0f3fe8c4428a1c6f694dce20de194ac8d7d9a2"),
            Z("WinDivert64.sys", "8da085332782708d8767bcace5327a6ec7283c17cfb85e40b03cd2323a90ddc2"),
            Z("cygwin1.dll", "103104a52e5293ce418944725df19e2bf81ad9269b9a120d71d39028e821499b"),
        ]);

    public static readonly Artifact DnsCrypt = new(
        "https://github.com/DNSCrypt/dnscrypt-proxy/releases/download/2.1.21/dnscrypt-proxy-win64-2.1.21.zip",
        "d4eaf32b53ed47351d7d4a92675fecd578f1a47f4fcdda0b31464ee6132ee033",
        [new PinnedFile("win64/dnscrypt-proxy.exe", "dnscrypt-proxy.exe", null)]);
}
