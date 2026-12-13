using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using ZapretGui.Core.Download;

namespace ZapretGui.Core.Tests;

public class FetcherTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "zgui-fetch-" + Guid.NewGuid().ToString("N"));
    private string DownloadDir => Path.Combine(_root, "indirilen");
    private string TargetDir => Path.Combine(_root, "engine");

    public FetcherTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private sealed class FakeHandler(byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
    }

    private static string Hex(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

    private static byte[] MakeZip(params (string name, byte[] data)[] entries)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            foreach (var (name, data) in entries)
            {
                using var s = zip.CreateEntry(name).Open();
                s.Write(data);
            }
        return ms.ToArray();
    }

    private static readonly byte[] A = [1, 2, 3];
    private static readonly byte[] B = [4, 5, 6, 7];
    private static readonly byte[] Junk = [9, 9];

    private static byte[] SampleZip() => MakeZip(("pkg/a.exe", A), ("pkg/b.dll", B), ("pkg/junk.txt", Junk));

    private static Artifact Art(string? zipHash, string? aHash = null, string? bHash = null) => new(
        "https://example.test/dl/pkg.zip", zipHash,
        [new PinnedFile("pkg/a.exe", "a.exe", aHash ?? Hex(A)), new PinnedFile("pkg/b.dll", "b.dll", bHash ?? Hex(B))]);

    private Task Fetch(Artifact a, byte[] zip) =>
        new ArtifactFetcher(new FakeHandler(zip)).FetchAsync(a, DownloadDir, TargetDir, CancellationToken.None);

    [Fact]
    public async Task Extracts_only_pinned_files()
    {
        await Fetch(Art(null), SampleZip());
        Assert.Equal(new[] { "a.exe", "b.dll" }, Directory.GetFiles(TargetDir).Select(f => Path.GetFileName(f)!).Order().ToArray());
        Assert.Equal(A, File.ReadAllBytes(Path.Combine(TargetDir, "a.exe")));
        Assert.DoesNotContain(Directory.GetDirectories(_root), d => d.Contains(".tmp-"));
    }

    [Fact]
    public async Task Wrong_file_hash_throws_and_writes_nothing()
    {
        var ex = await Assert.ThrowsAsync<HashMismatchException>(() => Fetch(Art(null, bHash: new string('0', 64)), SampleZip()));
        Assert.Equal("b.dll", ex.Name);
        Assert.False(Directory.Exists(TargetDir));
        Assert.DoesNotContain(Directory.GetDirectories(_root), d => d.Contains(".tmp-"));
    }

    [Fact]
    public async Task Wrong_zip_hash_throws()
    {
        await Assert.ThrowsAsync<HashMismatchException>(() => Fetch(Art(new string('0', 64)), SampleZip()));
        Assert.False(Directory.Exists(TargetDir));
    }

    [Fact]
    public async Task Correct_zip_hash_passes()
    {
        var zip = SampleZip();
        await Fetch(Art(Hex(zip).ToUpperInvariant()), zip);
        Assert.True(File.Exists(Path.Combine(TargetDir, "a.exe")));
    }

    [Fact]
    public async Task Zip_deleted_after_fetch()
    {
        await Fetch(Art(null), SampleZip());
        Assert.Empty(Directory.GetFiles(DownloadDir));

        await Assert.ThrowsAsync<HashMismatchException>(() => Fetch(Art(new string('0', 64)), SampleZip()));
        Assert.Empty(Directory.GetFiles(DownloadDir));
    }

    [Fact]
    public async Task Missing_pinned_entry_throws_hash_mismatch()
    {
        var zip = MakeZip(("pkg/a.exe", A));
        var ex = await Assert.ThrowsAsync<HashMismatchException>(() => Fetch(Art(null), zip));
        Assert.Equal("b.dll", ex.Name);
        Assert.Contains("Dosya doğrulanamadı", ex.Message);
        Assert.False(Directory.Exists(TargetDir));
    }

    [Fact]
    public async Task Existing_files_are_overwritten()
    {
        Directory.CreateDirectory(TargetDir);
        File.WriteAllBytes(Path.Combine(TargetDir, "a.exe"), [0]);
        await Fetch(Art(null), SampleZip());
        Assert.Equal(A, File.ReadAllBytes(Path.Combine(TargetDir, "a.exe")));
    }

    [Fact]
    public async Task Failed_move_rolls_back_to_previous_files()
    {
        Directory.CreateDirectory(TargetDir);
        byte[] oldA = [0xA], oldB = [0xB];
        File.WriteAllBytes(Path.Combine(TargetDir, "a.exe"), oldA);
        var bPath = Path.Combine(TargetDir, "b.dll");
        File.WriteAllBytes(bPath, oldB);

        using (new FileStream(bPath, FileMode.Open, FileAccess.Read, FileShare.None))
            await Assert.ThrowsAnyAsync<IOException>(() => Fetch(Art(null), SampleZip()));

        Assert.Equal(oldA, File.ReadAllBytes(Path.Combine(TargetDir, "a.exe")));
        Assert.Equal(oldB, File.ReadAllBytes(bPath));
        Assert.Equal(2, Directory.GetFiles(TargetDir).Length);
        Assert.DoesNotContain(Directory.GetDirectories(_root), d => d.Contains(".tmp-"));
        Assert.Empty(Directory.GetFiles(DownloadDir));
    }

    [Fact]
    public void Artifact_without_any_hash_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => new Artifact("https://x/y.zip", null, [new PinnedFile("e", "e", null)]));
        Assert.Throws<ArgumentException>(() => new Artifact("https://x/y.zip", null, []));
    }

    [Fact]
    public void Pinned_artifacts_match_constraints()
    {
        Assert.Equal(4, PinnedArtifacts.Zapret.Files.Count);
        Assert.Null(PinnedArtifacts.Zapret.ZipSha256);
        Assert.All(PinnedArtifacts.Zapret.Files, f => Assert.StartsWith("zapret-v72.13/binaries/windows-x86_64/", f.ZipEntry));
        Assert.Equal("d4eaf32b53ed47351d7d4a92675fecd578f1a47f4fcdda0b31464ee6132ee033", PinnedArtifacts.DnsCrypt.ZipSha256);
        Assert.Equal("win64/dnscrypt-proxy.exe", PinnedArtifacts.DnsCrypt.Files.Single().ZipEntry);
    }
}
