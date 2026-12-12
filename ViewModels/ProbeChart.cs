using CommunityToolkit.Mvvm.ComponentModel;
using VisualPing.Models;
using VisualPing.Services;

namespace VisualPing.ViewModels;

public sealed partial class ProbeChart : ObservableObject, IDisposable
{
    public IProbeMonitorService Monitor { get; }

    public IProbeHistory History => Monitor.History;

    [ObservableProperty] private string _target;

    [ObservableProperty] private long _historyVersion;

    [ObservableProperty] private bool _isRemovable = true;

    private bool _disposed;

    public ProbeChart(IProbeMonitorService monitor, string target)
    {
        Monitor = monitor ?? throw new ArgumentNullException(nameof(monitor));
        _target = target ?? string.Empty;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Monitor.Dispose();
    }
}
