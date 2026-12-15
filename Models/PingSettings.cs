using System.Windows;
using VisualPing.ViewModels;

namespace VisualPing.Models;

public sealed class PingSettings
{
    public string Address { get; set; } = "127.0.0.1";
    public int IntervalMilliseconds { get; set; } = 1000;
    public int TimeoutMilliseconds { get; set; } = 1000;
    public int HistoryCapacity { get; set; } = 50000;
    public bool AutoStart { get; set; }
    public bool ShowGrid { get; set; } = true;
    public bool ShowHeatmapCharts { get; set; } = true;
    public bool ShowSpikeCharts { get; set; }
    public bool ShowBarCharts { get; set; }
    public bool EnableHttpEndpoint { get; set; }
    public int HttpEndpointPort { get; set; } = 9090;
    public bool AlwaysOnTop { get; set; }
    public TabPlacement TabPlacement { get; set; } = TabPlacement.Top;
    public bool ShowTabsInFullScreen { get; set; } = true;
    public bool TabLoopEnabled { get; set; }
    public int TabLoopSeconds { get; set; } = 10;
    public int SortTimeoutSeconds { get; set; } = 30;
    public int PixelSize { get; set; } = 4;
    public int LatencyThresholdMilliseconds { get; set; }
    public string TitleFontFamily { get; set; } = "Segoe UI";
    public double TitleFontSize { get; set; } = 11;
    public bool TitleFontBold { get; set; } = true;
    public bool TitleRightToLeft { get; set; }
    public HorizontalAlignment TitleAlignment { get; set; } = HorizontalAlignment.Left;

    public string SqlServer { get; set; } = "localhost";
    public string SqlDatabase { get; set; } = string.Empty;
    public int SqlAuthMode { get; set; }
    public string SqlUserName { get; set; } = string.Empty;
    public string SqlPassword { get; set; } = string.Empty;
    public bool SqlTrustServerCertificate { get; set; } = true;
    public string SqlQuery { get; set; } = string.Empty;

    public ProbeKind LastProbe { get; set; } = ProbeKind.Ping;
    public HttpsColorMetric HttpsColorMetric { get; set; } = HttpsColorMetric.Total;
    public ColourScale ColourScale { get; set; } = ColourScale.Default;
    public bool ShowHttpsPhases { get; set; }
    public string TcpHost { get; set; } = "127.0.0.1";
    public int TcpPort { get; set; } = 80;
    public string HttpsUrl { get; set; } = "https://example.com/";
    public string DnsHost { get; set; } = "example.com";
    public string DnsServer { get; set; } = string.Empty;
    public string JitterHost { get; set; } = "127.0.0.1";
    public int JitterPort { get; set; } = 5060;

    /// <summary>All charts, flat. Kept so older builds still find charts.</summary>
    public List<ChartSettings> Charts { get; set; } = new();

    /// <summary>Tabs. Empty in files written before tabs existed.</summary>
    public List<ChartGroupSettings> Groups { get; set; } = new();

    /// <summary>Tab group names, in order. Empty in files written before groups existed.</summary>
    public List<string> TabGroups { get; set; } = new();
}
