using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using VisualPing.Controls;
using VisualPing.ViewModels;

namespace VisualPing;

public partial class MainWindow : Window
{
    private readonly MainWindowViewModel _viewModel;
    private Point _dragStart;
    private bool _isDragCandidate;

    public MainWindow(MainWindowViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;
        _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        UpdateChartsPanel(_viewModel.ChartLayoutMode);
        graphHost.MouseLeftButtonDown += PingGraph_MouseLeftButtonDown;
        graphHost.MouseMove += PingGraph_MouseMove;
        graphHost.MouseLeftButtonUp += PingGraph_MouseLeftButtonUp;
        UpdateLayout(Width);
        UpdateTitle();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs eventArguments)
    {
        await _viewModel.InitializeAsync();
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs eventArguments)
    {
        UpdateLayout(eventArguments.NewSize.Width);
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs eventArguments)
    {
        if (eventArguments.PropertyName == nameof(MainWindowViewModel.IsPureDisplay))
        {
            _isDragCandidate = false;
            if (graphHost.IsMouseCaptured)
                graphHost.ReleaseMouseCapture();
            UpdateLayout(Width);
        }
        if (eventArguments.PropertyName == nameof(MainWindowViewModel.ChartLayoutMode))
        {
            UpdateChartsPanel(_viewModel.ChartLayoutMode);
            UpdateLayout(Width);
        }
        UpdateTitle();
    }

    private void UpdateTitle()
    {
        Title = _viewModel.IsPureDisplay
            ? $"Visual Ping Monitor - {_viewModel.CurrentProbeTarget}"
            : "Visual Ping Monitor";
    }

    private void PingGraph_MouseLeftButtonDown(object sender, MouseButtonEventArgs eventArguments)
    {
        if (eventArguments.ClickCount == 2)
        {
            _viewModel.TogglePureDisplayCommand.Execute(null);
            eventArguments.Handled = true;
            return;
        }

        if (!_viewModel.IsPureDisplay)
            return;

        _dragStart = eventArguments.GetPosition(this);
        _isDragCandidate = true;
        graphHost.CaptureMouse();
    }

    private void PingGraph_MouseMove(object sender, MouseEventArgs eventArguments)
    {
        if (!_viewModel.IsPureDisplay || !_isDragCandidate || eventArguments.LeftButton != MouseButtonState.Pressed)
            return;

        var position = eventArguments.GetPosition(this);
        if (Math.Abs(position.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(position.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        _isDragCandidate = false;
        graphHost.ReleaseMouseCapture();
        DragMove();
    }

    private void PingGraph_MouseLeftButtonUp(object sender, MouseButtonEventArgs eventArguments)
    {
        _isDragCandidate = false;
        if (graphHost.IsMouseCaptured)
            graphHost.ReleaseMouseCapture();
    }

    private void UpdateChartsPanel(VisualPing.ViewModels.ChartLayoutMode mode)
    {
        if (chartsItemsControl is null)
            return;

        System.Type panelType;
        if (mode == VisualPing.ViewModels.ChartLayoutMode.Tiled)
        {
            panelType = typeof(System.Windows.Controls.WrapPanel);
        }
        else
        {
            panelType = typeof(System.Windows.Controls.Primitives.UniformGrid);
        }

        var factory = new System.Windows.FrameworkElementFactory(panelType);

        if (mode == VisualPing.ViewModels.ChartLayoutMode.Tiled)
        {
            factory.SetValue(System.Windows.Controls.WrapPanel.ItemWidthProperty, 200.0);
            factory.SetValue(System.Windows.Controls.WrapPanel.ItemHeightProperty, 140.0);
        }

        if (mode == VisualPing.ViewModels.ChartLayoutMode.Horizontal)
        {
            factory.SetValue(System.Windows.Controls.Primitives.UniformGrid.RowsProperty, 1);
            factory.SetBinding(System.Windows.Controls.Primitives.UniformGrid.ColumnsProperty,
                new Binding("Charts.Count") { Source = _viewModel });
        }
        else if (mode == VisualPing.ViewModels.ChartLayoutMode.Vertical)
        {
            factory.SetValue(System.Windows.Controls.Primitives.UniformGrid.ColumnsProperty, 1);
            factory.SetBinding(System.Windows.Controls.Primitives.UniformGrid.RowsProperty,
                new Binding("Charts.Count") { Source = _viewModel });
        }
        else if (mode == VisualPing.ViewModels.ChartLayoutMode.Auto)
        {
            var converter = new AutoGridDimensionConverter();
            factory.SetBinding(System.Windows.Controls.Primitives.UniformGrid.ColumnsProperty,
                new Binding("Charts.Count") { Source = _viewModel, Converter = converter, ConverterParameter = "columns" });
            factory.SetBinding(System.Windows.Controls.Primitives.UniformGrid.RowsProperty,
                new Binding("Charts.Count") { Source = _viewModel, Converter = converter, ConverterParameter = "rows" });
        }

        var template = new System.Windows.Controls.ItemsPanelTemplate { VisualTree = factory };
        chartsItemsControl.ItemsPanel = template;
    }

    private void UpdateLayout(double width)
    {
        var isPureDisplay = _viewModel.IsPureDisplay;
        var isCompact = width < 900;
        var chromeVisibility = isPureDisplay ? Visibility.Collapsed : Visibility.Visible;

        MinWidth = isPureDisplay ? 200 : 420;
        MinHeight = isPureDisplay ? 160 : 520;
        headerBorder.Visibility = chromeVisibility;
        tabBar.Visibility = chromeVisibility;
        windowLayout.RowDefinitions[0].Height = isPureDisplay ? new GridLength(0) : GridLength.Auto;
        windowLayout.RowDefinitions[1].Height = isPureDisplay ? new GridLength(0) : GridLength.Auto;
        windowLayout.RowDefinitions[2].Height = new GridLength(1, GridUnitType.Star);
        windowLayout.RowDefinitions[3].Height = new GridLength(0);
        windowLayout.RowDefinitions[4].Height = new GridLength(0);

        var isTiled = _viewModel.ChartLayoutMode == VisualPing.ViewModels.ChartLayoutMode.Tiled;
        contentScroll.VerticalScrollBarVisibility = !isPureDisplay && (isCompact || isTiled)
            ? ScrollBarVisibility.Auto
            : ScrollBarVisibility.Disabled;
        contentGrid.Margin = isPureDisplay ? new Thickness(0) : new Thickness(20);
        contentGrid.ColumnDefinitions[1].Width = !isPureDisplay && !isCompact ? new GridLength(240) : new GridLength(0);
        contentGrid.RowDefinitions[0].Height = !isPureDisplay && isCompact
            ? GridLength.Auto
            : new GridLength(1, GridUnitType.Star);
        contentGrid.RowDefinitions[1].Height = !isPureDisplay && isCompact ? GridLength.Auto : new GridLength(0);

        Grid.SetColumn(graphHost, 0);
        Grid.SetColumnSpan(graphHost, isPureDisplay || isCompact ? 2 : 1);
        graphHost.Height = !isPureDisplay && isCompact ? 260 : double.NaN;
        graphHost.MinHeight = isPureDisplay ? 0 : 160;
        graphHost.Margin = isPureDisplay ? new Thickness(0) : new Thickness(0, 0, 10, 0);
        graphHost.BorderThickness = isPureDisplay ? new Thickness(0) : new Thickness(1);
        graphHost.CornerRadius = new CornerRadius(isPureDisplay ? 0 : 10);

        sideScroll.Visibility = isPureDisplay ? Visibility.Collapsed : Visibility.Visible;
        Grid.SetRow(sideScroll, !isPureDisplay && isCompact ? 1 : 0);
        Grid.SetColumn(sideScroll, !isPureDisplay && isCompact ? 0 : 1);
        Grid.SetColumnSpan(sideScroll, !isPureDisplay && isCompact ? 2 : 1);
        sideScroll.Margin = !isPureDisplay && isCompact ? new Thickness(0, 12, 0, 0) : new Thickness(0);

        graphHost.Cursor = isPureDisplay ? Cursors.SizeAll : Cursors.Arrow;
    }

    private void ChartHeatmap_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            _viewModel.TogglePureDisplayCommand.Execute(null);
            e.Handled = true;
            return;
        }

        var heatmap = (FrameworkElement)sender;
        chartPopup.PlacementTarget = heatmap;
        chartPopup.IsOpen = true;
        e.Handled = true;
    }

    private void Window_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!chartPopup.IsOpen)
            return;

        var popupRoot = chartPopup.Child as DependencyObject;
        if (popupRoot is not null && IsDescendantOf(e.OriginalSource as DependencyObject, popupRoot))
            return;

        // Keep the popup open when clicking the same heatmap again.
        var heatmap = FindHeatmapAncestor(e.OriginalSource as DependencyObject);
        if (heatmap is not null && heatmap == chartPopup.PlacementTarget)
            return;

        // Close first; a heatmap click reopens the popup in its own handler.
        chartPopup.IsOpen = false;
        chartPopup.PlacementTarget = null;
    }

    private static bool IsDescendantOf(DependencyObject? node, DependencyObject? ancestor)
    {
        while (node is not null)
        {
            if (node == ancestor)
                return true;
            node = VisualTreeHelper.GetParent(node);
        }
        return false;
    }

    private static ProbeHeatmapControl? FindHeatmapAncestor(DependencyObject? node)
    {
        while (node is not null)
        {
            if (node is ProbeHeatmapControl heatmap)
                return heatmap;
            node = VisualTreeHelper.GetParent(node);
        }
        return null;
    }

    private void TabHeader_MouseLeftButtonDown(object sender, MouseButtonEventArgs eventArguments)
    {
        if (eventArguments.ClickCount != 2)
            return;

        if (sender is not FrameworkElement { DataContext: ProbeGroup group })
            return;

        group.IsEditing = true;
        eventArguments.Handled = true;

        Dispatcher.BeginInvoke(new Action(() =>
        {
            var box = FindDescendant<TextBox>(sender as DependencyObject);
            if (box is null)
                return;

            box.Focus();
            box.SelectAll();
        }), DispatcherPriority.Input);
    }

    private void TabName_KeyDown(object sender, KeyEventArgs eventArguments)
    {
        if (sender is not FrameworkElement { DataContext: ProbeGroup group })
            return;

        if (eventArguments.Key == Key.Enter)
        {
            group.IsEditing = false;
            eventArguments.Handled = true;
        }
        else if (eventArguments.Key == Key.Escape)
        {
            group.IsEditing = false;
            eventArguments.Handled = true;
        }
    }

    private void TabName_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs eventArguments)
    {
        if (sender is FrameworkElement { DataContext: ProbeGroup group })
            group.IsEditing = false;
    }

    private static T? FindDescendant<T>(DependencyObject? node) where T : DependencyObject
    {
        if (node is null)
            return null;

        var count = VisualTreeHelper.GetChildrenCount(node);
        for (var index = 0; index < count; index++)
        {
            var child = VisualTreeHelper.GetChild(node, index);
            if (child is T match)
                return match;

            var found = FindDescendant<T>(child);
            if (found is not null)
                return found;
        }

        return null;
    }

    private void ExpandAllMonitors_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Normal;
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
    }

    protected override void OnClosed(EventArgs eventArguments)
    {
        _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
        _viewModel.Dispose();
        base.OnClosed(eventArguments);
    }
}

public class ChartSortModeToTextConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        if (value is ViewModels.ChartSortMode mode)
        {
            return mode switch
            {
                ViewModels.ChartSortMode.None => "None",
                ViewModels.ChartSortMode.Name => "Name",
                ViewModels.ChartSortMode.IpAddress => "IP Address",
                ViewModels.ChartSortMode.ProbeType => "Probe type",
                _ => value.ToString() ?? string.Empty
            };
        }
        return value?.ToString() ?? string.Empty;
    }

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        => throw new System.NotSupportedException();
}

public class HexToBrushConverter : System.Windows.Data.IValueConverter
{
    private static readonly Dictionary<string, SolidColorBrush> Cache = new(StringComparer.OrdinalIgnoreCase);

    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        var hex = value as string ?? string.Empty;
        if (Cache.TryGetValue(hex, out var brush))
            return brush;

        try
        {
            var colour = (Color)ColorConverter.ConvertFromString(hex);
            brush = new SolidColorBrush(colour);
            brush.Freeze();
        }
        catch (FormatException)
        {
            brush = Brushes.SlateGray;
        }

        Cache[hex] = brush;
        return brush;
    }

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        => throw new System.NotSupportedException();
}

public class MsToSecondsConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        if (value is int ms)
            return $"{ms / 1000}s";
        return value;
    }

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        => throw new System.NotSupportedException();
}

public class AutoGridDimensionConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        var count = value is int i && i > 0 ? i : 1;
        var columns = (int)Math.Ceiling(Math.Sqrt(count));
        var rows = (int)Math.Ceiling((double)count / columns);
        return (parameter as string) == "rows" ? rows : columns;
    }

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        => throw new System.NotSupportedException();
}
