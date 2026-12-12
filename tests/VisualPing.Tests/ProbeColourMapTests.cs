using System.Windows.Media;
using VisualPing.Controls;
using VisualPing.Models;

namespace VisualPing.Tests;

public sealed class ProbeColourMapTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void HttpsTotal_ScalesGreenOverFourTimesTheTimeout()
    {
        var sample = new ProbeSample(ProbeKind.Https, Now, true, 2000, DnsMilliseconds: 10, ConnectMilliseconds: 20, TlsMilliseconds: 70, FirstByteMilliseconds: 50);

        var colour = ProbeColourMap.GetSampleColor(sample, ProbeKind.Https, HttpsColorMetric.Total, 1000, 1000);

        Assert.Equal(Color.FromRgb(0, 127, 0), colour);
    }

    [Fact]
    public void HttpsTotal_StaysFasterThanASingleTimeoutForTheSameTotal()
    {
        var sample = new ProbeSample(ProbeKind.Https, Now, true, 2000, DnsMilliseconds: 10, ConnectMilliseconds: 20, TlsMilliseconds: 70, FirstByteMilliseconds: 50);

        var totalColour = ProbeColourMap.GetSampleColor(sample, ProbeKind.Https, HttpsColorMetric.Total, 1000, 1000);
        var dnsColour = ProbeColourMap.GetSampleColor(sample, ProbeKind.Https, HttpsColorMetric.Dns, 1000, 1000);

        Assert.True(totalColour.G > 40, "Total time should not be at the slow floor when it only used half of the four-timeout scale.");
        Assert.Equal(255, dnsColour.G);
    }

    [Fact]
    public void SlowSuccess_KeepsADarkGreenFloorInsteadOfBlack()
    {
        var sample = new ProbeSample(ProbeKind.Ping, Now, true, 10_000);

        var colour = ProbeColourMap.GetSampleColor(sample, ProbeKind.Ping, HttpsColorMetric.Total, 1000, 1000);

        Assert.Equal(Color.FromRgb(0, 40, 0), colour);
        Assert.NotEqual(Colors.Black, colour);
    }

    [Fact]
    public void ColourScale_Blue_UsesBlueChannel()
    {
        var sample = new ProbeSample(ProbeKind.Ping, Now, true, 10);

        var colour = ProbeColourMap.GetSampleColor(sample, ProbeKind.Ping, HttpsColorMetric.Total, 1000, 1000, ColourScale.Blue);

        Assert.Equal(255, colour.B);
        Assert.Equal(0, colour.R);
    }

    [Fact]
    public void FirstJitterPacketWithoutAGap_IsDrawnAsOnTime()
    {
        var sample = new ProbeSample(ProbeKind.Jitter, Now, true, null);

        var colour = ProbeColourMap.GetSampleColor(sample, ProbeKind.Jitter, HttpsColorMetric.Total, 1000, 1000);

        Assert.Equal(Color.FromRgb(0, 255, 0), colour);
    }

    [Fact]
    public void JitterPacketFarFromTheInterval_IsDrawnAtTheSlowFloor()
    {
        var sample = new ProbeSample(ProbeKind.Jitter, Now, true, 2000);

        var colour = ProbeColourMap.GetSampleColor(sample, ProbeKind.Jitter, HttpsColorMetric.Total, 1000, 1000);

        Assert.Equal(Color.FromRgb(0, 40, 0), colour);
    }

    [Fact]
    public void FailedHttpsSample_KeepsTheTimingsItMeasured()
    {
        var measurement = new ProbeMeasurement(
            false,
            TotalMilliseconds: 640,
            DnsMilliseconds: 10,
            ConnectMilliseconds: 20,
            TlsMilliseconds: 30,
            FirstByteMilliseconds: 40,
            Error: "The HTTPS request timed out after 1000 ms.");

        var sample = ProbeSampleFactory.Create(ProbeKind.Https, measurement, Now);

        Assert.False(sample.IsSuccess);
        Assert.Null(sample.LatencyMilliseconds);
        Assert.Equal(10, sample.DnsMilliseconds);
        Assert.Equal(20, sample.ConnectMilliseconds);
        Assert.Equal(30, sample.TlsMilliseconds);
        Assert.Equal(40, sample.FirstByteMilliseconds);
    }
}
