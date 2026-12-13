using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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

    [ObservableProperty] private string _statusMessage = "Ready";

    [ObservableProperty] private bool _hasError;

    [ObservableProperty] private bool _isRemovable = true;

    [ObservableProperty] private bool _showHttpsPhases;

    [ObservableProperty] private bool _isRunning;

    private bool _disposed;

    public ProbeChart(IProbeMonitorService monitor, string target, ProbeKind probeKind = ProbeKind.Ping)
    {
        Monitor = monitor ?? throw new ArgumentNullException(nameof(monitor));
        _target = target ?? string.Empty;
        _selectedProbe = probeKind;
        _historyCapacityText = monitor.History.Capacity.ToString();
        RefreshTarget();
        RefreshSampleSummary();
    }

    public void RefreshSampleSummary() => SampleSummary = $"{History.Count:N0} / {History.Capacity:N0} samples in memory";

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

    partial void OnHistoryVersionChanged(long value) => RefreshSampleSummary();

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