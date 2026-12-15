using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;
using System.Windows;
using VisualPing.Models;

namespace VisualPing.ViewModels;

/// <summary>
/// One tab: a name, a colour, its own display settings and its own chart list.
/// </summary>
public sealed partial class ProbeGroup : ObservableObject
{
    public static IReadOnlyList<string> Colours { get; } = new[]
    {
        "#64748B", // slate
        "#3B82F6", // blue
        "#22C55E", // green
        "#F59E0B", // amber
        "#EF4444", // red
        "#A855F7", // violet
        "#06B6D4", // cyan
        "#F43F5E"  // rose
    };

    public ObservableCollection<ProbeChart> Charts { get; } = new();

    [ObservableProperty] private string _name = "Tab 1";
    [ObservableProperty] private string _colourHex = Colours[0];
    [ObservableProperty] private bool _isEditing;
    [ObservableProperty] private TabGroup? _tabGroup;

    [ObservableProperty] private int _pixelSize = 4;
    [ObservableProperty] private string _titleFontFamily = "Segoe UI";
    [ObservableProperty] private double _titleFontSize = 11;
    [ObservableProperty] private bool _titleFontBold = true;
    [ObservableProperty] private bool _titleRightToLeft;
    [ObservableProperty] private HorizontalAlignment _titleAlignment = HorizontalAlignment.Left;
    [ObservableProperty] private bool _showGrid = true;
    [ObservableProperty] private bool _showHeatmapCharts = true;
    [ObservableProperty] private bool _showSpikeCharts;
    [ObservableProperty] private bool _showBarCharts;
    [ObservableProperty] private ColourScale _selectedColourScale = ColourScale.Default;
    [ObservableProperty] private HttpsColorMetric _selectedHttpsMetric = HttpsColorMetric.Total;
    [ObservableProperty] private ChartLayoutMode _chartLayoutMode = ChartLayoutMode.Auto;
    [ObservableProperty] private ProbeKind _selectedProbe = ProbeKind.Ping;

    public ProbeGroup()
    {
        Charts.CollectionChanged += (_, _) => OnPropertyChanged(nameof(ChartCountText));
    }

    public string ChartCountText => Charts.Count.ToString();
}
