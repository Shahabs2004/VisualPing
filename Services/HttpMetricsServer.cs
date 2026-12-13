using System.Net;
using System.Text;

namespace VisualPing.Services;

public sealed class HttpMetricsServer : IDisposable
{
    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private Func<string>? _metricsProvider;
    private int _port;

    public bool IsRunning => _listener is not null && _listener.IsListening;

    public void Start(int port, Func<string> metricsProvider)
    {
        Stop();
        if (port < 1 || port > 65535)
            throw new ArgumentOutOfRangeException(nameof(port));

        _metricsProvider = metricsProvider;
        _port = port;
        _listener = new HttpListener();
        _listener.Prefixes.Add($"http://localhost:{port}/");
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        _listener.Start();
        _cts = new CancellationTokenSource();
        _loop = Task.Run(() => LoopAsync(_cts.Token));
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        try { _listener?.Close(); } catch { }
        _listener = null;
        _cts = null;
        _loop = null;
    }

    private async Task LoopAsync(CancellationToken token)
    {
        var listener = _listener;
        if (listener is null) return;
        while (!token.IsCancellationRequested && listener.IsListening)
        {
            HttpListenerContext? ctx = null;
            try
            {
                ctx = await listener.GetContextAsync().WaitAsync(token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                if (token.IsCancellationRequested) break;
                continue;
            }

            _ = Task.Run(() => Handle(ctx), token);
        }
    }

    private void Handle(HttpListenerContext ctx)
    {
        try
        {
            var path = ctx.Request.Url?.AbsolutePath ?? "/";
            if (path == "/health")
            {
                var bytes = Encoding.UTF8.GetBytes("ok");
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "text/plain";
                ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
            }
            else if (path == "/metrics")
            {
                var text = _metricsProvider?.Invoke() ?? string.Empty;
                var bytes = Encoding.UTF8.GetBytes(text);
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "text/plain; version=0.0.4";
                ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
            }
            else
            {
                ctx.Response.StatusCode = 404;
            }
        }
        catch
        {
            // ignore
        }
        finally
        {
            try { ctx.Response.Close(); } catch { }
        }
    }

    public void Dispose() => Stop();
}
