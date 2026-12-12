using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;
using System.IO;
using System.Net.NetworkInformation;
using System.Windows.Media;
using Microsoft.Extensions.Logging;
using VisualPing.Controls;
using VisualPing.Models;
using VisualPing.Services;

namespace VisualPing.ViewModels;

public sealed record LegendItem(string Label, Brush Swatch, bool ShowSwatch = true);

public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    public static IReadOnlyList<int> Intervals { get; } = new[] { 200, 500, 1000, 2000, 5000, 10000 };
    public static IReadOnlyList<int> Timeouts { get; } = new[] { 25, 50, 100, 200, 500, 1000, 2000, 5000 };
    public static IReadOnlyList<int> PixelSizes { get; } = new[] { 3, 4, 6, 8, 12 };
    public static IReadOnlyList<ProbeKind> Probes { get; } = Enum.GetValues<ProbeKind>();
    public static IReadOnlyList<HttpsColorMetric> HttpsMetrics { get; } = Enum.GetValues<HttpsColorMetric>();
    public static IReadOnlyList<ColourScale> ColourScales { get; } = Enum.GetValues<ColourScale>();

        private readonly IProbeMonitorService _probeMonitor;
    private readonly IProbeTransport _transport;
    private readonly ISettingsService _settingsService;
    private readonly IApplicationService _applicationService;
    private readonly IUiDispatcher _dispatcher;
        private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<MainWindowViewModel> _logger;
    private bool _disposed;

    public ObservableCollection<ProbeChart> Charts { get; } = new();

    [ObservableProperty] private string _address = "127.0.0.1";
    [ObservableProperty] private int _intervalMilliseconds = 1000;
    [ObservableProperty] private int _timeoutMilliseconds = 1000;
    [ObservableProperty] private bool _autoStart;
    [ObservableProperty] private bool _showGrid = true;
    [ObservableProperty] private int _pixelSize = 4;
    [ObservableProperty] private int _latencyThresholdMilliseconds;
    [ObservableProperty] private bool _alwaysOnTop;
    [ObservableProperty] private bool _isPureDisplay;
    [ObservableProperty] private int _historyCapacity = 50000;
    [ObservableProperty] private string _historyCapacityText = "50000";
    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private string _probeButtonText = "Start";
    [ObservableProperty] private string _currentValue = "-- ms";
    [ObservableProperty] private string _averageValue = "-- ms";
    [ObservableProperty] private string _packetLoss = "0%";
    [ObservableProperty] private string _duration = "00:00";
    [ObservableProperty] private string _sampleCount = "--";
    [ObservableProperty] private string _historySummary = string.Empty;
    [ObservableProperty] private long _historyVersion;
    [ObservableProperty] private string _statusMessage = "Ready";
    [ObservableProperty] private bool _hasStatusError;
    [ObservableProperty] private string _connectTime = "-- ms";
    [ObservableProperty] private string _dnsTime = "-- ms";
    [ObservableProperty] private string _tlsTime = "-- ms";
    [ObservableProperty] private string _firstByteTime = "-- ms";
    [ObservableProperty] private string _addressCountText = "--";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPingProbe))]
    [NotifyPropertyChangedFor(nameof(IsTcpProbe))]
    [NotifyPropertyChangedFor(nameof(IsHttpsProbe))]
    [NotifyPropertyChangedFor(nameof(IsDnsProbe))]
    [NotifyPropertyChangedFor(nameof(IsJitterProbe))]
    [NotifyPropertyChangedFor(nameof(CurrentLabel))]
    [NotifyPropertyChangedFor(nameof(AverageLabel))]
    [NotifyPropertyChangedFor(nameof(CountLabel))]
    [NotifyPropertyChangedFor(nameof(LossLabel))]
    private ProbeKind _selectedProbe = ProbeKind.Ping;

    [ObservableProperty] private HttpsColorMetric _selectedHttpsMetric = HttpsColorMetric.Total;
    [ObservableProperty] private ColourScale _selectedColourScale = ColourScale.Default;
    [ObservableProperty] private bool _showHttpsPhases;
    [ObservableProperty] private string _tcpHost = "127.0.0.1";
    [ObservableProperty] private int _tcpPort = 80;
    [ObservableProperty] private string _httpsUrl = "https://example.com/";
    [ObservableProperty] private string _dnsHost = "example.com";
    [ObservableProperty] private string _dnsServer = string.Empty;
    [ObservableProperty] private string _jitterHost = "127.0.0.1";
    [ObservableProperty] private int _jitterPort = 5060;

    public MainWindowViewModel(
        IProbeMonitorService probeMonitor,
        IProbeTransport transport,
        ILoggerFactory loggerFactory,
        ISettingsService settingsService,
        IApplicationService applicationService,
        IUiDispatcher dispatcher,
        ILogger<MainWindowViewModel> logger)
    {
        _probeMonitor = probeMonitor ?? throw new ArgumentNullException(nameof(probeMonitor));
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _applicationService = applicationService ?? throw new ArgumentNullException(nameof(applicationService));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        var primaryChart = new ProbeChart(_probeMonitor, Address) { IsRemovable = false };
        Charts.Add(primaryChart);
        _probeMonitor.SampleReceived += OnSampleReceived;
        _probeMonitor.StateChanged += OnStateChanged;
        UpdateLegend();
        UpdateStatistics();
    }

    public IProbeHistory History => _probeMonitor.History;

    public ObservableCollection<LegendItem> LegendItems { get; } = new();

    public bool IsPingProbe => SelectedProbe == ProbeKind.Ping;
    public bool IsTcpProbe => SelectedProbe == ProbeKind.Tcp;
    public bool IsHttpsProbe => SelectedProbe == ProbeKind.Https;
    public bool IsDnsProbe => SelectedProbe == ProbeKind.Dns;
    public bool IsJitterProbe => SelectedProbe == ProbeKind.Jitter;

    public string CurrentLabel => SelectedProbe switch
    {
        ProbeKind.Ping => "Current Ping",
        ProbeKind.Tcp => "Connect Time",
        ProbeKind.Https => "Total Time",
        ProbeKind.Dns => "Query Time",
        ProbeKind.Jitter => "Gap",
        _ => "Current"
    };

    public string AverageLabel => SelectedProbe switch
    {
        ProbeKind.Ping => "Average Ping",
        ProbeKind.Jitter => "Average Gap",
        _ => "Average Time"
    };

    public string CountLabel => SelectedProbe == ProbeKind.Ping ? "Ping Count" : "Samples";

    public string LossLabel => SelectedProbe is ProbeKind.Ping or ProbeKind.Jitter ? "Packet Loss" : "Failures";

    public Task InitializeAsync() => AutoStart ? ToggleProbeAsync() : Task.CompletedTask;

    partial void OnIntervalMillisecondsChanged(int value)
    {
        if (value > 0 && TimeoutMilliseconds > 0)
        {
            _probeMonitor.UpdateTiming(TimeoutMilliseconds, value);
            foreach (var chart in Charts.Skip(1))
                chart.Monitor.UpdateTiming(TimeoutMilliseconds, value);
        }

        foreach (var chart in Charts)
            chart.HistoryVersion++;
        UpdateLegend();
    }

    partial void OnTimeoutMillisecondsChanged(int value)
    {
        if (value > 0 && IntervalMilliseconds > 0)
        {
            _probeMonitor.UpdateTiming(value, IntervalMilliseconds);
            foreach (var chart in Charts.Skip(1))
                chart.Monitor.UpdateTiming(value, IntervalMilliseconds);
        }
    }

    partial void OnSelectedProbeChanged(ProbeKind value)
    {
        UpdateLegend();
        UpdateExtraStatistics();
        UpdateStatistics();

        if (_probeMonitor.IsRunning)
        {
            _ = StopForProbeChangeAsync();
        }
        else
        {
            foreach (var chart in Charts)
                chart.Monitor.History.Clear();
            foreach (var chart in Charts)
                chart.HistoryVersion++;
            CurrentValue = "-- ms";
            ConnectTime = "-- ms";
            DnsTime = "-- ms";
            TlsTime = "-- ms";
            FirstByteTime = "-- ms";
            AddressCountText = "--";
            StatusMessage = "Ready";
            HasStatusError = false;
            HistoryVersion++;
            UpdateStatistics();
        }
    }

    partial void OnSelectedHttpsMetricChanged(HttpsColorMetric value)
    {
        foreach (var chart in Charts)
            chart.HistoryVersion++;
        UpdateLegend();
    }

    partial void OnSelectedColourScaleChanged(ColourScale value)
    {
        foreach (var chart in Charts)
            chart.HistoryVersion++;
        UpdateLegend();
    }

    partial void OnShowHttpsPhasesChanged(bool value)
    {
        foreach (var chart in Charts)
            chart.HistoryVersion++;
    }

    partial void OnPixelSizeChanged(int value)
    {
        foreach (var chart in Charts)
            chart.HistoryVersion++;
    }

    [RelayCommand]
    private void TogglePureDisplay() => IsPureDisplay = !IsPureDisplay;

    [RelayCommand]
    private async Task ToggleProbeAsync()
    {
        if (_probeMonitor.IsRunning)
        {
            await StopAsync();
            return;
        }

        var request = BuildRequest();

        if (!ProbeRequest.TryValidate(request, out var error))
        {
            StatusMessage = error;
            HasStatusError = true;
            return;
        }

        if (!Intervals.Contains(IntervalMilliseconds) || !Timeouts.Contains(TimeoutMilliseconds))
        {
            StatusMessage = "Select a valid interval and timeout.";
            HasStatusError = true;
            return;
        }

        try
        {
            await _probeMonitor.StartAsync(request);
            Charts[0].Target = request.Describe();
            foreach (var chart in Charts.Skip(1))
            {
                var extraRequest = BuildExtraRequest(chart.Target);
                if (ProbeRequest.TryValidate(extraRequest, out _))
                    await chart.Monitor.StartAsync(extraRequest);
            }
            StatusMessage = $"Probing {request.Describe()}";
            HasStatusError = false;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Unable to change probe monitoring state.");
            StatusMessage = "Probe monitoring could not be started or stopped.";
            HasStatusError = true;
        }
    }

    [RelayCommand]
    private void ApplyHistoryCapacity(string? text)
    {
        if (!int.TryParse(text?.Trim(), out var capacity) || capacity is < 100 or > 50000)
        {
            StatusMessage = "History capacity must be between 100 and 50,000.";
            HasStatusError = true;
            return;
        }

        ResizeHistory(capacity);
        StatusMessage = $"History capacity set to {capacity:N0} samples.";
        HasStatusError = false;
    }

    [RelayCommand]
    private async Task ExportHistoryAsync()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
            FileName = "visualping-history.csv"
        };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            await using var writer = new StreamWriter(dialog.FileName);
            await writer.WriteLineAsync("Timestamp,Kind,Success,LatencyMs,DnsMs,ConnectMs,TlsMs,FirstByteMs,AddressCount,StatusCode,Error");

            foreach (var sample in _probeMonitor.History)
            {
                await writer.WriteLineAsync(string.Join(",", new[]
                {
                    sample.Timestamp.ToString("o"),
                    sample.Kind.ToString(),
                    sample.IsSuccess.ToString(),
                    FormatCsv(sample.LatencyMilliseconds),
                    FormatCsv(sample.DnsMilliseconds),
                    FormatCsv(sample.ConnectMilliseconds),
                    FormatCsv(sample.TlsMilliseconds),
                    FormatCsv(sample.FirstByteMilliseconds),
                    sample.AddressCount?.ToString() ?? string.Empty,
                    sample.StatusCode?.ToString() ?? string.Empty,
                    CsvEscape(sample.Error)
                }));
            }

            StatusMessage = $"Exported {_probeMonitor.History.Count} samples to {dialog.FileName}.";
            HasStatusError = false;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Unable to export history.");
            StatusMessage = "History could not be exported.";
            HasStatusError = true;
        }
    }

    private static string FormatCsv(double? value) => value.HasValue ? value.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;

    private static string CsvEscape(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
            return $"\"{value.Replace("\"", "\"\"")}\"";

        return value;
    }

    [RelayCommand]
    private void ClearHistory()
    {
                foreach (var chart in Charts)
            chart.Monitor.History.Clear();
        foreach (var chart in Charts)
            chart.HistoryVersion++;
        CurrentValue = "-- ms";
        ConnectTime = "-- ms";
        DnsTime = "-- ms";
        TlsTime = "-- ms";
        FirstByteTime = "-- ms";
        AddressCountText = "--";
        StatusMessage = "History cleared. Probe data is kept in memory only.";
        HasStatusError = false;
        UpdateStatistics();
    }

    [RelayCommand]
    private async Task SaveSettingsAsync()
    {
        var settings = new PingSettings
        {
            Address = Address,
            IntervalMilliseconds = IntervalMilliseconds,
            TimeoutMilliseconds = TimeoutMilliseconds,
            HistoryCapacity = HistoryCapacity,
            AutoStart = AutoStart,
            ShowGrid = ShowGrid,
            AlwaysOnTop = AlwaysOnTop,
            PixelSize = PixelSize,
            LatencyThresholdMilliseconds = LatencyThresholdMilliseconds,
            LastProbe = SelectedProbe,
            HttpsColorMetric = SelectedHttpsMetric,
            ColourScale = SelectedColourScale,
            ShowHttpsPhases = ShowHttpsPhases,
            TcpHost = TcpHost,
            TcpPort = TcpPort,
            HttpsUrl = HttpsUrl,
            DnsHost = DnsHost,
            DnsServer = DnsServer,
            JitterHost = JitterHost,
            JitterPort = JitterPort
        };

        try
        {
            var saved = await _settingsService.SaveAsync(settings);
            if (saved)
            {
                StatusMessage = "Settings saved.";
                HasStatusError = false;
            }
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Unable to save settings.");
            StatusMessage = "Settings could not be saved.";
            HasStatusError = true;
        }
    }

    [RelayCommand]
    private async Task LoadSettingsAsync()
    {
        try
        {
            var settings = await _settingsService.LoadAsync();
            if (settings is null)
                return;

            if (_probeMonitor.IsRunning)
                await _probeMonitor.StopAsync();

            Address = string.IsNullOrWhiteSpace(settings.Address) ? "127.0.0.1" : settings.Address.Trim();
            IntervalMilliseconds = Intervals.Contains(settings.IntervalMilliseconds) ? settings.IntervalMilliseconds : 1000;
            TimeoutMilliseconds = Timeouts.Contains(settings.TimeoutMilliseconds) ? settings.TimeoutMilliseconds : 1000;
            ResizeHistory(settings.HistoryCapacity is >= 100 and <= 50000 ? settings.HistoryCapacity : HistoryCapacity);
            AutoStart = settings.AutoStart;
            ShowGrid = settings.ShowGrid;
            AlwaysOnTop = settings.AlwaysOnTop;
            PixelSize = settings.PixelSize is >= 3 and <= 12 ? settings.PixelSize : 4;
            LatencyThresholdMilliseconds = settings.LatencyThresholdMilliseconds is >= 0 and <= 10000 ? settings.LatencyThresholdMilliseconds : 0;
            SelectedHttpsMetric = settings.HttpsColorMetric;
            SelectedColourScale = Enum.IsDefined(settings.ColourScale) ? settings.ColourScale : ColourScale.Default;
            ShowHttpsPhases = settings.ShowHttpsPhases;
            TcpHost = settings.TcpHost;
            TcpPort = settings.TcpPort is >= 1 and <= 65535 ? settings.TcpPort : 80;
            HttpsUrl = string.IsNullOrWhiteSpace(settings.HttpsUrl) ? "https://example.com/" : settings.HttpsUrl;
            DnsHost = string.IsNullOrWhiteSpace(settings.DnsHost) ? "example.com" : settings.DnsHost;
            DnsServer = settings.DnsServer ?? string.Empty;
            JitterHost = string.IsNullOrWhiteSpace(settings.JitterHost) ? "127.0.0.1" : settings.JitterHost;
            JitterPort = settings.JitterPort is >= 1 and <= 65535 ? settings.JitterPort : 5060;
            SelectedProbe = Enum.IsDefined(settings.LastProbe) ? settings.LastProbe : ProbeKind.Ping;
            StatusMessage = "Settings loaded.";
            HasStatusError = false;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Unable to load settings.");
            StatusMessage = "The selected settings file is invalid or could not be read.";
            HasStatusError = true;
        }
    }

    [RelayCommand]
    private void Exit() => _applicationService.Shutdown();

        [RelayCommand]
    private void AddProbe()
    {
        var defaultTarget = SelectedProbe switch
        {
            ProbeKind.Https => "https://example.com/",
            ProbeKind.Dns => "example.com",
            _ => "127.0.0.1"
        };

        var monitor = new ProbeMonitorService(new ProbeHistory(HistoryCapacity), _transport, _loggerFactory.CreateLogger<ProbeMonitorService>());
        var chart = new ProbeChart(monitor, defaultTarget);
        monitor.SampleReceived += (_, _) => _dispatcher.Invoke(() => chart.HistoryVersion++);
        Charts.Add(chart);

        if (_probeMonitor.IsRunning)
        {
            var request = BuildExtraRequest(defaultTarget);
            if (ProbeRequest.TryValidate(request, out _))
                _ = monitor.StartAsync(request);
        }
    }

    [RelayCommand]
    private async Task RemoveProbeAsync(ProbeChart? chart)
    {
        if (chart is null || Charts.Count <= 1 || chart == Charts[0])
            return;

        await chart.Monitor.StopAsync();
        Charts.Remove(chart);
        chart.Dispose();
    }

    private ProbeRequest BuildExtraRequest(string target) => new()
    {
        Kind = SelectedProbe,
        Host = SelectedProbe switch
        {
            ProbeKind.Ping => target,
            ProbeKind.Tcp => target,
            ProbeKind.Dns => target,
            ProbeKind.Jitter => target,
            _ => target
        },
        Port = SelectedProbe == ProbeKind.Tcp ? TcpPort : JitterPort,
        Url = SelectedProbe == ProbeKind.Https ? target : target,
        DnsServer = string.IsNullOrWhiteSpace(DnsServer) ? null : DnsServer,
        TimeoutMilliseconds = TimeoutMilliseconds,
        IntervalMilliseconds = IntervalMilliseconds
    };

    private ProbeRequest BuildRequest() => new()
    {
        Kind = SelectedProbe,
        Host = SelectedProbe switch
        {
            ProbeKind.Ping => Address,
            ProbeKind.Tcp => TcpHost,
            ProbeKind.Dns => DnsHost,
            ProbeKind.Jitter => JitterHost,
            _ => Address
        },
        Port = SelectedProbe == ProbeKind.Tcp ? TcpPort : JitterPort,
        Url = HttpsUrl,
        DnsServer = string.IsNullOrWhiteSpace(DnsServer) ? null : DnsServer,
        TimeoutMilliseconds = TimeoutMilliseconds,
        IntervalMilliseconds = IntervalMilliseconds
    };

    private async Task StopAsync()
    {
        try
        {
            await _probeMonitor.StopAsync();
            foreach (var chart in Charts.Skip(1))
                await chart.Monitor.StopAsync();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Unable to stop probe monitoring.");
        }
    }

    private async Task StopForProbeChangeAsync()
    {
        await StopAsync();
                foreach (var chart in Charts)
            chart.Monitor.History.Clear();
        foreach (var chart in Charts)
            chart.HistoryVersion++;
        CurrentValue = "-- ms";
        ConnectTime = "-- ms";
        DnsTime = "-- ms";
        TlsTime = "-- ms";
        FirstByteTime = "-- ms";
        AddressCountText = "--";
        UpdateStatistics();
    }

    private void OnSampleReceived(object? sender, ProbeSample sample)
    {
        _dispatcher.Invoke(() =>
        {
            if (_disposed)
                return;

            Charts[0].HistoryVersion++;
            CurrentValue = FormatCurrentValue(sample);
            var thresholdExceeded = LatencyThresholdMilliseconds > 0 && sample.IsSuccess && sample.LatencyMilliseconds.HasValue && sample.LatencyMilliseconds.Value > LatencyThresholdMilliseconds;
            HasStatusError = !sample.IsSuccess || thresholdExceeded;
            StatusMessage = !sample.IsSuccess
                ? $"{CurrentValue} {sample.Error}".Trim()
                : thresholdExceeded
                    ? $"Latency {sample.LatencyMilliseconds:F1} ms above threshold {LatencyThresholdMilliseconds} ms"
                    : $"Probing {DescribeCurrentTarget()}".TrimEnd();
            UpdateExtraStatistics();
            UpdateStatistics();
        });
    }

    private void OnStateChanged(object? sender, EventArgs eventArgs)
    {
        _dispatcher.Invoke(() =>
        {
            if (_disposed)
                return;

            IsRunning = _probeMonitor.IsRunning;
            ProbeButtonText = IsRunning ? "Stop" : "Start";

            if (!HasStatusError)
                StatusMessage = IsRunning ? $"Probing {DescribeCurrentTarget()}" : "Ready";
        });
    }

    public string CurrentProbeTarget => DescribeCurrentTarget();

    private string DescribeCurrentTarget() => SelectedProbe switch
    {
        ProbeKind.Ping => Address.Trim(),
        ProbeKind.Tcp => $"{TcpHost.Trim()}:{TcpPort}",
        ProbeKind.Https => HttpsUrl.Trim(),
        ProbeKind.Dns => string.IsNullOrWhiteSpace(DnsServer) ? DnsHost.Trim() : $"{DnsHost.Trim()} via {DnsServer.Trim()}",
        ProbeKind.Jitter => $"{JitterHost.Trim()}:{JitterPort}",
        _ => Address.Trim()
    };

    private void ResizeHistory(int capacity)
    {
        foreach (var chart in Charts)
            chart.Monitor.History.Resize(capacity);
        HistoryCapacity = capacity;
        HistoryCapacityText = capacity.ToString();
        foreach (var chart in Charts)
            chart.HistoryVersion++;
        UpdateStatistics();
    }

    private void UpdateStatistics()
    {
        var statistics = _probeMonitor.History.GetStatistics();
        SampleCount = statistics.Count > 0 ? statistics.Count.ToString("N0") : "--";
        AverageValue = statistics.SuccessfulCount > 0 ? $"{statistics.AverageLatency:F1} ms" : "-- ms";
        PacketLoss = $"{statistics.PacketLossPercent:F1}%";
        Duration = statistics.Duration.TotalHours >= 1
            ? statistics.Duration.ToString(@"hh\:mm\:ss")
            : statistics.Duration.ToString(@"mm\:ss");
        HistorySummary = $"{statistics.Count:N0} / {statistics.Capacity:N0} samples in memory";
    }

    private void UpdateExtraStatistics()
    {
        var latest = _probeMonitor.History.GetLatest(1);
        var sample = latest.Length > 0 ? latest[0] : null;

        ConnectTime = FormatMilliseconds(sample?.ConnectMilliseconds);
        DnsTime = FormatMilliseconds(sample?.DnsMilliseconds);
        TlsTime = FormatMilliseconds(sample?.TlsMilliseconds);
        FirstByteTime = FormatMilliseconds(sample?.FirstByteMilliseconds);
        AddressCountText = sample?.AddressCount is int count ? count.ToString("N0") : "--";
    }

    private void UpdateLegend()
    {
        LegendItems.Clear();

        foreach (var item in ProbeColourMap.GetLegend(SelectedProbe, SelectedHttpsMetric, SelectedColourScale))
        {
            var brush = new SolidColorBrush(item.Color);
            brush.Freeze();
            LegendItems.Add(new LegendItem(item.Label, brush, item.ShowSwatch));
        }
    }

    private static string FormatMilliseconds(double? value) => value.HasValue ? $"{value.Value:F1} ms" : "-- ms";

    private static string FormatCurrentValue(ProbeSample sample)
    {
        if (sample.IsSuccess)
            return sample.LatencyMilliseconds.HasValue ? $"{sample.LatencyMilliseconds.Value:F1} ms" : "-- ms";

        return sample.Kind switch
        {
            ProbeKind.Ping => sample.PingStatus switch
            {
                IPStatus.TimedOut => "Timed out",
                IPStatus.DestinationNetworkUnreachable => "Network unreachable",
                IPStatus.DestinationHostUnreachable => "Host unreachable",
                _ => "Failed"
            },
            ProbeKind.Https => sample.StatusCode.HasValue ? $"HTTP {sample.StatusCode}" : "Failed",
            ProbeKind.Dns => "No answer",
            ProbeKind.Jitter => "Send failed",
            _ => "Failed"
        };
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _probeMonitor.SampleReceived -= OnSampleReceived;
        _probeMonitor.StateChanged -= OnStateChanged;
        foreach (var chart in Charts)
        {
            chart.Monitor.StopAsync().GetAwaiter().GetResult();
            chart.Dispose();
        }
    }
}
