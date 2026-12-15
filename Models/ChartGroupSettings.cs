using System.Windows;
using VisualPing.ViewModels;

namespace VisualPing.Models;

public sealed class ChartGroupSettings
{
    public string Name { get; set; } = string.Empty;
    /// <summary>Name of the tab group this tab belongs to. Empty in files saved before groups existed.</summary>
    public string TabGroup { get; set; } = string.Empty;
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
    public string TitleFontFamily { get; set; } = "Segoe UI";
    public double TitleFontSize { get; set; } = 11;
    public bool TitleFontBold { get; set; } = true;
    public bool TitleRightToLeft { get; set; }
    public HorizontalAlignment TitleAlignment { get; set; } = HorizontalAlignment.Left;

    public List<ChartSettings> Charts { get; set; } = new();
}
