using CommunityToolkit.Mvvm.ComponentModel;
using System.Windows;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Net.NetworkInformation;
using System.Text;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using VisualPing;
using VisualPing.Controls;
using VisualPing.Models;
using VisualPing.Services;

namespace VisualPing.ViewModels;

public sealed record LegendItem(string Label, Brush Swatch, bool ShowSwatch = true);

public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    public static IReadOnlyList<int> Intervals { get; } = new[] { 1000, 2000, 5000, 10000, 20000, 60000 };
    public static IReadOnlyList<int> Timeouts { get; } = new[] { 25, 50, 100, 200, 500, 1000, 2000, 5000 };
    public static IReadOnlyList<int> PixelSizes { get; } = new[] { 3, 4, 6, 8, 12 };
    public static IReadOnlyList<string> FontFamilies { get; } = System.Windows.Media.Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList();
    public static IReadOnlyList<double> TitleFontSizes { get; } = new[] { 9d, 10d, 11d, 12d, 13d, 14d, 16d, 18d, 20d };
    public static IReadOnlyList<HorizontalAlignment> TitleAlignments { get; } = new[] { HorizontalAlignment.Left, HorizontalAlignment.Right };
    public static IReadOnlyList<ProbeKind> Probes { get; } = Enum.GetValues<ProbeKind>();
    public static IReadOnlyList<HttpsColorMetric> HttpsMetrics { get; } = Enum.GetValues<HttpsColorMetric>();
    public static IReadOnlyList<ColourScale> ColourScales { get; } = Enum.GetValues<ColourScale>();
    public static IReadOnlyList<ChartLayoutMode> LayoutModes { get; } = Enum.GetValues<ChartLayoutMode>();
    public static IReadOnlyList<ChartSortMode> SortModes { get; } = Enum.GetValues<ChartSortMode>();
    public static IReadOnlyList<TabPlacement> TabPlacements { get; } = Enum.GetValues<TabPlacement>();
    public static IReadOnlyList<int> TabLoopIntervals { get; } = new[] { 5, 10, 15, 20, 30, 60 };

    private readonly IProbeMonitorService _probeMonitor;
    private readonly IProbeTransport _transport;
    private readonly ISettingsService _settingsService;
    private readonly IApplicationService _applicationService;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<MainWindowViewModel> _logger;
    private readonly HttpMetricsServer _metricsServer = new();
    private bool _disposed;
    private bool _syncingProbe;
    private readonly DispatcherTimer _tabLoopTimer = new();

    private readonly ObservableCollection<ProbeChart> _noCharts = new();
    private ProbeChart? _primaryChart;
    private bool _switchingGroup;
    private ProbeGroup _selectedGroup = null!;

    public ObservableCollection<ProbeGroup> Groups { get; } = new();

    // Exposed for the SQL import window.
    public IProbeTransport Transport => _transport;
    public ILoggerFactory LoggerFactory => _loggerFactory;

    /// <summary>The charts of the selected tab.</summary>
    public ObservableCollection<ProbeChart> Charts => _selectedGroup?.Charts ?? _noCharts;

    public ProbeGroup SelectedGroup
    {
        get => _selectedGroup;
        set
        {
            var previous = _selectedGroup;
            if (value is null || ReferenceEquals(previous, value))
                return;

            if (previous is not null)
            {
                CopyDisplaySettingsToGroup(previous);
                previous.Charts.CollectionChanged -= OnSelectedGroupChartsChanged;
            }

            if (SetProperty(ref _selectedGroup, value))
                OnSelectedGroupChanged(value);
        }
    }

    public bool IsSelectedTabEmpty => Charts.Count == 0;

    [ObservableProperty] private int _intervalMilliseconds = 1000;
    [ObservableProperty] private int _timeoutMilliseconds = 1000;
    [ObservableProperty] private bool _autoStart;
    [ObservableProperty] private bool _showGrid = true;
    [ObservableProperty] private bool _showHeatmapCharts = true;
    [ObservableProperty] private bool _showSpikeCharts;
    [ObservableProperty] private bool _showBarCharts;

    public bool NoChartTypesSelected => !ShowHeatmapCharts && !ShowSpikeCharts && !ShowBarCharts;

    partial void OnShowHeatmapChartsChanged(bool value) => OnPropertyChanged(nameof(NoChartTypesSelected));
    partial void OnShowSpikeChartsChanged(bool value) => OnPropertyChanged(nameof(NoChartTypesSelected));
    partial void OnShowBarChartsChanged(bool value) => OnPropertyChanged(nameof(NoChartTypesSelected));
    [ObservableProperty] private bool _enableHttpEndpoint;
    [ObservableProperty] private int _httpEndpointPort = 9090;
    [ObservableProperty] private int _pixelSize = 4;
    [ObservableProperty] private string _titleFontFamily = "Segoe UI";
    [ObservableProperty] private double _titleFontSize = 11;
    [ObservableProperty] private bool _titleFontBold = true;
    [ObservableProperty] private bool _titleRightToLeft;
    [ObservableProperty] private HorizontalAlignment _titleAlignment = HorizontalAlignment.Left;

    [ObservableProperty] private string _sqlImportServer = "localhost";
    [ObservableProperty] private string _sqlImportDatabase = string.Empty;
    [ObservableProperty] private int _sqlImportAuthMode;
    [ObservableProperty] private string _sqlImportUserName = string.Empty;
    [ObservableProperty] private string _sqlImportPassword = string.Empty;
    [ObservableProperty] private bool _sqlImportTrustServerCertificate = true;
    [ObservableProperty] private string _sqlImportQuery = string.Empty;
    [ObservableProperty] private int _latencyThresholdMilliseconds;
    [ObservableProperty] private bool _alwaysOnTop;
    [ObservableProperty] private TabPlacement _tabPlacement = TabPlacement.Top;
    [ObservableProperty] private bool _showTabsInFullScreen = true;
    [ObservableProperty] private bool _tabLoopEnabled;
    [ObservableProperty] private int _tabLoopSeconds = 10;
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
    [ObservableProperty] private ChartLayoutMode _chartLayoutMode = ChartLayoutMode.Auto;
    [ObservableProperty] private ChartSortMode _chartSortMode = ChartSortMode.None;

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

        var initialGroup = new ProbeGroup { Name = "Tab 1", ColourHex = ProbeGroup.Colours[0] };
        _selectedGroup = initialGroup;
        initialGroup.Charts.CollectionChanged += OnSelectedGroupChartsChanged;
        Groups.Add(initialGroup);

        var primaryChart = new ProbeChart(_probeMonitor, "127.0.0.1", SelectedProbe);
        primaryChart.Address = "127.0.0.1";
        primaryChart.TcpHost = "127.0.0.1";
        primaryChart.TcpPort = 80;
        primaryChart.HttpsUrl = "https://example.com/";
        primaryChart.DnsHost = "example.com";
        primaryChart.JitterHost = "127.0.0.1";
        primaryChart.JitterPort = 5060;
        primaryChart.PropertyChanged += PrimaryChart_PropertyChanged;
        _primaryChart = primaryChart;
        initialGroup.Charts.Add(primaryChart);
        _probeMonitor.SampleReceived += OnSampleReceived;
        _probeMonitor.StateChanged += OnStateChanged;
        primaryChart.Monitor.StateChanged += (_, _) => _dispatcher.Invoke(() =>
        {
            if (_disposed) return;
            primaryChart.IsRunning = primaryChart.Monitor.IsRunning;
        });
        _tabLoopTimer.Tick += (_, _) => AdvanceTab();
        UpdateTabLoopTimer();
        UpdateLegend();
        UpdateStatistics();
    }

    public IProbeHistory History => _probeMonitor.History;

    partial void OnTabLoopEnabledChanged(bool value) => UpdateTabLoopTimer();

    partial void OnTabLoopSecondsChanged(int value) => UpdateTabLoopTimer();

    /// <summary>Starts or stops the tab loop. The loop needs two tabs or more.</summary>
    private void UpdateTabLoopTimer()
    {
        _tabLoopTimer.Stop();
        _tabLoopTimer.Interval = TimeSpan.FromSeconds(TabLoopSeconds is >= 3 and <= 600 ? TabLoopSeconds : 10);
        if (TabLoopEnabled)
            _tabLoopTimer.Start();
    }

    private void AdvanceTab()
    {
        if (Groups.Count < 2)
            return;

        var index = Groups.IndexOf(SelectedGroup);
        SelectedGroup = Groups[(index + 1) % Groups.Count];
    }

    private ProbeChart? PrimaryChart => _primaryChart;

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

    private void PrimaryChart_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ProbeChart.SelectedProbe) && sender is ProbeChart chart && !_syncingProbe)
        {
            _syncingProbe = true;
            SelectedProbe = chart.SelectedProbe;
            _syncingProbe = false;
        }
    }

    partial void OnSelectedProbeChanged(ProbeKind value)
    {
        // Switching tabs must not stop probes or clear history.
        if (_switchingGroup)
            return;

        if (!_syncingProbe && Charts.Count > 0 && Charts[0].SelectedProbe != value)
        {
            _syncingProbe = true;
            Charts[0].SelectedProbe = value;
            _syncingProbe = false;
        }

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
            {
                chart.Monitor.History.Clear();
                chart.StatusMessage = "Ready";
                chart.HasError = false;
                chart.HistoryVersion++;
            }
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

    partial void OnIntervalMillisecondsChanged(int value)
    {
        if (value > 0 && TimeoutMilliseconds > 0)
        {
            foreach (var chart in Charts)
                chart.Monitor.UpdateTiming(TimeoutMilliseconds, value);
        }

        BumpChartVersions();
        UpdateLegend();
    }

    partial void OnTimeoutMillisecondsChanged(int value)
    {
        if (value > 0 && IntervalMilliseconds > 0)
        {
            foreach (var chart in Charts)
                chart.Monitor.UpdateTiming(value, IntervalMilliseconds);
        }
    }

    partial void OnSelectedHttpsMetricChanged(HttpsColorMetric value)
    {
        BumpChartVersions();
        UpdateLegend();
    }

    partial void OnSelectedColourScaleChanged(ColourScale value)
    {
        BumpChartVersions();
        UpdateLegend();
    }


    partial void OnPixelSizeChanged(int value)
    {
        BumpChartVersions();
    }

    partial void OnChartSortModeChanged(ChartSortMode value)
    {
        SortCharts();
    }

    partial void OnEnableHttpEndpointChanged(bool value)
    {
        if (value)
            TryStartMetricsServer();
        else
            _metricsServer.Stop();
    }

    partial void OnHttpEndpointPortChanged(int value)
    {
        if (EnableHttpEndpoint)
        {
            _metricsServer.Stop();
            TryStartMetricsServer();
        }
    }

    [RelayCommand]
    private void OpenHttpDashboard()
    {
        if (!EnableHttpEndpoint)
        {
            StatusMessage = "Enable HTTP metrics first.";
            HasStatusError = true;
            return;
        }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo($"http://localhost:{HttpEndpointPort}/") { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Unable to open HTTP dashboard.");
            StatusMessage = "The dashboard could not be opened.";
            HasStatusError = true;
        }
    }

    private void TryStartMetricsServer()
    {
        try
        {
            _metricsServer.Start(HttpEndpointPort, BuildMetricsText, BuildChartsJson);
            StatusMessage = $"HTTP metrics available at http://localhost:{HttpEndpointPort}/metrics";
            HasStatusError = false;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Unable to start HTTP metrics server.");
            StatusMessage = "HTTP metrics server could not be started.";
            HasStatusError = true;
        }
    }

    private string BuildMetricsText() => _dispatcher.Invoke(BuildMetricsTextCore);

    private string BuildMetricsTextCore()
    {
        var sb = new StringBuilder();
        sb.AppendLine("# HELP visualping_samples Total samples in memory.");
        sb.AppendLine("# TYPE visualping_samples gauge");
        var chartIndex = 0;
        foreach (var group in Groups)
        {
            for (var i = 0; i < group.Charts.Count; i++)
            {
            var chart = group.Charts[i];
            var stats = chart.History.GetStatistics();
            var labels = $"chart=\"{++chartIndex}\",group=\"{Escape(group.Name)}\",target=\"{Escape(chart.Target)}\",probe=\"{chart.SelectedProbe}\"";
            sb.AppendLine($"visualping_samples{{{labels}}} {stats.Count}");
            sb.AppendLine($"visualping_success{{{labels}}} {stats.SuccessfulCount}");
            sb.AppendLine($"visualping_failures{{{labels}}} {stats.FailedCount}");
            sb.AppendLine($"visualping_avg_latency_ms{{{labels}}} {stats.AverageLatency.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
            var latest = chart.History.GetLatest(1);
            var latestLatency = 0.0;
            if (latest.Length > 0)
            {
                var sample = latest[0];
                if (sample.IsSuccess && sample.LatencyMilliseconds.HasValue)
                    latestLatency = sample.LatencyMilliseconds.Value;
            }
            sb.AppendLine($"visualping_latest_latency_ms{{{labels}}} {latestLatency.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
            }
        }
        return sb.ToString();
    }

    private string BuildChartsJson() => _dispatcher.Invoke(BuildChartsJsonCore);

    private string BuildChartsJsonCore()
    {
        var series = new List<ChartSeries>();
        foreach (var group in Groups)
        {
            foreach (var chart in group.Charts)
            {
                series.Add(new ChartSeries(
                    chart.DisplayName,
                    group.Name,
                    chart.Target,
                    chart.SelectedProbe,
                    chart.History.GetLatest(ChartsJsonBuilder.MaximumSamples),
                    group.SelectedHttpsMetric,
                    TimeoutMilliseconds,
                    IntervalMilliseconds,
                    group.SelectedColourScale));
            }
        }

        return ChartsJsonBuilder.Build(series);
    }

    private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\"", "\\\"");

    [RelayCommand]
    private void TogglePureDisplay() => IsPureDisplay = !IsPureDisplay;

    [RelayCommand]
    private async Task ToggleProbeAsync()
    {
        if (IsSelectedGroupRunning)
        {
            await StopAllAsync();
            return;
        }

        await StartAllAsync();
    }

    [RelayCommand]
    public async Task StartChartAsync(ProbeChart? chart)
    {
        if (chart is null || chart.IsDisposed || chart.Monitor.IsRunning)
            return;

        var request = chart.BuildRequest(TimeoutMilliseconds, IntervalMilliseconds);

        if (!ProbeRequest.TryValidate(request, out var error))
        {
            StatusMessage = error;
            HasStatusError = true;
            return;
        }

        try
        {
            await chart.Monitor.StartAsync(request);
            chart.IsRunning = chart.Monitor.IsRunning;
            if (chart == PrimaryChart)
            {
                StatusMessage = $"Probing {request.Describe()}";
                HasStatusError = false;
            }

            UpdateChartRunningState();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Unable to start probe monitoring.");
            StatusMessage = "Probe monitoring could not be started.";
            HasStatusError = true;
        }
    }

    [RelayCommand]
    private async Task StopChartAsync(ProbeChart? chart)
    {
        if (chart is null || chart.IsDisposed)
            return;

        try
        {
            await chart.Monitor.StopAsync();
            chart.IsRunning = false;
            UpdateChartRunningState();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Unable to stop probe monitoring.");
        }
    }

    [RelayCommand]
    private void ClearChart(ProbeChart? chart)
    {
        if (chart is null || chart.IsDisposed)
            return;

        chart.Monitor.History.Clear();
        chart.HistoryVersion++;
        chart.StatusMessage = "Ready";
        chart.HasError = false;
        if (ReferenceEquals(chart.Monitor, _probeMonitor))
        {
            CurrentValue = "-- ms";
            ConnectTime = "-- ms";
            DnsTime = "-- ms";
            TlsTime = "-- ms";
            FirstByteTime = "-- ms";
            AddressCountText = "--";
            UpdateStatistics();
        }
    }

    [RelayCommand]
    private async Task StartAllAsync()
    {
        foreach (var chart in Charts)
        {
            if (chart.Monitor.IsRunning)
                continue;

            var request = chart.BuildRequest(TimeoutMilliseconds, IntervalMilliseconds);
            if (!ProbeRequest.TryValidate(request, out _))
                continue;

            try
            {
                await chart.Monitor.StartAsync(request);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Unable to start probe monitoring.");
            }
            finally
            {
                chart.IsRunning = chart.Monitor.IsRunning;
            }
        }

        UpdateChartRunningState();
        if (IsRunning && Charts.Count > 0)
        {
            StatusMessage = Charts.Count == 1
                ? $"Probing {Charts[0].Target}"
                : $"Probing {Charts.Count} charts in {SelectedGroup.Name}";
            HasStatusError = false;
        }
    }

    [RelayCommand]
    private async Task StopAllAsync()
    {
        foreach (var chart in Charts)
        {
            try
            {
                await chart.Monitor.StopAsync();
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Unable to stop probe monitoring.");
            }
            finally
            {
                chart.IsRunning = false;
            }
        }

        UpdateChartRunningState();
    }

    [RelayCommand]
    private void ClearAll()
    {
        foreach (var chart in Charts)
        {
            chart.Monitor.History.Clear();
            chart.HistoryVersion++;
            chart.StatusMessage = "Ready";
            chart.HasError = false;
        }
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
            await writer.WriteLineAsync("Chart,Target,Timestamp,Kind,Success,LatencyMs,DnsMs,ConnectMs,TlsMs,FirstByteMs,AddressCount,StatusCode,Error");

            var exportedCount = 0;
            for (var chartIndex = 0; chartIndex < Charts.Count; chartIndex++)
            {
                var chart = Charts[chartIndex];
                foreach (var sample in chart.Monitor.History)
                {
                    await writer.WriteLineAsync(string.Join(",", new[]
                    {
                        (chartIndex + 1).ToString(),
                        CsvEscape(chart.Target),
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
                    exportedCount++;
                }
            }

            StatusMessage = $"Exported {exportedCount} samples from {Charts.Count} charts to {dialog.FileName}.";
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
    private async Task SaveSettingsAsync()
    {
        CopyDisplaySettingsToGroup(SelectedGroup);

        var primary = PrimaryChart;
        var settings = new PingSettings
        {
            Address = primary?.Address ?? "127.0.0.1",
            IntervalMilliseconds = IntervalMilliseconds,
            TimeoutMilliseconds = TimeoutMilliseconds,
            HistoryCapacity = HistoryCapacity,
            AutoStart = AutoStart,
            ShowGrid = ShowGrid,
            ShowHeatmapCharts = ShowHeatmapCharts,
            ShowSpikeCharts = ShowSpikeCharts,
            ShowBarCharts = ShowBarCharts,
            TabLoopEnabled = TabLoopEnabled,
            TabLoopSeconds = TabLoopSeconds,
            EnableHttpEndpoint = EnableHttpEndpoint,
            HttpEndpointPort = HttpEndpointPort,
            AlwaysOnTop = AlwaysOnTop,
            TabPlacement = TabPlacement,
            ShowTabsInFullScreen = ShowTabsInFullScreen,
            PixelSize = PixelSize,
            TitleFontFamily = TitleFontFamily,
            TitleFontSize = TitleFontSize,
            TitleFontBold = TitleFontBold,
            TitleRightToLeft = TitleRightToLeft,
            TitleAlignment = TitleAlignment,
            SqlServer = SqlImportServer,
            SqlDatabase = SqlImportDatabase,
            SqlAuthMode = SqlImportAuthMode,
            SqlUserName = SqlImportUserName,
            SqlPassword = SqlImportPassword,
            SqlTrustServerCertificate = SqlImportTrustServerCertificate,
            SqlQuery = SqlImportQuery,
            LatencyThresholdMilliseconds = LatencyThresholdMilliseconds,
            LastProbe = primary?.SelectedProbe ?? SelectedProbe,
            HttpsColorMetric = SelectedHttpsMetric,
            ColourScale = SelectedColourScale,
            ShowHttpsPhases = primary?.ShowHttpsPhases ?? false,
            TcpHost = primary?.TcpHost ?? "127.0.0.1",
            TcpPort = primary?.TcpPort ?? 80,
            HttpsUrl = primary?.HttpsUrl ?? "https://example.com/",
            DnsHost = primary?.DnsHost ?? "example.com",
            DnsServer = primary?.DnsServer ?? string.Empty,
            JitterHost = primary?.JitterHost ?? "127.0.0.1",
            JitterPort = primary?.JitterPort ?? 5060,
            Charts = Groups.SelectMany(group => group.Charts).Select(ToChartSettings).ToList(),
            Groups = Groups.Select(ToGroupSettings).ToList()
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

            await StopAllGroupsAsync();

            IntervalMilliseconds = Intervals.Contains(settings.IntervalMilliseconds) ? settings.IntervalMilliseconds : 1000;
            TimeoutMilliseconds = Timeouts.Contains(settings.TimeoutMilliseconds) ? settings.TimeoutMilliseconds : 1000;
            AutoStart = settings.AutoStart;
            ShowGrid = settings.ShowGrid;
            ShowHeatmapCharts = settings.ShowHeatmapCharts;
            ShowSpikeCharts = settings.ShowSpikeCharts;
            ShowBarCharts = settings.ShowBarCharts;
            TabLoopEnabled = settings.TabLoopEnabled;
            TabLoopSeconds = settings.TabLoopSeconds is >= 3 and <= 600 ? settings.TabLoopSeconds : 10;
            EnableHttpEndpoint = settings.EnableHttpEndpoint;
            HttpEndpointPort = settings.HttpEndpointPort is >= 1 and <= 65535 ? settings.HttpEndpointPort : 9090;
            AlwaysOnTop = settings.AlwaysOnTop;
            TabPlacement = Enum.IsDefined(settings.TabPlacement) ? settings.TabPlacement : TabPlacement.Top;
            ShowTabsInFullScreen = settings.ShowTabsInFullScreen;
            PixelSize = settings.PixelSize is >= 3 and <= 12 ? settings.PixelSize : 4;
            TitleFontFamily = string.IsNullOrWhiteSpace(settings.TitleFontFamily) ? "Segoe UI" : settings.TitleFontFamily;
            TitleFontSize = settings.TitleFontSize is >= 6 and <= 40 ? settings.TitleFontSize : 11;
            TitleFontBold = settings.TitleFontBold;
            TitleRightToLeft = settings.TitleRightToLeft;
            TitleAlignment = settings.TitleAlignment;
            SqlImportServer = string.IsNullOrWhiteSpace(settings.SqlServer) ? "localhost" : settings.SqlServer;
            SqlImportDatabase = settings.SqlDatabase ?? string.Empty;
            SqlImportAuthMode = Math.Clamp(settings.SqlAuthMode, 0, 1);
            SqlImportUserName = settings.SqlUserName ?? string.Empty;
            SqlImportPassword = settings.SqlPassword ?? string.Empty;
            SqlImportTrustServerCertificate = settings.SqlTrustServerCertificate;
            SqlImportQuery = string.IsNullOrWhiteSpace(settings.SqlQuery) ? string.Empty : settings.SqlQuery;
            LatencyThresholdMilliseconds = settings.LatencyThresholdMilliseconds is >= 0 and <= 10000 ? settings.LatencyThresholdMilliseconds : 0;
            SelectedHttpsMetric = settings.HttpsColorMetric;
            SelectedColourScale = Enum.IsDefined(settings.ColourScale) ? settings.ColourScale : ColourScale.Default;

            var groupSettings = settings.Groups is { Count: > 0 }
                ? settings.Groups
                : new List<ChartGroupSettings> { LegacyGroup(settings) };

            // Keep the main chart alive: its monitor is the one the app injected.
            var primary = PrimaryChart;
            foreach (var oldGroup in Groups.ToList())
            {
                foreach (var oldChart in oldGroup.Charts.ToList())
                {
                    if (!ReferenceEquals(oldChart, primary))
                        oldChart.Dispose();
                }

                oldGroup.Charts.CollectionChanged -= OnSelectedGroupChartsChanged;
                oldGroup.Charts.Clear();
            }

            Groups.Clear();

            for (var groupIndex = 0; groupIndex < groupSettings.Count; groupIndex++)
            {
                var groupSetting = groupSettings[groupIndex];
                var group = new ProbeGroup
                {
                    Name = string.IsNullOrWhiteSpace(groupSetting.Name) ? $"Tab {groupIndex + 1}" : groupSetting.Name.Trim(),
                    ColourHex = ProbeGroup.Colours.Contains(groupSetting.ColourHex)
                        ? groupSetting.ColourHex
                        : ProbeGroup.Colours[groupIndex % ProbeGroup.Colours.Count],
                    PixelSize = groupSetting.PixelSize is >= 3 and <= 12 ? groupSetting.PixelSize : 4,
                    TitleFontFamily = string.IsNullOrWhiteSpace(groupSetting.TitleFontFamily) ? "Segoe UI" : groupSetting.TitleFontFamily,
                    TitleFontSize = groupSetting.TitleFontSize is >= 6 and <= 40 ? groupSetting.TitleFontSize : 11,
                    TitleFontBold = groupSetting.TitleFontBold,
                    TitleRightToLeft = groupSetting.TitleRightToLeft,
                    TitleAlignment = groupSetting.TitleAlignment,
                    ShowGrid = groupSetting.ShowGrid,
                    ShowHeatmapCharts = groupSetting.ShowHeatmapCharts,
                    ShowSpikeCharts = groupSetting.ShowSpikeCharts,
                    ShowBarCharts = groupSetting.ShowBarCharts,
                    SelectedColourScale = Enum.IsDefined(groupSetting.ColourScale) ? groupSetting.ColourScale : ColourScale.Default,
                    SelectedHttpsMetric = Enum.IsDefined(groupSetting.HttpsColourMetric) ? groupSetting.HttpsColourMetric : HttpsColorMetric.Total,
                    ChartLayoutMode = Enum.IsDefined(groupSetting.ChartLayoutMode) ? groupSetting.ChartLayoutMode : ChartLayoutMode.Auto,
                    SelectedProbe = Enum.IsDefined(groupSetting.ProbeKind) ? groupSetting.ProbeKind : ProbeKind.Ping
                };

                var chartSettings = groupSetting.Charts is { Count: > 0 }
                    ? groupSetting.Charts
                    : new List<ChartSettings> { LegacyChartSettings(settings) };

                for (var chartIndex = 0; chartIndex < chartSettings.Count; chartIndex++)
                {
                    var chartSetting = chartSettings[chartIndex];
                    var capacity = NormalizeCapacity(chartSetting.HistoryCapacity, settings.HistoryCapacity);

                    ProbeChart chart;
                    if (groupIndex == 0 && chartIndex == 0 && primary is not null)
                    {
                        chart = primary;
                    }
                    else
                    {
                        var monitor = new ProbeMonitorService(new ProbeHistory(capacity), _transport, _loggerFactory.CreateLogger<ProbeMonitorService>());
                        chart = new ProbeChart(monitor, string.Empty);
                        monitor.UpdateTiming(TimeoutMilliseconds, IntervalMilliseconds);
                        WireChart(chart);
                    }

                    ApplyChartSettings(chart, chartSetting, capacity);
                    group.Charts.Add(chart);
                }

                Groups.Add(group);
            }

            SelectedGroup = Groups[0];

            HistoryCapacity = settings.HistoryCapacity is >= 100 and <= 50000 ? settings.HistoryCapacity : HistoryCapacity;
            HistoryCapacityText = HistoryCapacity.ToString();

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
    private void OpenSqlImport()
    {
        var window = new SqlImportWindow(this)
        {
            Owner = System.Windows.Application.Current.MainWindow
        };
        window.ShowDialog();
    }

    public async Task SaveSqlImportSettingsAsync()
    {
        try
        {
            var settings = await _settingsService.LoadAsync() ?? new PingSettings();
            settings.SqlServer = SqlImportServer;
            settings.SqlDatabase = SqlImportDatabase;
            settings.SqlAuthMode = SqlImportAuthMode;
            settings.SqlUserName = SqlImportUserName;
            settings.SqlPassword = SqlImportPassword;
            settings.SqlTrustServerCertificate = SqlImportTrustServerCertificate;
            settings.SqlQuery = SqlImportQuery;
            await _settingsService.SaveAsync(settings);
        }
        catch
        {
            // Best effort: connection settings are not critical.
        }
    }

    private SettingsWindow? _settingsWindow;
    [RelayCommand]
    private void OpenSettings()
    {
        if (_settingsWindow is null || !_settingsWindow.IsVisible)
        {
            _settingsWindow = new SettingsWindow(this)
            {
                Owner = System.Windows.Application.Current.MainWindow
            };
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }
        else
        {
            _settingsWindow.Activate();
        }
    }

    [RelayCommand]
    private async Task ImportAddressesAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*",
            Title = "Import addresses"
        };

        if (dialog.ShowDialog() != true)
            return;

        string[] lines;
        try
        {
            lines = await File.ReadAllLinesAsync(dialog.FileName);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Unable to read import file.");
            StatusMessage = "The import file could not be read.";
            HasStatusError = true;
            return;
        }

        var importedCharts = new List<ProbeChart>();
        var added = 0;
        var skipped = 0;

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('#'))
                continue;

            if (!TryParseImportLine(line, SelectedProbe, out var kind, out var host, out var port, out var url, out var dnsServer, out var name))
            {
                skipped++;
                continue;
            }

            try
            {
                var monitor = new ProbeMonitorService(new ProbeHistory(HistoryCapacity is >= 100 and <= 50000 ? HistoryCapacity : 50000), _transport, _loggerFactory.CreateLogger<ProbeMonitorService>());
                var chart = new ProbeChart(monitor, string.Empty)
                {
                    IsRemovable = true
                };

                chart.Name = name;
                chart.SelectedProbe = kind;
                switch (kind)
                {
                    case ProbeKind.Ping:
                        chart.Address = host;
                        break;
                    case ProbeKind.Tcp:
                        chart.TcpHost = host;
                        chart.TcpPort = port;
                        break;
                    case ProbeKind.Https:
                        chart.HttpsUrl = url;
                        break;
                    case ProbeKind.Dns:
                        chart.DnsHost = host;
                        chart.DnsServer = dnsServer;
                        break;
                    case ProbeKind.Jitter:
                        chart.JitterHost = host;
                        chart.JitterPort = port;
                        break;
                }

                monitor.UpdateTiming(TimeoutMilliseconds, IntervalMilliseconds);
                WireChart(chart);
                Charts.Add(chart);
                importedCharts.Add(chart);
                added++;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Unable to create chart from imported line.");
                skipped++;
            }
        }

        foreach (var chart in importedCharts)
        {
            await StartChartAsync(chart);
        }

        StatusMessage = added > 0
            ? $"Imported {added} chart(s). {skipped} line(s) skipped."
            : $"No charts imported. {skipped} line(s) skipped.";
        HasStatusError = added == 0 && skipped > 0;
    }

    private static bool TryParseImportLine(string line, ProbeKind defaultKind, out ProbeKind kind, out string host, out int port, out string url, out string dnsServer, out string name)
    {
        name = string.Empty;
        var pipeIndex = line.IndexOf('|');
        if (pipeIndex >= 0)
        {
            name = line[(pipeIndex + 1)..].Trim();
            line = line[..pipeIndex].Trim();
        }

        kind = ProbeKind.Ping;
        host = string.Empty;
        port = 0;
        url = string.Empty;
        dnsServer = string.Empty;

        // A bare URL is always an HTTPS probe.
        if (line.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            line.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            kind = ProbeKind.Https;
            url = line;
            return true;
        }

        // Optional prefix.
        var prefixes = new[] { "ping", "tcp", "https", "dns", "jitter" };
        foreach (var prefix in prefixes)
        {
            var token = prefix + ":";
            if (line.StartsWith(token, StringComparison.OrdinalIgnoreCase))
            {
                var rest = line[token.Length..].Trim();
                if (rest.StartsWith('/'))
                    continue; // not a prefix, looks like a URL

                kind = prefix switch
                {
                    "ping" => ProbeKind.Ping,
                    "tcp" => ProbeKind.Tcp,
                    "https" => ProbeKind.Https,
                    "dns" => ProbeKind.Dns,
                    "jitter" => ProbeKind.Jitter,
                    _ => ProbeKind.Ping
                };

                return ParseBody(kind, rest, out host, out port, out url, out dnsServer);
            }
        }

        kind = defaultKind;
        return ParseBody(kind, line, out host, out port, out url, out dnsServer);
    }

    private static bool ParseBody(ProbeKind kind, string body, out string host, out int port, out string url, out string dnsServer)
    {
        host = string.Empty;
        port = 0;
        url = string.Empty;
        dnsServer = string.Empty;

        body = body.Trim();
        if (string.IsNullOrEmpty(body))
            return false;

        switch (kind)
        {
            case ProbeKind.Ping:
                host = body;
                return true;
            case ProbeKind.Https:
                url = body;
                return true;
            case ProbeKind.Tcp:
            case ProbeKind.Jitter:
                {
                    var defaultPort = kind == ProbeKind.Tcp ? 80 : 5060;
                    var idx = body.LastIndexOf(':');
                    if (idx > 0 && int.TryParse(body[(idx + 1)..], out var parsedPort))
                    {
                        host = body[..idx].Trim();
                        port = parsedPort;
                    }
                    else
                    {
                        host = body;
                        port = defaultPort;
                    }
                    return !string.IsNullOrWhiteSpace(host);
                }
            case ProbeKind.Dns:
                {
                    var comma = body.IndexOf(',');
                    if (comma >= 0)
                    {
                        host = body[..comma].Trim();
                        dnsServer = body[(comma + 1)..].Trim();
                    }
                    else
                    {
                        host = body;
                    }
                    return !string.IsNullOrWhiteSpace(host);
                }
            default:
                return false;
        }
    }

    [RelayCommand]
    private void AddProbe()
    {
        var monitor = new ProbeMonitorService(new ProbeHistory(HistoryCapacity), _transport, _loggerFactory.CreateLogger<ProbeMonitorService>());
        var chart = new ProbeChart(monitor, string.Empty);
        chart.SelectedProbe = ProbeKind.Ping;
        chart.Address = string.Empty;
        chart.TcpHost = string.Empty;
        chart.TcpPort = 0;
        chart.HttpsUrl = string.Empty;
        chart.DnsHost = string.Empty;
        chart.DnsServer = string.Empty;
        chart.JitterHost = string.Empty;
        chart.JitterPort = 0;
        chart.Target = string.Empty;

        WireChart(chart);
        Charts.Add(chart);
    }

    [RelayCommand]
    private async Task RemoveProbeAsync(ProbeChart? chart)
    {
        if (chart is null || chart.IsDisposed)
            return;

        var charts = SelectedGroup?.Charts;
        if (charts is null || !charts.Contains(chart))
            return;

        if (ReferenceEquals(chart, PrimaryChart))
        {
            chart.PropertyChanged -= PrimaryChart_PropertyChanged;
            _primaryChart = null;
        }

        try
        {
            await chart.Monitor.StopAsync();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Unable to stop probe monitoring.");
        }

        charts.Remove(chart);
        chart.Dispose();
        UpdateChartRunningState();
    }

    private void OnSelectedGroupChanged(ProbeGroup group)
    {
        group.Charts.CollectionChanged += OnSelectedGroupChartsChanged;

        _switchingGroup = true;
        try
        {
            PixelSize = group.PixelSize;
            TitleFontFamily = group.TitleFontFamily;
            TitleFontSize = group.TitleFontSize;
            TitleFontBold = group.TitleFontBold;
            TitleRightToLeft = group.TitleRightToLeft;
            TitleAlignment = group.TitleAlignment;
            ShowGrid = group.ShowGrid;
            ShowHeatmapCharts = group.ShowHeatmapCharts;
            ShowSpikeCharts = group.ShowSpikeCharts;
            ShowBarCharts = group.ShowBarCharts;
            SelectedColourScale = group.SelectedColourScale;
            SelectedHttpsMetric = group.SelectedHttpsMetric;
            ChartLayoutMode = group.ChartLayoutMode;
            SelectedProbe = group.SelectedProbe;
        }
        finally
        {
            _switchingGroup = false;
        }

        OnPropertyChanged(nameof(Charts));
        OnPropertyChanged(nameof(IsSelectedTabEmpty));
        UpdateChartRunningState();
        UpdateLegend();
        UpdateStatistics();
    }

    private void OnSelectedGroupChartsChanged(object? sender, NotifyCollectionChangedEventArgs eventArgs)
    {
        OnPropertyChanged(nameof(IsSelectedTabEmpty));
        UpdateChartRunningState();
    }

    private void CopyDisplaySettingsToGroup(ProbeGroup group)
    {
        group.PixelSize = PixelSize;
        group.TitleFontFamily = TitleFontFamily;
        group.TitleFontSize = TitleFontSize;
        group.TitleFontBold = TitleFontBold;
        group.TitleRightToLeft = TitleRightToLeft;
        group.TitleAlignment = TitleAlignment;
        group.ShowGrid = ShowGrid;
        group.ShowHeatmapCharts = ShowHeatmapCharts;
        group.ShowSpikeCharts = ShowSpikeCharts;
        group.ShowBarCharts = ShowBarCharts;
        group.SelectedColourScale = SelectedColourScale;
        group.SelectedHttpsMetric = SelectedHttpsMetric;
        group.ChartLayoutMode = ChartLayoutMode;
        group.SelectedProbe = SelectedProbe;
    }

    private bool IsSelectedGroupRunning => Charts.Any(chart => chart.IsRunning);

    private void UpdateChartRunningState()
    {
        IsRunning = IsSelectedGroupRunning;
        ProbeButtonText = IsRunning ? "Stop All" : "Start All";
    }

    [RelayCommand]
    private void AddGroup()
    {
        var group = new ProbeGroup
        {
            Name = $"Tab {Groups.Count + 1}",
            ColourHex = ProbeGroup.Colours[Groups.Count % ProbeGroup.Colours.Count]
        };

        CopyDisplaySettingsToGroup(group);
        Groups.Add(group);
        SelectedGroup = group;
    }

    [RelayCommand]
    private void DuplicateGroup(ProbeGroup? group)
    {
        if (group is null)
            return;

        var copy = new ProbeGroup
        {
            Name = string.IsNullOrWhiteSpace(group.Name) ? "Tab copy" : $"{group.Name} copy",
            ColourHex = group.ColourHex,
            PixelSize = group.PixelSize,
            TitleFontFamily = group.TitleFontFamily,
            TitleFontSize = group.TitleFontSize,
            TitleFontBold = group.TitleFontBold,
            TitleRightToLeft = group.TitleRightToLeft,
            TitleAlignment = group.TitleAlignment,
            ShowGrid = group.ShowGrid,
            ShowHeatmapCharts = group.ShowHeatmapCharts,
            ShowSpikeCharts = group.ShowSpikeCharts,
            ShowBarCharts = group.ShowBarCharts,
            SelectedColourScale = group.SelectedColourScale,
            SelectedHttpsMetric = group.SelectedHttpsMetric,
            ChartLayoutMode = group.ChartLayoutMode,
            SelectedProbe = group.SelectedProbe
        };

        foreach (var source in group.Charts)
        {
            var capacity = source.Monitor.History.Capacity;
            var monitor = new ProbeMonitorService(new ProbeHistory(capacity), _transport, _loggerFactory.CreateLogger<ProbeMonitorService>());
            var chart = new ProbeChart(monitor, string.Empty)
            {
                Name = source.Name,
                HistoryCapacityText = capacity.ToString(),
                ShowHttpsPhases = source.ShowHttpsPhases
            };

            CopyChartConfiguration(chart, source);
            monitor.UpdateTiming(TimeoutMilliseconds, IntervalMilliseconds);
            WireChart(chart);
            copy.Charts.Add(chart);
        }

        Groups.Add(copy);
        SelectedGroup = copy;
    }

    [RelayCommand]
    private async Task CloseGroupAsync(ProbeGroup? group)
    {
        if (group is null)
            return;

        if (PrimaryChart is { } primary && group.Charts.Contains(primary))
        {
            primary.PropertyChanged -= PrimaryChart_PropertyChanged;
            _primaryChart = null;
        }

        if (ReferenceEquals(group, SelectedGroup))
            SelectedGroup = Groups.First(candidate => !ReferenceEquals(candidate, group));

        foreach (var chart in group.Charts.ToList())
        {
            try
            {
                await chart.Monitor.StopAsync();
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Unable to stop probe monitoring.");
            }

            chart.Dispose();
        }

        group.Charts.Clear();

        if (Groups.Count <= 1)
        {
            // Closing the last tab: keep it, but empty it and give it a fresh name and colour.
            group.Name = "Tab 1";
            group.ColourHex = ProbeGroup.Colours[0];
            group.IsEditing = false;
        }
        else
        {
            Groups.Remove(group);
        }

        UpdateChartRunningState();
        StatusMessage = "Tab closed.";
        HasStatusError = false;
    }

    private async Task StopAllGroupsAsync()
    {
        foreach (var group in Groups.ToList())
        {
            foreach (var chart in group.Charts.ToList())
            {
                try
                {
                    await chart.Monitor.StopAsync();
                }
                catch (Exception exception)
                {
                    _logger.LogError(exception, "Unable to stop probe monitoring.");
                }

                chart.IsRunning = false;
            }
        }

        UpdateChartRunningState();
    }

    private static int NormalizeCapacity(int capacity, int fallback)
        => capacity is >= 100 and <= 50000 ? capacity : fallback is >= 100 and <= 50000 ? fallback : 50000;

    private static ChartSettings LegacyChartSettings(PingSettings settings) => new()
    {
        ProbeKind = settings.LastProbe,
        Address = settings.Address,
        TcpHost = settings.TcpHost,
        TcpPort = settings.TcpPort,
        HttpsUrl = settings.HttpsUrl,
        DnsHost = settings.DnsHost,
        DnsServer = settings.DnsServer,
        JitterHost = settings.JitterHost,
        JitterPort = settings.JitterPort,
        HistoryCapacity = settings.HistoryCapacity,
        ShowHttpsPhases = settings.ShowHttpsPhases
    };

    private static ChartGroupSettings LegacyGroup(PingSettings settings) => new()
    {
        Name = "Tab 1",
        ColourHex = ProbeGroup.Colours[0],
        PixelSize = settings.PixelSize is >= 3 and <= 12 ? settings.PixelSize : 4,
        TitleFontFamily = string.IsNullOrWhiteSpace(settings.TitleFontFamily) ? "Segoe UI" : settings.TitleFontFamily,
        TitleFontSize = settings.TitleFontSize is >= 6 and <= 40 ? settings.TitleFontSize : 11,
        TitleFontBold = settings.TitleFontBold,
        ShowGrid = settings.ShowGrid,
        ShowHeatmapCharts = settings.ShowHeatmapCharts,
        ShowSpikeCharts = settings.ShowSpikeCharts,
        ShowBarCharts = settings.ShowBarCharts,
        ColourScale = Enum.IsDefined(settings.ColourScale) ? settings.ColourScale : ColourScale.Default,
        HttpsColourMetric = settings.HttpsColorMetric,
        ProbeKind = settings.LastProbe,
        Charts = settings.Charts is { Count: > 0 }
            ? settings.Charts
            : new List<ChartSettings> { LegacyChartSettings(settings) }
    };

    private static ChartSettings ToChartSettings(ProbeChart chart) => new()
    {
        Name = chart.Name,
        ProbeKind = chart.SelectedProbe,
        Address = chart.Address,
        TcpHost = chart.TcpHost,
        TcpPort = chart.TcpPort,
        HttpsUrl = chart.HttpsUrl,
        DnsHost = chart.DnsHost,
        DnsServer = chart.DnsServer,
        JitterHost = chart.JitterHost,
        JitterPort = chart.JitterPort,
        HistoryCapacity = chart.Monitor.History.Capacity,
        ShowHttpsPhases = chart.ShowHttpsPhases
    };

    private static ChartGroupSettings ToGroupSettings(ProbeGroup group) => new()
    {
        Name = group.Name,
        ColourHex = group.ColourHex,
        PixelSize = group.PixelSize,
        TitleFontFamily = group.TitleFontFamily,
        TitleFontSize = group.TitleFontSize,
        TitleFontBold = group.TitleFontBold,
        TitleRightToLeft = group.TitleRightToLeft,
        TitleAlignment = group.TitleAlignment,
        ShowGrid = group.ShowGrid,
        ShowHeatmapCharts = group.ShowHeatmapCharts,
        ShowSpikeCharts = group.ShowSpikeCharts,
        ShowBarCharts = group.ShowBarCharts,
        ColourScale = group.SelectedColourScale,
        HttpsColourMetric = group.SelectedHttpsMetric,
        ChartLayoutMode = group.ChartLayoutMode,
        ProbeKind = group.SelectedProbe,
        Charts = group.Charts.Select(ToChartSettings).ToList()
    };

    private static void ApplyChartSettings(ProbeChart chart, ChartSettings chartSettings, int capacity)
    {
        chart.Monitor.History.Resize(capacity);
        chart.HistoryCapacityText = capacity.ToString();
        chart.Name = chartSettings.Name ?? string.Empty;
        chart.Address = string.IsNullOrWhiteSpace(chartSettings.Address) ? "127.0.0.1" : chartSettings.Address.Trim();
        chart.TcpHost = string.IsNullOrWhiteSpace(chartSettings.TcpHost) ? "127.0.0.1" : chartSettings.TcpHost.Trim();
        chart.TcpPort = chartSettings.TcpPort is >= 1 and <= 65535 ? chartSettings.TcpPort : 80;
        chart.HttpsUrl = string.IsNullOrWhiteSpace(chartSettings.HttpsUrl) ? "https://example.com/" : chartSettings.HttpsUrl;
        chart.DnsHost = string.IsNullOrWhiteSpace(chartSettings.DnsHost) ? "example.com" : chartSettings.DnsHost;
        chart.DnsServer = chartSettings.DnsServer ?? string.Empty;
        chart.JitterHost = string.IsNullOrWhiteSpace(chartSettings.JitterHost) ? "127.0.0.1" : chartSettings.JitterHost;
        chart.JitterPort = chartSettings.JitterPort is >= 1 and <= 65535 ? chartSettings.JitterPort : 5060;
        chart.ShowHttpsPhases = chartSettings.ShowHttpsPhases;
        chart.SelectedProbe = Enum.IsDefined(chartSettings.ProbeKind) ? chartSettings.ProbeKind : ProbeKind.Ping;
    }

    [RelayCommand]
    private void OpenChartSettings(ProbeChart? chart)
    {
        if (chart is null || chart.IsDisposed)
            return;

        var window = new ProbeSettingsWindow
        {
            DataContext = chart,
            Owner = System.Windows.Application.Current.MainWindow
        };
        window.ShowDialog();
    }

    public void WireChartPublic(ProbeChart chart) => WireChart(chart);

    private void WireChart(ProbeChart chart)
    {
        chart.Monitor.SampleReceived += (_, sample) => _dispatcher.Invoke(() =>
        {
            if (_disposed)
                return;
            chart.HistoryVersion++;
            var thresholdExceeded = LatencyThresholdMilliseconds > 0 && sample.IsSuccess && sample.LatencyMilliseconds.HasValue && sample.LatencyMilliseconds.Value > LatencyThresholdMilliseconds;
            chart.HasError = !sample.IsSuccess || thresholdExceeded;
            chart.StatusMessage = !sample.IsSuccess
                ? $"{sample.Error}".Trim()
                : thresholdExceeded
                    ? $"Latency {sample.LatencyMilliseconds:F1} ms above threshold {LatencyThresholdMilliseconds} ms"
                    : "OK";
        });
        chart.Monitor.StateChanged += (_, _) => _dispatcher.Invoke(() =>
        {
            if (_disposed)
                return;
            chart.IsRunning = chart.Monitor.IsRunning;
        });
    }

    private void SortCharts()
    {
        if (Charts.Count <= 1)
            return;

        var primary = Charts[0];
        var rest = Charts.Skip(1).ToList();

        rest = ChartSortMode switch
        {
            ChartSortMode.Name => rest.OrderBy(c => c.DisplayName).ToList(),
            ChartSortMode.IpAddress => rest.OrderBy(c => c.Target).ToList(),
            ChartSortMode.ProbeType => rest.OrderBy(c => c.SelectedProbe).ThenBy(c => c.Target).ToList(),
            _ => rest
        };

        Charts.Clear();
        Charts.Add(primary);
        foreach (var chart in rest)
            Charts.Add(chart);
    }


    private async Task StopAsync()
    {
        try
        {
            foreach (var chart in Charts)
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
        {
            chart.Monitor.History.Clear();
            chart.StatusMessage = "Ready";
            chart.HasError = false;
        }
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

            if (PrimaryChart is { } primaryChart)
            {
                primaryChart.HistoryVersion++;
                var thresholdExceeded = LatencyThresholdMilliseconds > 0 && sample.IsSuccess && sample.LatencyMilliseconds.HasValue && sample.LatencyMilliseconds.Value > LatencyThresholdMilliseconds;
                primaryChart.HasError = !sample.IsSuccess || thresholdExceeded;
                primaryChart.StatusMessage = !sample.IsSuccess
                    ? $"{sample.Error}".Trim()
                    : thresholdExceeded
                        ? $"Latency {sample.LatencyMilliseconds:F1} ms above threshold {LatencyThresholdMilliseconds} ms"
                        : "OK";
            }

            CurrentValue = FormatCurrentValue(sample);
            var globalThresholdExceeded = LatencyThresholdMilliseconds > 0 && sample.IsSuccess && sample.LatencyMilliseconds.HasValue && sample.LatencyMilliseconds.Value > LatencyThresholdMilliseconds;
            HasStatusError = !sample.IsSuccess || globalThresholdExceeded;
            StatusMessage = !sample.IsSuccess
                ? $"{CurrentValue} {sample.Error}".Trim()
                : globalThresholdExceeded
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

            if (PrimaryChart is { } primaryChart)
            {
                primaryChart.IsRunning = primaryChart.Monitor.IsRunning;
            }

            UpdateChartRunningState();

            if (!HasStatusError)
                StatusMessage = IsRunning ? $"Probing {DescribeCurrentTarget()}" : "Ready";
        });
    }

    public string CurrentProbeTarget => DescribeCurrentTarget();

    private string DescribeCurrentTarget()
    {
        var primary = PrimaryChart;
        return SelectedProbe switch
        {
            ProbeKind.Ping => (primary?.Address ?? "127.0.0.1").Trim(),
            ProbeKind.Tcp => $"{(primary?.TcpHost ?? "127.0.0.1").Trim()}:{(primary?.TcpPort ?? 80)}",
            ProbeKind.Https => (primary?.HttpsUrl ?? "https://example.com/").Trim(),
            ProbeKind.Dns => string.IsNullOrWhiteSpace(primary?.DnsServer) ? (primary?.DnsHost ?? "example.com").Trim() : $"{(primary?.DnsHost ?? "example.com").Trim()} via {(primary?.DnsServer ?? string.Empty).Trim()}",
            ProbeKind.Jitter => $"{(primary?.JitterHost ?? "127.0.0.1").Trim()}:{(primary?.JitterPort ?? 5060)}",
            _ => "127.0.0.1"
        };
    }

    private void BumpChartVersions()
    {
        foreach (var chart in Charts)
            chart.HistoryVersion++;
    }

    private static void CopyChartConfiguration(ProbeChart target, ProbeChart source)
    {
        target.SelectedProbe = source.SelectedProbe;
        target.Address = source.Address;
        target.TcpHost = source.TcpHost;
        target.TcpPort = source.TcpPort;
        target.HttpsUrl = source.HttpsUrl;
        target.DnsHost = source.DnsHost;
        target.DnsServer = source.DnsServer;
        target.JitterHost = source.JitterHost;
        target.JitterPort = source.JitterPort;
    }

    private void ResizeHistory(int capacity)
    {
        foreach (var chart in Charts)
        {
            chart.Monitor.History.Resize(capacity);
            chart.HistoryCapacityText = capacity.ToString();
            chart.HistoryVersion++;
        }
        HistoryCapacity = capacity;
        HistoryCapacityText = capacity.ToString();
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
        _tabLoopTimer.Stop();
        _metricsServer.Dispose();
        _probeMonitor.SampleReceived -= OnSampleReceived;
        _probeMonitor.StateChanged -= OnStateChanged;
        foreach (var group in Groups)
        {
            foreach (var chart in group.Charts)
            {
                chart.Monitor.StopAsync().GetAwaiter().GetResult();
                chart.Dispose();
            }
        }
    }
}