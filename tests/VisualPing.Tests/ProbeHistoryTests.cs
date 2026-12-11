using System.Net.NetworkInformation;
using VisualPing.Models;

namespace VisualPing.Tests;

public sealed class ProbeHistoryTests
{
    private static ProbeSample Success(ProbeKind kind, double latency, DateTimeOffset timestamp)
        => new(kind, timestamp, true, latency);

    private static ProbeSample Failure(ProbeKind kind, DateTimeOffset timestamp)
        => new(kind, timestamp, false, null, "failed", PingStatus: IPStatus.TimedOut);

    [Fact]
    public void Add_KeepsSamplesInOrder()
    {
        var history = new ProbeHistory(10);
        var now = DateTimeOffset.UtcNow;

        history.Add(Success(ProbeKind.Ping, 10, now));
        history.Add(Success(ProbeKind.Ping, 20, now.AddMilliseconds(1)));

        var latest = history.GetLatest(10);

        Assert.Equal(2, latest.Length);
        Assert.Equal(10, latest[0].LatencyMilliseconds);
        Assert.Equal(20, latest[1].LatencyMilliseconds);
    }

    [Fact]
    public void Add_OverwritesOldestSampleAtCapacity()
    {
        var history = new ProbeHistory(3);
        var now = DateTimeOffset.UtcNow;

        for (var i = 0; i < 5; i++)
            history.Add(Success(ProbeKind.Tcp, i, now.AddMilliseconds(i)));

        var latest = history.GetLatest(10);

        Assert.Equal(3, latest.Length);
        Assert.Equal(2, latest[0].LatencyMilliseconds);
        Assert.Equal(4, latest[2].LatencyMilliseconds);
    }

    [Fact]
    public void Resize_KeepsNewestSamples()
    {
        var history = new ProbeHistory(5);
        var now = DateTimeOffset.UtcNow;

        for (var i = 0; i < 5; i++)
            history.Add(Success(ProbeKind.Dns, i, now.AddMilliseconds(i)));

        history.Resize(2);

        var latest = history.GetLatest(10);

        Assert.Equal(2, history.Capacity);
        Assert.Equal(2, latest.Length);
        Assert.Equal(3, latest[0].LatencyMilliseconds);
        Assert.Equal(4, latest[1].LatencyMilliseconds);
    }

    [Fact]
    public void GetStatistics_AveragesOnlySuccessfulSamples()
    {
        var history = new ProbeHistory(10);
        var now = DateTimeOffset.UtcNow;

        history.Add(Success(ProbeKind.Https, 100, now));
        history.Add(Success(ProbeKind.Https, 200, now.AddMilliseconds(100)));
        history.Add(Failure(ProbeKind.Https, now.AddMilliseconds(200)));

        var statistics = history.GetStatistics();

        Assert.Equal(3, statistics.Count);
        Assert.Equal(2, statistics.SuccessfulCount);
        Assert.Equal(150, statistics.AverageLatency, 3);
        Assert.Equal(100.0 / 3, statistics.PacketLossPercent, 3);
        Assert.Equal(TimeSpan.FromMilliseconds(200), statistics.Duration);
    }

    [Fact]
    public void GetStatistics_CountsSuccessWithoutLatencyButDoesNotAverageIt()
    {
        var history = new ProbeHistory(10);
        var now = DateTimeOffset.UtcNow;

        history.Add(new ProbeSample(ProbeKind.Jitter, now, true, null));
        history.Add(Success(ProbeKind.Jitter, 40, now.AddMilliseconds(1000)));

        var statistics = history.GetStatistics();

        Assert.Equal(2, statistics.SuccessfulCount);
        Assert.Equal(40, statistics.AverageLatency, 3);
    }

    [Fact]
    public void Clear_RemovesEverySample()
    {
        var history = new ProbeHistory(10);
        history.Add(Success(ProbeKind.Ping, 10, DateTimeOffset.UtcNow));

        history.Clear();

        Assert.Empty(history);
        Assert.Empty(history.GetLatest(10));
        Assert.Equal(0, history.GetStatistics().Count);
    }

    [Fact]
    public void Add_RejectsNullSample()
    {
        var history = new ProbeHistory(10);

        Assert.Throws<ArgumentNullException>(() => history.Add(null!));
    }
}
