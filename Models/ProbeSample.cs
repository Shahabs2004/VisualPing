using System.Net.NetworkInformation;

namespace VisualPing.Models;

public sealed record ProbeSample(
    ProbeKind Kind,
    DateTimeOffset Timestamp,
    bool IsSuccess,
    double? LatencyMilliseconds,
    string? Error = null,
    double? DnsMilliseconds = null,
    double? ConnectMilliseconds = null,
    double? TlsMilliseconds = null,
    double? FirstByteMilliseconds = null,
    int? AddressCount = null,
    int? StatusCode = null,
    IPStatus PingStatus = IPStatus.Success)
{
    public static ProbeSample Ping(DateTimeOffset timestamp, long? roundtripTime, IPStatus status, string? error = null)
        => new(
            ProbeKind.Ping,
            timestamp,
            status == IPStatus.Success && roundtripTime.HasValue,
            roundtripTime,
            error,
            PingStatus: status);
}
