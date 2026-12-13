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

/// <param name="certificateValidation">
/// Optional check for the server certificate. The app leaves it null and uses
/// the normal TLS rules. Tests use it to trust a certificate they made.
/// </param>
public sealed class SystemProbeTransport(RemoteCertificateValidationCallback? certificateValidation = null) : IProbeTransport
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
        double? dns = null;
        double? connect = null;
        double? tls = null;
        double? firstByte = null;
        var redirects = 0;
        var useGet = false;

        while (true)
        {
            try
            {
                var (addresses, dnsElapsed) = await MeasureAsync(
                    token => ResolveAsync(uri.DnsSafeHost, token),
                    cancellationToken,
                    timeoutMilliseconds).ConfigureAwait(false);
                dns = (dns ?? 0) + dnsElapsed;

                if (addresses.Length == 0)
                    return ProbeMeasurement.Failed("The host name did not resolve to an address.");

                using var client = new TcpClient(addresses[0].AddressFamily);
                connect = (connect ?? 0) + await MeasureAsync(
                    async token => await client.ConnectAsync(addresses[0], uri.Port, token).ConfigureAwait(false),
                    cancellationToken,
                    timeoutMilliseconds).ConfigureAwait(false);

                using var network = client.GetStream();
                Stream stream = network;

                if (uri.Scheme == Uri.UriSchemeHttps)
                {
                    var ssl = new SslStream(network, leaveInnerStreamOpen: false);
                    tls = (tls ?? 0) + await MeasureAsync(
                        token => ssl.AuthenticateAsClientAsync(
                            new SslClientAuthenticationOptions
                            {
                                TargetHost = uri.IdnHost,
                                CertificateRevocationCheckMode = System.Security.Cryptography.X509Certificates.X509RevocationMode.NoCheck,
                                RemoteCertificateValidationCallback = certificateValidation
                            },
                            token),
                        cancellationToken,
                        timeoutMilliseconds).ConfigureAwait(false);

                    stream = ssl;
                }

                var (response, firstByteElapsed) = await MeasureAsync(
                    token => SendRequestAsync(stream, uri, useGet ? "GET" : "HEAD", token),
                    cancellationToken,
                    timeoutMilliseconds).ConfigureAwait(false);
                firstByte = (firstByte ?? 0) + firstByteElapsed;

                if (!useGet && response.StatusCode is 405 or 501)
                {
                    useGet = true;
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
                return new ProbeMeasurement(
                    false,
                    TotalMilliseconds: Stopwatch.GetElapsedTime(totalStartedAt).TotalMilliseconds,
                    DnsMilliseconds: dns,
                    ConnectMilliseconds: connect,
                    TlsMilliseconds: tls,
                    FirstByteMilliseconds: firstByte,
                    Error: $"The HTTPS request timed out after {timeoutMilliseconds} ms.");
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

    private static async Task<(T Result, double ElapsedMilliseconds)> MeasureAsync<T>(
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken,
        int timeoutMilliseconds)
    {
        T result = default!;
        var elapsed = await MeasureAsync(
            async token =>
            {
                result = await action(token).ConfigureAwait(false);
            },
            cancellationToken,
            timeoutMilliseconds).ConfigureAwait(false);

        return (result, elapsed);
    }

    private static async Task<double> MeasureAsync(
        Func<CancellationToken, Task> action,
        CancellationToken cancellationToken,
        int timeoutMilliseconds)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(timeoutMilliseconds);

        var startedAt = Stopwatch.GetTimestamp();
        await action(timeout.Token).ConfigureAwait(false);
        return Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
    }

    private static async Task<IPAddress[]> ResolveAsync(string host, CancellationToken cancellationToken)
        => IPAddress.TryParse(host, out var literal)
            ? new[] { literal }
            : await Dns.GetHostAddressesAsync(host, cancellationToken).ConfigureAwait(false);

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
