using Microsoft.Extensions.Logging.Abstractions;
using VisualPing.Models;
using VisualPing.Services;

namespace VisualPing.Tests;

public sealed class ProbeMonitorServiceTests
{
    private static ProbeRequest TcpRequest(int interval = 20) => new()
    {
        Kind = ProbeKind.Tcp,
        Host = "127.0.0.1",
        Port = 80,
        IntervalMilliseconds = interval,
        TimeoutMilliseconds = 100
    };

    [Fact]
    public async Task StartAsync_AddsSamplesToHistory()
    {
        using var history = new TestHistory();
        using var transport = new FakeTransport();
        using var monitor = CreateMonitor(history.History, transport);

        await monitor.StartAsync(TcpRequest());
        await WaitForAsync(() => history.History.Count >= 2);
        await monitor.StopAsync();

        var latest = history.History.GetLatest(10);

        Assert.True(latest.Length >= 2);
        Assert.All(latest, sample =>
        {
            Assert.Equal(ProbeKind.Tcp, sample.Kind);
            Assert.True(sample.IsSuccess);
            Assert.Equal(5, sample.LatencyMilliseconds);
        });
    }

    [Fact]
    public async Task Run_KeepsGoingAfterAFailedProbe()
    {
        using var history = new TestHistory();
        using var transport = new FakeTransport
        {
            Next = () => Interlocked.Increment(ref _calls) <= 2
                ? ProbeMeasurement.Failed("refused")
                : new ProbeMeasurement(true, 7)
        };
        using var monitor = CreateMonitor(history.History, transport);

        await monitor.StartAsync(TcpRequest());
        await WaitForAsync(() => history.History.Count >= 4);
        await monitor.StopAsync();

        var samples = history.History.GetLatest(10);

        Assert.Contains(samples, sample => !sample.IsSuccess);
        Assert.Contains(samples, sample => sample.IsSuccess);
    }

    [Fact]
    public async Task StopAsync_CancelsAProbeInFlight()
    {
        using var history = new TestHistory();
        using var transport = new FakeTransport { NextAsync = cancellationToken => WaitUntilCancelledAsync(cancellationToken) };
        using var monitor = CreateMonitor(history.History, transport);

        await monitor.StartAsync(TcpRequest());
        await WaitForAsync(() => monitor.IsRunning);

        var stopTask = monitor.StopAsync();
        var completed = await Task.WhenAny(stopTask, Task.Delay(5000));

        Assert.Same(stopTask, completed);
        await stopTask;
        Assert.False(monitor.IsRunning);
    }

    [Fact]
    public async Task StartAsync_RejectsAnInvalidRequest()
    {
        using var history = new TestHistory();
        using var transport = new FakeTransport();
        using var monitor = CreateMonitor(history.History, transport);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            monitor.StartAsync(new ProbeRequest { Kind = ProbeKind.Tcp, Host = "127.0.0.1", Port = 0 }));
    }

    [Fact]
    public async Task Jitter_UsesTheGapBetweenSuccessfulSends()
    {
        using var history = new TestHistory();
        using var transport = new FakeTransport { Next = () => new ProbeMeasurement(true, 0.2) };
        using var monitor = CreateMonitor(history.History, transport);

        await monitor.StartAsync(new ProbeRequest
        {
            Kind = ProbeKind.Jitter,
            Host = "127.0.0.1",
            Port = 5060,
            IntervalMilliseconds = 60,
            TimeoutMilliseconds = 100
        });

        await WaitForAsync(() => history.History.Count >= 2);
        await monitor.StopAsync();

        var samples = history.History.GetLatest(10);

        Assert.True(samples.Length >= 2);
        Assert.NotNull(samples[1].LatencyMilliseconds);
        Assert.True(samples[1].LatencyMilliseconds >= 20);
    }

    [Fact]
    public async Task Jitter_FirstSampleHasNoGap()
    {
        using var history = new TestHistory();
        using var transport = new FakeTransport { Next = () => new ProbeMeasurement(true, 0.2) };
        using var monitor = CreateMonitor(history.History, transport);

        await monitor.StartAsync(new ProbeRequest
        {
            Kind = ProbeKind.Jitter,
            Host = "127.0.0.1",
            Port = 5060,
            IntervalMilliseconds = 60,
            TimeoutMilliseconds = 100
        });

        await WaitForAsync(() => history.History.Count >= 2);
        await monitor.StopAsync();

        var samples = history.History.GetLatest(10);

        Assert.Null(samples[0].LatencyMilliseconds);
        Assert.NotNull(samples[1].LatencyMilliseconds);
    }

    private static ProbeMonitorService CreateMonitor(IProbeHistory history, IProbeTransport transport)
        => new(history, transport, NullLogger<ProbeMonitorService>.Instance);

    private static async Task<ProbeMeasurement> WaitUntilCancelledAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return new ProbeMeasurement(true, 1);
    }

    private static async Task WaitForAsync(Func<bool> condition, int timeoutMilliseconds = 5000)
    {
        var startedAt = Environment.TickCount64;

        while (!condition())
        {
            if (Environment.TickCount64 - startedAt > timeoutMilliseconds)
                throw new TimeoutException("The condition was not reached in time.");

            await Task.Delay(10);
        }
    }

    private int _calls;

    private sealed class TestHistory : IDisposable
    {
        public ProbeHistory History { get; } = new(100);
        public void Dispose() => History.Clear();
    }

    private sealed class FakeTransport : IProbeTransport, IDisposable
    {
        public Func<ProbeMeasurement> Next { get; set; } = () => new ProbeMeasurement(true, 5);
        public Func<CancellationToken, Task<ProbeMeasurement>>? NextAsync { get; set; }

        public Task<ProbeMeasurement> PingAsync(string host, int timeoutMilliseconds, CancellationToken cancellationToken)
            => SendAsync(cancellationToken);

        public Task<ProbeMeasurement> TcpConnectAsync(string host, int port, int timeoutMilliseconds, CancellationToken cancellationToken)
            => SendAsync(cancellationToken);

        public Task<ProbeMeasurement> HttpsAsync(string url, int timeoutMilliseconds, CancellationToken cancellationToken)
            => SendAsync(cancellationToken);

        public Task<ProbeMeasurement> DnsAsync(string host, string? server, int timeoutMilliseconds, CancellationToken cancellationToken)
            => SendAsync(cancellationToken);

        public Task<ProbeMeasurement> JitterAsync(string host, int port, int timeoutMilliseconds, CancellationToken cancellationToken)
            => SendAsync(cancellationToken);

        public void Dispose()
        {
        }

        private Task<ProbeMeasurement> SendAsync(CancellationToken cancellationToken)
            => NextAsync?.Invoke(cancellationToken) ?? Task.FromResult(Next());
    }
}
