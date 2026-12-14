using VisualPing.ViewModels;

namespace VisualPing.Models;

public sealed class ChartGroupSettings
{
    public string Name { get; set; } = string.Empty;
    public string ColourHex { get; set; } = "#64748B";
    public int PixelSize { get; set; } = 4;
    public bool ShowGrid { get; set; } = true;
    public bool ShowHeatmapCharts { get; set; } = true;
    public bool ShowSpikeCharts { get; set; }
    public bool ShowBarCharts { get; set; }
    public ColourScale ColourScale { get; set; } = ColourScale.Default;
    public HttpsColorMetric HttpsColourMetric { get; set; } = HttpsColorMetric.Total;
    public ChartLayoutMode ChartLayoutMode { get; set; } = ChartLayoutMode.Auto;
    public ProbeKind ProbeKind { get; set; } = ProbeKind.Ping;

    public List<ChartSettings> Charts { get; set; } = new();
}
