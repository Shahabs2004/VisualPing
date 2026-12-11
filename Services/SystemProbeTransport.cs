using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using VisualPing.Models;

namespace VisualPing.Services;

public sealed class SystemProbeTransport : IProbeTransport
{
    private const int MaximumRedirects = 2;
    private const int MaximumHeaderBytes = 16 * 1024;

    public async Task<ProbeMeasurement> PingAsync(string host, int timeoutMilliseconds, CancellationToken cancellationToken)
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(host, timeoutMilliseconds)
                .WaitAsync(cancellationToken)
                .ConfigureAwait(false);

            return reply.Status == IPStatus.Success
                ? new ProbeMeasurement(true, reply.RoundtripTime, PingStatus: reply.Status)
                : new ProbeMeasurement(false, Error: reply.Status.ToString(), PingStatus: reply.Status);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            return ProbeMeasurement.Failed(exception.Message);
        }
    }

    public async Task<ProbeMeasurement> TcpConnectAsync(string host, int port, int timeoutMilliseconds, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(timeoutMilliseconds);
        var startedAt = Stopwatch.GetTimestamp();

        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(host, port, timeout.Token).ConfigureAwait(false);
            var elapsed = Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
            return new ProbeMeasurement(true, elapsed, ConnectMilliseconds: elapsed);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return ProbeMeasurement.Failed($"The TCP connection timed out after {timeoutMilliseconds} ms.");
        }
        catch (SocketException exception)
        {
            return ProbeMeasurement.Failed(DescribeSocketException(exception));
        }
        catch (Exception exception)
        {
            return ProbeMeasurement.Failed(exception.Message);
        }
    }

    public async Task<ProbeMeasurement> HttpsAsync(string url, int timeoutMilliseconds, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return ProbeMeasurement.Failed("Enter a valid http or https URL.");

        var totalStartedAt = Stopwatch.GetTimestamp();
        var dns = 0.0;
        var connect = 0.0;
        var tls = 0.0;
        var firstByte = 0.0;
        var redirects = 0;
        var useGet = false;

        while (true)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(timeoutMilliseconds);

            try
            {
                var dnsStartedAt = Stopwatch.GetTimestamp();
                IPAddress[] addresses;

                if (IPAddress.TryParse(uri.DnsSafeHost, out var literal))
                {
                    addresses = new[] { literal };
                }
                else
                {
                    addresses = await Dns.GetHostAddressesAsync(uri.DnsSafeHost, timeout.Token).ConfigureAwait(false);
                }

                dns += Stopwatch.GetElapsedTime(dnsStartedAt).TotalMilliseconds;

                if (addresses.Length == 0)
                    return ProbeMeasurement.Failed("The host name did not resolve to an address.");

                var connectStartedAt = Stopwatch.GetTimestamp();
                using var client = new TcpClient(addresses[0].AddressFamily);
                await client.ConnectAsync(addresses[0], uri.Port, timeout.Token).ConfigureAwait(false);
                connect += Stopwatch.GetElapsedTime(connectStartedAt).TotalMilliseconds;

                using var network = client.GetStream();
                Stream stream = network;

                if (uri.Scheme == Uri.UriSchemeHttps)
                {
                    var ssl = new SslStream(network, leaveInnerStreamOpen: false);
                    var tlsStartedAt = Stopwatch.GetTimestamp();

                    await ssl.AuthenticateAsClientAsync(
                        new SslClientAuthenticationOptions
                        {
                            TargetHost = uri.IdnHost,
                            CertificateRevocationCheckMode = System.Security.Cryptography.X509Certificates.X509RevocationMode.NoCheck
                        },
                        timeout.Token).ConfigureAwait(false);

                    tls += Stopwatch.GetElapsedTime(tlsStartedAt).TotalMilliseconds;
                    stream = ssl;
                }

                var requestStartedAt = Stopwatch.GetTimestamp();
                var response = await SendRequestAsync(stream, uri, useGet ? "GET" : "HEAD", timeout.Token).ConfigureAwait(false);
                firstByte += Stopwatch.GetElapsedTime(requestStartedAt).TotalMilliseconds;

                if (!useGet && response.StatusCode is 405 or 501)
                {
                    useGet = true;
                    if (redirects > MaximumRedirects)
                        return ProbeMeasurement.Failed("The server refused HEAD and the redirect limit was reached.");
                    continue;
                }

                if (response.StatusCode is >= 300 and < 400 && response.Location is not null)
                {
                    if (++redirects > MaximumRedirects)
                        return ProbeMeasurement.Failed("The request was redirected more than twice.");

                    if (!Uri.TryCreate(uri, response.Location, out var redirected) ||
                        (redirected.Scheme != Uri.UriSchemeHttp && redirected.Scheme != Uri.UriSchemeHttps))
                        return ProbeMeasurement.Failed("The redirect target is not a valid http or https URL.");

                    uri = redirected;
                    continue;
                }

                var total = Stopwatch.GetElapsedTime(totalStartedAt).TotalMilliseconds;

                if (response.StatusCode is >= 200 and < 300)
                {
                    return new ProbeMeasurement(
                        true,
                        total,
                        dns,
                        connect,
                        tls,
                        firstByte,
                        StatusCode: response.StatusCode);
                }

                return new ProbeMeasurement(
                    false,
                    total,
                    dns,
                    connect,
                    tls,
                    firstByte,
                    StatusCode: response.StatusCode,
                    Error: response.StatusCode is null
                        ? "The server did not return a valid HTTP status line."
                        : $"HTTP {response.StatusCode}");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                return ProbeMeasurement.Failed($"The HTTPS request timed out after {timeoutMilliseconds} ms.");
            }
            catch (Exception exception)
            {
                return ProbeMeasurement.Failed(exception switch
                {
                    SocketException socket => DescribeSocketException(socket),
                    AuthenticationException auth => auth.Message,
                    _ => exception.Message
                });
            }
        }
    }

    public async Task<ProbeMeasurement> DnsAsync(string host, string? server, int timeoutMilliseconds, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(server))
            return await SystemDnsAsync(host, timeoutMilliseconds, cancellationToken).ConfigureAwait(false);

        if (!IPAddress.TryParse(server.Trim(), out var serverAddress))
            return ProbeMeasurement.Failed("The DNS server must be an IP address.");

        try
        {
            using var udp = new UdpClient(serverAddress.AddressFamily);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(timeoutMilliseconds);

            var id = (ushort)Random.Shared.Next(1, ushort.MaxValue);
            var query = DnsWireFormat.BuildQuery(host, id);
            var startedAt = Stopwatch.GetTimestamp();

            await udp.SendAsync(query, new IPEndPoint(serverAddress, 53), timeout.Token).ConfigureAwait(false);
            var response = await udp.ReceiveAsync(timeout.Token).ConfigureAwait(false);
            var elapsed = Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;

            if (DnsWireFormat.ReadId(response.Buffer) != id)
                return ProbeMeasurement.Failed("The DNS response did not match the query.");

            var addresses = DnsWireFormat.ParseAddresses(response.Buffer);

            return addresses.Count == 0
                ? ProbeMeasurement.Failed("The DNS answer had no addresses.", IPStatus.Unknown)
                : new ProbeMeasurement(true, elapsed, DnsMilliseconds: elapsed, AddressCount: addresses.Count);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return ProbeMeasurement.Failed($"The DNS query timed out after {timeoutMilliseconds} ms.");
        }
        catch (Exception exception)
        {
            return ProbeMeasurement.Failed(exception.Message);
        }
    }

    public async Task<ProbeMeasurement> JitterAsync(string host, int port, int timeoutMilliseconds, CancellationToken cancellationToken)
    {
        try
        {
            using var udp = new UdpClient();
            udp.Connect(host, port);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(timeoutMilliseconds);

            var startedAt = Stopwatch.GetTimestamp();
            await udp.SendAsync(new byte[32], timeout.Token).ConfigureAwait(false);
            var elapsed = Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;

            return new ProbeMeasurement(true, elapsed);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return ProbeMeasurement.Failed($"The UDP send timed out after {timeoutMilliseconds} ms.");
        }
        catch (SocketException exception)
        {
            return ProbeMeasurement.Failed(DescribeSocketException(exception));
        }
        catch (Exception exception)
        {
            return ProbeMeasurement.Failed(exception.Message);
        }
    }

    private async Task<ProbeMeasurement> SystemDnsAsync(string host, int timeoutMilliseconds, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(timeoutMilliseconds);
        var startedAt = Stopwatch.GetTimestamp();

        try
        {
            var addresses = await Dns.GetHostAddressesAsync(host, timeout.Token).ConfigureAwait(false);
            var elapsed = Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;

            return addresses.Length == 0
                ? ProbeMeasurement.Failed("The host name did not resolve to an address.")
                : new ProbeMeasurement(true, elapsed, DnsMilliseconds: elapsed, AddressCount: addresses.Length);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return ProbeMeasurement.Failed($"The DNS query timed out after {timeoutMilliseconds} ms.");
        }
        catch (SocketException exception)
        {
            return ProbeMeasurement.Failed(exception.SocketErrorCode == SocketError.HostNotFound
                ? "The host name does not resolve."
                : DescribeSocketException(exception));
        }
    }

    private async Task<HttpResponse> SendRequestAsync(Stream stream, Uri uri, string method, CancellationToken cancellationToken)
    {
        var request =
            $"{method} {uri.PathAndQuery} HTTP/1.1\r\n" +
            $"Host: {uri.Authority}\r\n" +
            "User-Agent: VisualPing\r\n" +
            "Accept: */*\r\n" +
            "Connection: close\r\n\r\n";

        var requestBytes = Encoding.ASCII.GetBytes(request);
        await stream.WriteAsync(requestBytes, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);

        var buffer = new byte[MaximumHeaderBytes];
        var total = 0;

        while (total < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), cancellationToken)
                .ConfigureAwait(false);

            if (read == 0)
                break;

            total += read;

            if (buffer.AsSpan(0, total).IndexOf("\r\n\r\n"u8) >= 0)
                break;
        }

        return ParseHead(Encoding.ASCII.GetString(buffer, 0, total));
    }

    private static HttpResponse ParseHead(string text)
    {
        var lines = text.Split("\r\n");
        int? status = null;

        if (lines.Length > 0 && lines[0].StartsWith("HTTP/", StringComparison.OrdinalIgnoreCase))
        {
            var parts = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length >= 2 && int.TryParse(parts[1], out var code))
                status = code;
        }

        string? location = null;

        foreach (var line in lines.Skip(1))
        {
            if (line.Length == 0)
                break;

            if (line.StartsWith("Location:", StringComparison.OrdinalIgnoreCase))
                location = line["Location:".Length..].Trim();
        }

        return new HttpResponse(status, location);
    }

    private static string DescribeSocketException(SocketException exception) => exception.SocketErrorCode switch
    {
        SocketError.ConnectionRefused => "The connection was refused.",
        SocketError.TimedOut => "The operation timed out.",
        SocketError.HostNotFound => "The host name does not resolve.",
        SocketError.HostUnreachable => "The host is unreachable.",
        SocketError.NetworkUnreachable => "The network is unreachable.",
        SocketError.ConnectionReset => "The connection was reset.",
        SocketError.AccessDenied => "Access was denied.",
        _ => exception.Message
    };

    private sealed record HttpResponse(int? StatusCode, string? Location);
}
