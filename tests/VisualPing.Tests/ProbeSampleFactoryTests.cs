using System.Net.NetworkInformation;
using VisualPing.Models;

namespace VisualPing.Tests;

public sealed class ProbeSampleFactoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_PingSuccess_UsesRoundTripTime()
    {
        var measurement = new ProbeMeasurement(true, 42, PingStatus: IPStatus.Success);

        var sample = ProbeSampleFactory.Create(ProbeKind.Ping, measurement, Now);

        Assert.True(sample.IsSuccess);
        Assert.Equal(42, sample.LatencyMilliseconds);
        Assert.Equal(ProbeKind.Ping, sample.Kind);
    }

    [Fact]
    public void Create_PingFailure_KeepsStatusAndNoLatency()
    {
        var measurement = ProbeMeasurement.Failed(nameof(IPStatus.TimedOut), IPStatus.TimedOut);

        var sample = ProbeSampleFactory.Create(ProbeKind.Ping, measurement, Now);

        Assert.False(sample.IsSuccess);
        Assert.Null(sample.LatencyMilliseconds);
        Assert.Equal(IPStatus.TimedOut, sample.PingStatus);
    }

    [Fact]
    public void Create_Tcp_UsesConnectTimeAsLatency()
    {
        var measurement = new ProbeMeasurement(true, 12.5, ConnectMilliseconds: 12.5);

        var sample = ProbeSampleFactory.Create(ProbeKind.Tcp, measurement, Now);

        Assert.Equal(12.5, sample.LatencyMilliseconds);
        Assert.Equal(12.5, sample.ConnectMilliseconds);
    }

    [Fact]
    public void Create_Https_KeepsEachTiming()
    {
        var measurement = new ProbeMeasurement(
            true,
            150,
            DnsMilliseconds: 10,
            ConnectMilliseconds: 20,
            TlsMilliseconds: 70,
            FirstByteMilliseconds: 50,
            StatusCode: 200);

        var sample = ProbeSampleFactory.Create(ProbeKind.Https, measurement, Now);

        Assert.Equal(150, sample.LatencyMilliseconds);
        Assert.Equal(10, sample.DnsMilliseconds);
        Assert.Equal(20, sample.ConnectMilliseconds);
        Assert.Equal(70, sample.TlsMilliseconds);
        Assert.Equal(50, sample.FirstByteMilliseconds);
        Assert.Equal(200, sample.StatusCode);
    }

    [Fact]
    public void Create_HttpsFailure_ReportsStatusCode()
    {
        var measurement = new ProbeMeasurement(
            false, 80, DnsMilliseconds: 5, ConnectMilliseconds: 15, TlsMilliseconds: 20,
            FirstByteMilliseconds: 40, StatusCode: 503, Error: "HTTP 503");

        var sample = ProbeSampleFactory.Create(ProbeKind.Https, measurement, Now);

        Assert.False(sample.IsSuccess);
        Assert.Equal(503, sample.StatusCode);
        Assert.Null(sample.LatencyMilliseconds);
    }

    [Fact]
    public void Create_Dns_ReportsAddressCount()
    {
        var measurement = new ProbeMeasurement(true, 8, DnsMilliseconds: 8, AddressCount: 3);

        var sample = ProbeSampleFactory.Create(ProbeKind.Dns, measurement, Now);

        Assert.Equal(3, sample.AddressCount);
    }

    [Fact]
    public void Create_Jitter_UsesGapAsLatency()
    {
        var measurement = new ProbeMeasurement(true, 0.4);

        var sample = ProbeSampleFactory.Create(ProbeKind.Jitter, measurement, Now, gapMilliseconds: 202.5);

        Assert.True(sample.IsSuccess);
        Assert.Equal(202.5, sample.LatencyMilliseconds);
    }

    [Fact]
    public void SelectColourValue_UsesRequestedHttpsMetric()
    {
        var sample = new ProbeSample(
            ProbeKind.Https, Now, true, 150,
            DnsMilliseconds: 10, ConnectMilliseconds: 20, TlsMilliseconds: 70, FirstByteMilliseconds: 50);

        Assert.Equal(150, ProbeSampleFactory.SelectColourValue(sample, HttpsColorMetric.Total));
        Assert.Equal(10, ProbeSampleFactory.SelectColourValue(sample, HttpsColorMetric.Dns));
        Assert.Equal(70, ProbeSampleFactory.SelectColourValue(sample, HttpsColorMetric.Tls));
        Assert.Equal(50, ProbeSampleFactory.SelectColourValue(sample, HttpsColorMetric.FirstByte));
    }

    [Fact]
    public void ProbeTimings_HttpsTotal_SumsThePartsWhenTotalIsMissing()
    {
        var measurement = new ProbeMeasurement(
            true, null, DnsMilliseconds: 10, ConnectMilliseconds: 20, TlsMilliseconds: 30, FirstByteMilliseconds: 40);

        Assert.Equal(100, ProbeTimings.HttpsTotal(measurement));
    }

    [Fact]
    public void ProbeTimings_HttpsTotal_PrefersMeasuredTotal()
    {
        var measurement = new ProbeMeasurement(
            true, 111, DnsMilliseconds: 10, ConnectMilliseconds: 20, TlsMilliseconds: 30, FirstByteMilliseconds: 40);

        Assert.Equal(111, ProbeTimings.HttpsTotal(measurement));
    }

    [Fact]
    public void ProbeTimings_Gap_ReturnsNullForTheFirstSample()
    {
        Assert.Null(ProbeTimings.Gap(null, Now));
        Assert.Equal(500, ProbeTimings.Gap(Now, Now.AddMilliseconds(500)));
    }

    [Fact]
    public void ProbeRequest_RejectsInvalidInput()
    {
        Assert.False(ProbeRequest.TryValidate(new ProbeRequest { Kind = ProbeKind.Https, Url = "not a url" }, out _));
        Assert.False(ProbeRequest.TryValidate(new ProbeRequest { Kind = ProbeKind.Tcp, Host = "127.0.0.1", Port = 0 }, out _));
        Assert.False(ProbeRequest.TryValidate(new ProbeRequest { Kind = ProbeKind.Dns, Host = "example.com", DnsServer = "not-an-ip" }, out _));
        Assert.False(ProbeRequest.TryValidate(new ProbeRequest { Kind = ProbeKind.Ping, Host = " " }, out _));
        Assert.True(ProbeRequest.TryValidate(new ProbeRequest { Kind = ProbeKind.Ping, Host = "127.0.0.1" }, out _));
    }
}
