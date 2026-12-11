using System.Net.NetworkInformation;

namespace VisualPing.Models;

public readonly record struct ProbeMeasurement(
    bool Success,
    double? TotalMilliseconds = null,
    double? DnsMilliseconds = null,
    double? ConnectMilliseconds = null,
    double? TlsMilliseconds = null,
    double? FirstByteMilliseconds = null,
    int? AddressCount = null,
    int? StatusCode = null,
    string? Error = null,
    IPStatus PingStatus = IPStatus.Success)
{
    public static ProbeMeasurement Failed(string error, IPStatus pingStatus = IPStatus.Unknown)
        => new(false, Error: error, PingStatus: pingStatus);
}

public static class ProbeSampleFactory
{
    public static ProbeSample Create(
        ProbeKind kind,
        ProbeMeasurement measurement,
        DateTimeOffset timestamp,
        double? gapMilliseconds = null)
    {
        var latency = measurement.Success
            ? kind == ProbeKind.Jitter ? gapMilliseconds : measurement.TotalMilliseconds
            : null;

        return new ProbeSample(
            kind,
            timestamp,
            measurement.Success,
            latency,
            measurement.Error,
            measurement.DnsMilliseconds,
            measurement.ConnectMilliseconds,
            measurement.TlsMilliseconds,
            measurement.FirstByteMilliseconds,
            measurement.AddressCount,
            measurement.StatusCode,
            measurement.PingStatus);
    }

    public static double? SelectColourValue(ProbeSample sample, HttpsColorMetric metric)
    {
        if (sample.Kind != ProbeKind.Https)
            return sample.LatencyMilliseconds;

        return metric switch
        {
            HttpsColorMetric.Dns => sample.DnsMilliseconds,
            HttpsColorMetric.Tls => sample.TlsMilliseconds,
            HttpsColorMetric.FirstByte => sample.FirstByteMilliseconds,
            _ => ProbeTimings.HttpsTotal(sample)
        };
    }

    public static double? SelectColourValue(ProbeSample sample, ProbeKind kind, HttpsColorMetric metric)
        => kind == ProbeKind.Https ? SelectColourValue(sample, metric) : sample.LatencyMilliseconds;
}

public static class ProbeTimings
{
    public static double? HttpsTotal(ProbeMeasurement measurement)
    {
        if (measurement.TotalMilliseconds.HasValue)
            return measurement.TotalMilliseconds;

        var parts = new[]
        {
            measurement.DnsMilliseconds,
            measurement.ConnectMilliseconds,
            measurement.TlsMilliseconds,
            measurement.FirstByteMilliseconds
        };

        return parts.Any(part => part.HasValue)
            ? parts.Sum(part => part ?? 0)
            : null;
    }

    public static double? HttpsTotal(ProbeSample sample)
    {
        if (sample.LatencyMilliseconds.HasValue)
            return sample.LatencyMilliseconds;

        var parts = new[]
        {
            sample.DnsMilliseconds,
            sample.ConnectMilliseconds,
            sample.TlsMilliseconds,
            sample.FirstByteMilliseconds
        };

        return parts.Any(part => part.HasValue)
            ? parts.Sum(part => part ?? 0)
            : null;
    }

    public static double? Gap(DateTimeOffset? previousSuccess, DateTimeOffset current)
        => previousSuccess.HasValue
            ? Math.Max(0, (current - previousSuccess.Value).TotalMilliseconds)
            : null;
}
