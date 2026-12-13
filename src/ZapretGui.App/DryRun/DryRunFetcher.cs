using System.IO;
using System.Text;
using ZapretGui.Core.Download;

namespace ZapretGui.App.DryRun;

/// <summary>Hiçbir şey indirmez; sabitlenmiş dosya adlarıyla yer tutucu dosyalar yazar.</summary>
public sealed class DryRunFetcher(Action<string> log) : IArtifactFetcher
{
    public async Task FetchAsync(Artifact a, string downloadDir, string targetDir, CancellationToken ct)
    {
        log($"[deneme] İndirme (sahte): {a.Url}");
        await Task.Delay(400, ct);
        Directory.CreateDirectory(targetDir);
        foreach (var f in a.Files)
        {
            var target = Path.Combine(targetDir, f.TargetName);
            File.WriteAllText(target, "Deneme modu yer tutucu dosyası; gerçek program değil.", new UTF8Encoding(false));
            log($"[deneme] Yer tutucu yazıldı: {target}");
        }
    }
}
