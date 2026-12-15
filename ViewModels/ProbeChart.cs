using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;
using System.Windows.Media;
using VisualPing.Models;
using VisualPing.Services;

namespace VisualPing.ViewModels;

public sealed partial class ProbeChart : ObservableObject, IDisposable
{
    public IProbeMonitorService Monitor { get; }

    public IProbeHistory History => Monitor.History;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPingProbe))]
    [NotifyPropertyChangedFor(nameof(IsTcpProbe))]
    [NotifyPropertyChangedFor(nameof(IsHttpsProbe))]
    [NotifyPropertyChangedFor(nameof(IsDnsProbe))]
    [NotifyPropertyChangedFor(nameof(IsJitterProbe))]
    private ProbeKind _selectedProbe = ProbeKind.Ping;

    [ObservableProperty] private string _address = "127.0.0.1";
    [ObservableProperty] private string _tcpHost = "127.0.0.1";
    [ObservableProperty] private int _tcpPort = 80;
    [ObservableProperty] private string _httpsUrl = "https://example.com/";
    [ObservableProperty] private string _dnsHost = "example.com";
    [ObservableProperty] private string _dnsServer = string.Empty;
    [ObservableProperty] private string _jitterHost = "127.0.0.1";
    [ObservableProperty] private int _jitterPort = 5060;

    [ObservableProperty] private string _name = string.Empty;

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Target : Name;

    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(DisplayName));
    partial void OnTargetChanged(string value) => OnPropertyChanged(nameof(DisplayName));

    [ObservableProperty] private string _target = string.Empty;

    [ObservableProperty] private long _historyVersion;

    [ObservableProperty] private string _historyCapacityText = "50000";

    [ObservableProperty] private string _settingsStatus = string.Empty;

    [ObservableProperty] private bool _hasSettingsError;

    [ObservableProperty] private string _sampleSummary = string.Empty;

    [ObservableProperty] private string _successCountText = "0";
    [ObservableProperty] private string _failedCountText = "0";
    [ObservableProperty] private string _successPercent = "--";
    [ObservableProperty] private string _lossPercent = "0.0%";
    [ObservableProperty] private string _averageLatencyText = "-- ms";
    [ObservableProperty] private string _latestLatencyText = "-- ms";
    [ObservableProperty] private string _minLatencyText = "-- ms";
    [ObservableProperty] private string _maxLatencyText = "-- ms";
    [ObservableProperty] private string _durationText = "00:00";
    [ObservableProperty] private string _lastDnsText = "-- ms";
    [ObservableProperty] private string _lastConnectText = "-- ms";
    [ObservableProperty] private string _lastTlsText = "-- ms";
    [ObservableProperty] private string _lastFirstByteText = "-- ms";
    [ObservableProperty] private string _lastAddressCountText = "--";

    [ObservableProperty] private string _statusMessage = "Ready";

    [ObservableProperty] private bool _hasError;

    [ObservableProperty] private bool _isRemovable = true;

    [ObservableProperty] private Brush _lastPingBrush = Brushes.Gray;

    [ObservableProperty] private bool _showHttpsPhases;

    [ObservableProperty] private bool _isRunning;

    /// <summary>State changes (up/down) of this node, newest first.</summary>
    public ObservableCollection<NodeStateChange> StateHistory { get; } = new();

    private bool _disposed;

    public ProbeChart(IProbeMonitorService monitor, string target, ProbeKind probeKind = ProbeKind.Ping)
    {
        Monitor = monitor ?? throw new ArgumentNullException(nameof(monitor));
        _target = target ?? string.Empty;
        _selectedProbe = probeKind;
        _historyCapacityText = monitor.History.Capacity.ToString();
        RefreshTarget();
        RefreshStatistics();
    }

    public void RecordState(ProbeSample sample)
    {
        var isUp = sample.IsSuccess;
        if (StateHistory.Count > 0 && StateHistory[0].IsUp == isUp)
            return;

        StateHistory.Insert(0, new NodeStateChange(sample.Timestamp, isUp));
    }

    public void ClearStateHistory() => StateHistory.Clear();

    public void RefreshStatistics()
    {
        var stats = History.GetStatistics();
        SampleSummary = $"{stats.Count:N0} / {stats.Capacity:N0} samples in memory";
        SuccessCountText = stats.SuccessfulCount.ToString("N0");
        FailedCountText = stats.FailedCount.ToString("N0");
        SuccessPercent = stats.Count > 0 ? $"{stats.SuccessfulCount * 100.0 / stats.Count:F1}%" : "--";
        LossPercent = stats.Count > 0 ? $"{stats.PacketLossPercent:F1}%" : "0.0%";
        AverageLatencyText = stats.SuccessfulCount > 0 ? $"{stats.AverageLatency:F1} ms" : "-- ms";
        DurationText = stats.Duration.TotalHours >= 1
            ? stats.Duration.ToString(@"hh\:mm\:ss")
            : stats.Duration.ToString(@"mm\:ss");

        var latest = History.GetLatest(1);
        var latestSample = latest.Length > 0 ? latest[0] : null;
        if (latestSample is null)
        {
            LatestLatencyText = "-- ms";
            LastDnsText = "-- ms";
            LastConnectText = "-- ms";
            LastTlsText = "-- ms";
            LastFirstByteText = "-- ms";
            LastAddressCountText = "--";
        }
        else
        {
            LatestLatencyText = latestSample.IsSuccess && latestSample.LatencyMilliseconds.HasValue
                ? $"{latestSample.LatencyMilliseconds.Value:F1} ms"
                : latestSample.IsSuccess ? "-- ms" : "Failed";
            LastDnsText = latestSample.DnsMilliseconds.HasValue ? $"{latestSample.DnsMilliseconds.Value:F1} ms" : "-- ms";
            LastConnectText = latestSample.ConnectMilliseconds.HasValue ? $"{latestSample.ConnectMilliseconds.Value:F1} ms" : "-- ms";
            LastTlsText = latestSample.TlsMilliseconds.HasValue ? $"{latestSample.TlsMilliseconds.Value:F1} ms" : "-- ms";
            LastFirstByteText = latestSample.FirstByteMilliseconds.HasValue ? $"{latestSample.FirstByteMilliseconds.Value:F1} ms" : "-- ms";
            LastAddressCountText = latestSample.AddressCount.HasValue ? latestSample.AddressCount.Value.ToString("N0") : "--";
        }

        LastPingBrush = latestSample is null
            ? Brushes.Gray
            : latestSample.IsSuccess
                ? Brushes.LimeGreen
                : Brushes.IndianRed;

        double? min = null;
        double? max = null;
        foreach (var sample in History)
        {
            if (sample.IsSuccess && sample.LatencyMilliseconds.HasValue)
            {
                var value = sample.LatencyMilliseconds.Value;
                if (min is null || value < min) min = value;
                if (max is null || value > max) max = value;
            }
        }
        MinLatencyText = min.HasValue ? $"{min.Value:F1} ms" : "-- ms";
        MaxLatencyText = max.HasValue ? $"{max.Value:F1} ms" : "-- ms";
    }

    [RelayCommand]
    private void ApplyHistoryCapacity(string? text)
    {
        if (!int.TryParse(text?.Trim(), out var capacity) || capacity is < 100 or > 50000)
        {
            SettingsStatus = "Memory capacity must be between 100 and 50,000.";
            HasSettingsError = true;
            return;
        }

        Monitor.History.Resize(capacity);
        HistoryCapacityText = capacity.ToString();
        HistoryVersion++;
        SettingsStatus = "Memory capacity updated.";
        HasSettingsError = false;
    }

    partial void OnHistoryVersionChanged(long value) => RefreshStatistics();

    public void RefreshTarget() => Target = BuildRequest(1000, 1000).Describe();

    partial void OnSelectedProbeChanged(ProbeKind value) => RefreshTarget();
    partial void OnAddressChanged(string value) => RefreshTarget();
    partial void OnTcpHostChanged(string value) => RefreshTarget();
    partial void OnTcpPortChanged(int value) => RefreshTarget();
    partial void OnHttpsUrlChanged(string value) => RefreshTarget();
    partial void OnDnsHostChanged(string value) => RefreshTarget();
    partial void OnDnsServerChanged(string value) => RefreshTarget();
    partial void OnJitterHostChanged(string value) => RefreshTarget();
    partial void OnJitterPortChanged(int value) => RefreshTarget();

    public bool IsDisposed => _disposed;

    public bool IsPingProbe => SelectedProbe == ProbeKind.Ping;
    public bool IsTcpProbe => SelectedProbe == ProbeKind.Tcp;
    public bool IsHttpsProbe => SelectedProbe == ProbeKind.Https;
    public bool IsDnsProbe => SelectedProbe == ProbeKind.Dns;
    public bool IsJitterProbe => SelectedProbe == ProbeKind.Jitter;

    public ProbeRequest BuildRequest(int timeoutMilliseconds, int intervalMilliseconds) => new()
    {
        Kind = SelectedProbe,
        Host = SelectedProbe switch
        {
            ProbeKind.Tcp => TcpHost,
            ProbeKind.Dns => DnsHost,
            ProbeKind.Jitter => JitterHost,
            _ => Address
        },
        Port = SelectedProbe switch
        {
            ProbeKind.Tcp => TcpPort,
            ProbeKind.Jitter => JitterPort,
            _ => 0
        },
        Url = HttpsUrl,
        DnsServer = string.IsNullOrWhiteSpace(DnsServer) ? null : DnsServer,
        TimeoutMilliseconds = timeoutMilliseconds,
        IntervalMilliseconds = intervalMilliseconds
    };

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Monitor.Dispose();
    }
}