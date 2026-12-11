using System.Diagnostics;
using Microsoft.Extensions.Logging;
using VisualPing.Models;

namespace VisualPing.Services;

public sealed class ProbeMonitorService(IProbeHistory history, IProbeTransport transport, ILogger<ProbeMonitorService> logger)
    : IProbeMonitorService
{
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private CancellationTokenSource? _cancellation;
    private Task _runTask = Task.CompletedTask;
    private int _timeoutMilliseconds = 1000;
    private int _intervalMilliseconds = 1000;
    private bool _disposed;

    public IProbeHistory History { get; } = history ?? throw new ArgumentNullException(nameof(history));
    public bool IsRunning { get; private set; }
    public ProbeKind CurrentKind { get; private set; } = ProbeKind.Ping;

    public event EventHandler<ProbeSample>? SampleReceived;
    public event EventHandler? StateChanged;

    public async Task StartAsync(ProbeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!ProbeRequest.TryValidate(request, out var error))
            throw new ArgumentException(error, nameof(request));

        await _lifecycleLock.WaitAsync().ConfigureAwait(false);

        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (IsRunning)
                return;

            UpdateTiming(request.TimeoutMilliseconds, request.IntervalMilliseconds);

            var cancellation = new CancellationTokenSource();
            _cancellation = cancellation;
            CurrentKind = request.Kind;
            SetRunning(true);
            _runTask = RunAsync(request, cancellation.Token);
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    public async Task StopAsync()
    {
        await _lifecycleLock.WaitAsync().ConfigureAwait(false);

        try
        {
            var cancellation = _cancellation;
            _cancellation = null;
            cancellation?.Cancel();

            if (!_runTask.IsCompleted)
                await _runTask.ConfigureAwait(false);

            _runTask = Task.CompletedTask;
            cancellation?.Dispose();
            SetRunning(false);
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    public void UpdateTiming(int timeoutMilliseconds, int intervalMilliseconds)
    {
        if (timeoutMilliseconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(timeoutMilliseconds));
        if (intervalMilliseconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(intervalMilliseconds));

        Volatile.Write(ref _timeoutMilliseconds, timeoutMilliseconds);
        Volatile.Write(ref _intervalMilliseconds, intervalMilliseconds);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        StopAsync().GetAwaiter().GetResult();
        _lifecycleLock.Dispose();
    }

    private async Task RunAsync(ProbeRequest request, CancellationToken cancellationToken)
    {
        DateTimeOffset? lastSuccess = null;

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var startedAt = Stopwatch.GetTimestamp();
                var tickRequest = request with
                {
                    TimeoutMilliseconds = Volatile.Read(ref _timeoutMilliseconds),
                    IntervalMilliseconds = Volatile.Read(ref _intervalMilliseconds)
                };

                ProbeSample sample;

                try
                {
                    var measurement = await MeasureAsync(tickRequest, cancellationToken).ConfigureAwait(false);
                    var now = DateTimeOffset.UtcNow;
                    double? gap = null;

                    if (measurement.Success && tickRequest.Kind == ProbeKind.Jitter)
                    {
                        gap = ProbeTimings.Gap(lastSuccess, now) ?? 0;
                        lastSuccess = now;
                    }

                    sample = ProbeSampleFactory.Create(tickRequest.Kind, measurement, now, gap);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception)
                {
                    logger.LogWarning(exception, "Probe request to {Target} failed.", tickRequest.Describe());
                    sample = ProbeSampleFactory.Create(
                        tickRequest.Kind,
                        ProbeMeasurement.Failed(exception.Message),
                        DateTimeOffset.UtcNow);
                }

                History.Add(sample);
                SampleReceived?.Invoke(this, sample);

                var elapsedMilliseconds = Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
                var delayMilliseconds = Math.Max(0, Volatile.Read(ref _intervalMilliseconds) - elapsedMilliseconds);

                if (delayMilliseconds > 0)
                    await Task.Delay(TimeSpan.FromMilliseconds(delayMilliseconds), cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Probe monitoring stopped unexpectedly.");
        }
        finally
        {
            SetRunning(false);
        }
    }

    private Task<ProbeMeasurement> MeasureAsync(ProbeRequest request, CancellationToken cancellationToken) => request.Kind switch
    {
        ProbeKind.Ping => transport.PingAsync(request.Host, request.TimeoutMilliseconds, cancellationToken),
        ProbeKind.Tcp => transport.TcpConnectAsync(request.Host, request.Port, request.TimeoutMilliseconds, cancellationToken),
        ProbeKind.Https => transport.HttpsAsync(request.Url, request.TimeoutMilliseconds, cancellationToken),
        ProbeKind.Dns => transport.DnsAsync(request.Host, request.DnsServer, request.TimeoutMilliseconds, cancellationToken),
        ProbeKind.Jitter => transport.JitterAsync(request.Host, request.Port, request.TimeoutMilliseconds, cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(request))
    };

    private void SetRunning(bool isRunning)
    {
        if (IsRunning == isRunning)
            return;

        IsRunning = isRunning;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
