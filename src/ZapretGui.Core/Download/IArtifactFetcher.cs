namespace ZapretGui.Core.Download;

public interface IArtifactFetcher
{
    Task FetchAsync(Artifact a, string downloadDir, string targetDir, CancellationToken ct);
}
