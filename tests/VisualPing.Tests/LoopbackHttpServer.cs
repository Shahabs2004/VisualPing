using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace VisualPing.Tests;

internal sealed record LoopbackRequest(string Method, string Path);

/// <summary>
/// A small HTTP server on 127.0.0.1 for the transport tests. It records the
/// request line and answers with the bytes the test gives. It speaks plain TCP,
/// so no URL permission is needed and tests can stall a response on purpose.
/// </summary>
internal sealed class LoopbackHttpServer : IAsyncDisposable
{
    private const int MaximumRequestBytes = 8 * 1024;

    private readonly TcpListener _listener;
    private readonly X509Certificate2? _certificate;
    private readonly Func<LoopbackRequest, CancellationToken, Task<byte[]>> _reply;
    private readonly CancellationTokenSource _stop = new();
    private readonly List<LoopbackRequest> _requests = new();
    private readonly Task _acceptLoop;

    private LoopbackHttpServer(X509Certificate2? certificate, Func<LoopbackRequest, CancellationToken, Task<byte[]>> reply)
    {
        _certificate = certificate;
        _reply = reply;
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        _acceptLoop = AcceptAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public string BaseUrl => $"http://127.0.0.1:{Port}";

    public string TlsUrl => $"https://127.0.0.1:{Port}";

    public IReadOnlyList<LoopbackRequest> Requests
    {
        get
        {
            lock (_requests)
                return _requests.ToArray();
        }
    }

    public static LoopbackHttpServer Start(Func<LoopbackRequest, byte[]> reply, X509Certificate2? certificate = null)
        => new(certificate, (request, _) => Task.FromResult(reply(request)));

    public static LoopbackHttpServer Start(Func<LoopbackRequest, CancellationToken, Task<byte[]>> reply, X509Certificate2? certificate = null)
        => new(certificate, reply);

    public static byte[] Answer(int statusCode, string reason, string? location = null)
        => Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {statusCode} {reason}\r\n" +
            (location is null ? string.Empty : $"Location: {location}\r\n") +
            "Content-Length: 0\r\n" +
            "Connection: close\r\n" +
            "\r\n");

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        _listener.Stop();

        try
        {
            await _acceptLoop.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            // The server was still waiting for a reply. That is not a test failure.
        }

        _stop.Dispose();
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;

            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token);
            }
            catch
            {
                return;
            }

            using (client)
            {
                SslStream? ssl = null;

                try
                {
                    Stream stream = client.GetStream();

                    if (_certificate is not null)
                    {
                        ssl = new SslStream(stream, leaveInnerStreamOpen: false);
                        await ssl.AuthenticateAsServerAsync(_certificate, clientCertificateRequired: false, checkCertificateRevocation: false);
                        stream = ssl;
                    }

                    var request = await ReadRequestAsync(stream, _stop.Token);

                    if (request is null)
                        continue;

                    lock (_requests)
                        _requests.Add(request);

                    var response = await _reply(request, _stop.Token);
                    await stream.WriteAsync(response, _stop.Token);
                    await stream.FlushAsync(_stop.Token);
                }
                catch
                {
                    // The client went away, for example after its own timeout.
                }
                finally
                {
                    ssl?.Dispose();
                }
            }
        }
    }

    private static async Task<LoopbackRequest?> ReadRequestAsync(Stream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[MaximumRequestBytes];
        var total = 0;

        while (total < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(total), cancellationToken);

            if (read == 0)
                break;

            total += read;

            if (buffer.AsSpan(0, total).IndexOf("\r\n\r\n"u8) >= 0)
                break;
        }

        if (total == 0)
            return null;

        var parts = Encoding.ASCII.GetString(buffer, 0, total).Split("\r\n")[0].Split(' ');

        return parts.Length >= 2 ? new LoopbackRequest(parts[0], parts[1]) : null;
    }
}
