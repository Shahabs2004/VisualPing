using VisualPing.Models;

namespace VisualPing.Services;

public interface IProbeMonitorService : IDisposable
{
    IProbeHistory History { get; }
    bool IsRunning { get; }
    ProbeKind CurrentKind { get; }
    event EventHandler<ProbeSample>? SampleReceived;
    event EventHandler? StateChanged;
    Task StartAsync(ProbeRequest request);
    Task StopAsync();
    void UpdateTiming(int timeoutMilliseconds, int intervalMilliseconds);
}
