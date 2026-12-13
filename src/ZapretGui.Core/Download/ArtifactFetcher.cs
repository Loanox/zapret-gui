using System.IO.Compression;
using System.Security.Cryptography;

namespace ZapretGui.Core.Download;

public class HashMismatchException(string name)
    : Exception($"Dosya doğrulanamadı: {name}")
{
    public string Name { get; } = name;
}

public class ArtifactFetcher : IArtifactFetcher
{
    private readonly HttpClient _http;

    public ArtifactFetcher(HttpMessageHandler handler)
        => _http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(10) };

    public async Task FetchAsync(Artifact a, string downloadDir, string targetDir, CancellationToken ct)
    {
        Directory.CreateDirectory(downloadDir);
        var zipPath = Path.Combine(downloadDir, Path.GetFileName(new Uri(a.Url).AbsolutePath));
        var tmpDir = targetDir.TrimEnd('\\', '/') + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            using (var resp = await _http.GetAsync(a.Url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                await using var src = await resp.Content.ReadAsStreamAsync(ct);
                await using var dst = File.Create(zipPath);
                await src.CopyToAsync(dst, ct);
            }

            if (a.ZipSha256 is not null && !await HashMatches(zipPath, a.ZipSha256, ct))
                throw new HashMismatchException(Path.GetFileName(zipPath));

            Directory.CreateDirectory(tmpDir);
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                foreach (var f in a.Files)
                {
                    var entry = zip.GetEntry(f.ZipEntry) ?? throw new HashMismatchException(f.TargetName);
                    var outPath = Path.Combine(tmpDir, f.TargetName);
                    await using (var es = entry.Open())
                    await using (var os = File.Create(outPath))
                        await es.CopyToAsync(os, ct);
                    if (f.Sha256 is not null && !await HashMatches(outPath, f.Sha256, ct))
                        throw new HashMismatchException(f.TargetName);
                }
            }

            Directory.CreateDirectory(targetDir);
            foreach (var f in a.Files)
                File.Move(Path.Combine(tmpDir, f.TargetName), Path.Combine(targetDir, f.TargetName), overwrite: true);
        }
        finally
        {
            try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { }
            try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
        }
    }

    private static async Task<bool> HashMatches(string path, string expected, CancellationToken ct)
    {
        await using var s = File.OpenRead(path);
        var actual = Convert.ToHexString(await SHA256.HashDataAsync(s, ct)).ToLowerInvariant();
        return string.Equals(actual, expected.ToLowerInvariant(), StringComparison.Ordinal);
    }
}
