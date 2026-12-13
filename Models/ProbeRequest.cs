using System.Net;

namespace VisualPing.Models;

public sealed record ProbeRequest
{
    public ProbeKind Kind { get; init; } = ProbeKind.Ping;
    public string Host { get; init; } = string.Empty;
    public int Port { get; init; } = 80;
    public string Url { get; init; } = string.Empty;
    public string? DnsServer { get; init; }
    public int TimeoutMilliseconds { get; init; } = 1000;
    public int IntervalMilliseconds { get; init; } = 1000;

    public string Describe() => Kind switch
    {
        ProbeKind.Ping => Host.Trim(),
        ProbeKind.Tcp => $"{Host.Trim()}:{Port}",
        ProbeKind.Https => Url.Trim(),
        ProbeKind.Dns => string.IsNullOrWhiteSpace(DnsServer) ? Host.Trim() : $"{Host.Trim()} via {DnsServer}",
        ProbeKind.Jitter => $"{Host.Trim()}:{Port}",
        _ => Host.Trim()
    };

    public static bool TryValidate(ProbeRequest request, out string error)
    {
        error = string.Empty;

        if (request.TimeoutMilliseconds <= 0)
        {
            error = "Timeout must be greater than 0.";
            return false;
        }

        if (request.IntervalMilliseconds <= 0)
        {
            error = "Interval must be greater than 0.";
            return false;
        }

        switch (request.Kind)
        {
            case ProbeKind.Ping:
            case ProbeKind.Dns:
                if (string.IsNullOrWhiteSpace(request.Host))
                {
                    error = "Enter a host name or IP address.";
                    return false;
                }

                if (request.Kind == ProbeKind.Dns &&
                    !string.IsNullOrWhiteSpace(request.DnsServer) &&
                    !IPAddress.TryParse(request.DnsServer.Trim(), out _))
                {
                    error = "The DNS server must be an IP address.";
                    return false;
                }

                return true;

            case ProbeKind.Tcp:
            case ProbeKind.Jitter:
                if (string.IsNullOrWhiteSpace(request.Host))
                {
                    error = "Enter a host name or IP address.";
                    return false;
                }

                if (request.Port is < 1 or > 65535)
                {
                    error = "Port must be between 1 and 65535.";
                    return false;
                }

                return true;

            case ProbeKind.Https:
                if (!Uri.TryCreate(request.Url?.Trim(), UriKind.Absolute, out var uri) ||
                    (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                {
                    error = "Enter a valid http or https URL.";
                    return false;
                }

                return true;

            default:
                error = "Unsupported probe kind.";
                return false;
        }
    }
}
