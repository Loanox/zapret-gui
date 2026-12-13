namespace ZapretGui.Core.Probe;

public sealed class HttpsProbe : IProbe
{
    private const int MaxBody = 32 * 1024;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(8);
    private const string UserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36";

    private readonly HttpClient _client;

    public HttpsProbe(HttpMessageHandler? handler = null)
    {
        _client = handler is null
            ? new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.Zero })
            : new HttpClient(handler);
        _client.Timeout = System.Threading.Timeout.InfiniteTimeSpan;
        _client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
    }

    public async Task<bool> CheckAsync(Uri target, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(Timeout);
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, target);
            req.Headers.ConnectionClose = true;
            using var resp = await _client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            await using var body = await resp.Content.ReadAsStreamAsync(cts.Token);
            var buf = new byte[8192];
            int total = 0, n;
            while (total < MaxBody && (n = await body.ReadAsync(buf, cts.Token)) > 0)
                total += n;
            return true;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException)
        {
            ct.ThrowIfCancellationRequested();
            return false;
        }
    }
}
