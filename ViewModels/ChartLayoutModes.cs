namespace VisualPing.ViewModels;

public enum ChartLayoutMode
{
    Auto,
    Horizontal,
    Vertical,
    Tiled
}

public enum ChartSortMode
{
    None,
    Name,
    IpAddress,
    ProbeType,
    LastPing
}

/// <summary>Where the tab bar sits: above the charts, or in a side panel.</summary>
public enum TabPlacement
{
    Top,
    Left,
    Right
}