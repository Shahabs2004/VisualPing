using System.Collections.ObjectModel;
using System.Collections.Specialized;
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
    private ProbeChart? _popupChart;
    private FrameworkElement? _popupTarget;
    private ObservableCollection<ProbeChart>? _watchedCharts;
    private ProbeGroup? _draggedTab;
    private Point _tabDragStart;
    private string? _renamingTabOriginal;
    private string? _renamingTabGroupOriginal;
    private ProbeChart? _draggedChart;
    private Point _chartDragStart;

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
        graphHost.PreviewMouseLeftButtonDown += GraphHost_PreviewMouseLeftButtonDown;
        graphHost.PreviewMouseMove += GraphHost_PreviewMouseMove;
        graphHost.PreviewMouseLeftButtonUp += GraphHost_PreviewMouseLeftButtonUp;
        WatchSelectedCharts();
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
        RepositionChartPopup();
    }

    private void RepositionChartPopup()
    {
        if (chartPopup.Visibility != Visibility.Visible)
            return;

        Dispatcher.BeginInvoke(new Action(PositionChartPopup), DispatcherPriority.Loaded);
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
        if (eventArguments.PropertyName == nameof(MainWindowViewModel.TabPlacement) ||
            eventArguments.PropertyName == nameof(MainWindowViewModel.ShowTabsInFullScreen))
        {
            UpdateLayout(Width);
        }
        if (eventArguments.PropertyName == nameof(MainWindowViewModel.Charts))
        {
            WatchSelectedCharts();
            if (_popupChart is not null && !_viewModel.Charts.Contains(_popupChart))
                CloseChartPopup();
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
        // Clicks inside the detail card must not resize the window or drag it.
        if (chartPopup.Visibility == Visibility.Visible &&
            IsDescendantOf(eventArguments.OriginalSource as DependencyObject, chartPopup))
            return;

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

    private void GraphHost_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs eventArguments)
    {
        if (_viewModel.IsPureDisplay || eventArguments.ClickCount != 1)
        {
            _draggedChart = null;
            return;
        }

        var chart = FindChartAncestor(eventArguments.OriginalSource as DependencyObject)?.DataContext as ProbeChart;
        if (chart is null)
        {
            _draggedChart = null;
            return;
        }

        _draggedChart = chart;
        _chartDragStart = eventArguments.GetPosition(this);
    }

    private void GraphHost_PreviewMouseMove(object sender, MouseEventArgs eventArguments)
    {
        if (_draggedChart is null || eventArguments.LeftButton != MouseButtonState.Pressed)
            return;

        var position = eventArguments.GetPosition(this);
        if (Math.Abs(position.X - _chartDragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(position.Y - _chartDragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        var chart = _draggedChart;
        _draggedChart = null;
        DragDrop.DoDragDrop(graphHost, chart, DragDropEffects.Move);
    }

    private void GraphHost_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs eventArguments)
    {
        _draggedChart = null;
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

        MinWidth = isPureDisplay ? 200 : 420;
        MinHeight = isPureDisplay ? 160 : 520;
        headerBorder.Visibility = isPureDisplay ? Visibility.Collapsed : Visibility.Visible;
        windowLayout.RowDefinitions[0].Height = isPureDisplay ? new GridLength(0) : GridLength.Auto;
        windowLayout.RowDefinitions[2].Height = new GridLength(1, GridUnitType.Star);
        windowLayout.RowDefinitions[3].Height = new GridLength(0);
        windowLayout.RowDefinitions[4].Height = new GridLength(0);
        UpdateTabBar();

        var isTiled = _viewModel.ChartLayoutMode == VisualPing.ViewModels.ChartLayoutMode.Tiled;
        contentScroll.VerticalScrollBarVisibility = !isPureDisplay && (isCompact || isTiled)
            ? ScrollBarVisibility.Auto
            : ScrollBarVisibility.Disabled;
        contentGrid.Margin = new Thickness(0);
        contentGrid.RowDefinitions[0].Height = !isPureDisplay && isCompact
            ? GridLength.Auto
            : new GridLength(1, GridUnitType.Star);
        contentGrid.RowDefinitions[1].Height = !isPureDisplay && isCompact ? GridLength.Auto : new GridLength(0);

        Grid.SetColumn(graphHost, 0);
        Grid.SetColumnSpan(graphHost, 1);
        graphHost.Height = !isPureDisplay && isCompact ? 260 : double.NaN;
        graphHost.MinHeight = isPureDisplay ? 0 : 160;
        graphHost.Margin = new Thickness(0);
        graphHost.BorderThickness = new Thickness(0);
        graphHost.CornerRadius = new CornerRadius(0);

        graphHost.Cursor = isPureDisplay ? Cursors.SizeAll : Cursors.Arrow;
    }

    private void UpdateTabBar()
    {
        var placement = _viewModel.TabPlacement;
        var show = !_viewModel.IsPureDisplay || _viewModel.ShowTabsInFullScreen;
        tabBar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;

        tabsControl.TabStripPlacement = placement switch
        {
            TabPlacement.Left => Dock.Left,
            TabPlacement.Right => Dock.Right,
            _ => Dock.Top
        };

        var isTop = placement == TabPlacement.Top;

        leftTabColumn.Width = new GridLength(0);
        rightTabColumn.Width = new GridLength(0);
        Grid.SetRow(tabBar, 1);
        Grid.SetRowSpan(tabBar, 1);
        Grid.SetColumn(tabBar, 0);
        Grid.SetColumnSpan(tabBar, 3);
        windowLayout.RowDefinitions[1].Height = GridLength.Auto;
        tabBar.Width = double.NaN;

        if (isTop)
            return;

        // Side panel: the tab bar sits beside the charts, under the header.
        Grid.SetColumnSpan(tabBar, 1);
        Grid.SetRowSpan(tabBar, 2);
        windowLayout.RowDefinitions[1].Height = new GridLength(0);
        tabBar.Width = 220;

        if (placement == TabPlacement.Left)
        {
            Grid.SetColumn(tabBar, 0);
            leftTabColumn.Width = GridLength.Auto;
        }
        else
        {
            Grid.SetColumn(tabBar, 2);
            rightTabColumn.Width = GridLength.Auto;
        }
    }

    private void ChartHeatmap_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            CloseChartPopup();
            _viewModel.TogglePureDisplayCommand.Execute(null);
            e.Handled = true;
            return;
        }

        var target = (FrameworkElement)sender;
        if (!ReferenceEquals(target, _popupTarget))
            CloseChartPopup();

        _popupTarget = target;
        _popupChart = target.DataContext as ProbeChart;
        stateHistoryPanel.Visibility = Visibility.Collapsed;
        chartPopup.DataContext = _popupChart;
        chartPopupScroll.MaxHeight = Math.Max(120, graphHost.ActualHeight - 20);
        chartPopup.Visibility = Visibility.Visible;
        chartPopup.UpdateLayout();
        PositionChartPopup();
        e.Handled = true;
    }

    /// <summary>Places the detail card inside the graph area, next to the clicked tile.</summary>
    private void PositionChartPopup()
    {
        if (chartPopup.Visibility != Visibility.Visible || _popupTarget is null)
            return;

        var areaWidth = graphHost.ActualWidth;
        var areaHeight = graphHost.ActualHeight;
        if (areaWidth <= 0 || areaHeight <= 0)
            return;

        chartPopupScroll.MaxHeight = Math.Max(120, areaHeight - 20);
        chartPopup.Measure(new Size(areaWidth, areaHeight));

        var popupWidth = chartPopup.ActualWidth > 0 ? chartPopup.ActualWidth : chartPopup.DesiredSize.Width;
        var popupHeight = chartPopup.ActualHeight > 0 ? chartPopup.ActualHeight : chartPopup.DesiredSize.Height;

        const double gap = 6;
        var tileTop = _popupTarget.TranslatePoint(new Point(0, 0), graphHost);
        var tileBottom = _popupTarget.TranslatePoint(new Point(0, _popupTarget.ActualHeight), graphHost);

        var left = tileTop.X + 4;
        var top = tileBottom.Y + gap;
        if (top + popupHeight > areaHeight - gap)
            top = tileTop.Y - popupHeight - gap;

        // Keep the whole card inside the graph area.
        left = Math.Max(gap, Math.Min(left, areaWidth - popupWidth - gap));
        top = Math.Max(gap, Math.Min(top, areaHeight - popupHeight - gap));

        chartPopup.Margin = new Thickness(left, top, 0, 0);
    }

    private void StateHistory_Click(object sender, RoutedEventArgs e)
    {
        stateHistoryPanel.Visibility = stateHistoryPanel.Visibility == Visibility.Visible
            ? Visibility.Collapsed
            : Visibility.Visible;
        chartPopup.UpdateLayout();
        PositionChartPopup();
    }

    private void CloseChartPopup()
    {
        stateHistoryPanel.Visibility = Visibility.Collapsed;
        chartPopup.Visibility = Visibility.Collapsed;
        chartPopup.DataContext = null;
        _popupChart = null;
        _popupTarget = null;
    }

    private void WatchSelectedCharts()
    {
        if (_watchedCharts is not null)
            ((INotifyCollectionChanged)_watchedCharts).CollectionChanged -= SelectedCharts_CollectionChanged;

        _watchedCharts = _viewModel.Charts;
        if (_watchedCharts is not null)
            ((INotifyCollectionChanged)_watchedCharts).CollectionChanged += SelectedCharts_CollectionChanged;
    }

    private void SelectedCharts_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_popupChart is not null && !_viewModel.Charts.Contains(_popupChart))
            CloseChartPopup();
    }

    private void Window_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (chartPopup.Visibility != Visibility.Visible)
            return;

        if (IsDescendantOf(e.OriginalSource as DependencyObject, chartPopup))
            return;

        // Keep the popup open when clicking the same chart again.
        var target = FindChartAncestor(e.OriginalSource as DependencyObject);
        if (target is not null && ReferenceEquals(target, _popupTarget))
            return;

        // Close first; a heatmap click reopens the popup in its own handler.
        CloseChartPopup();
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

    private static FrameworkElement? FindChartAncestor(DependencyObject? node)
    {
        while (node is not null)
        {
            if (node is ProbeHeatmapControl or LatencyLineChartControl or LatencyBarChartControl)
                return (FrameworkElement)node;
            node = VisualTreeHelper.GetParent(node);
        }
        return null;
    }

    private void TabsControl_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs eventArguments)
    {
        if (eventArguments.ClickCount == 2 || IsInsideButton(eventArguments.OriginalSource as DependencyObject))
        {
            _draggedTab = null;
            return;
        }

        var group = FindProbeGroup(eventArguments.OriginalSource as DependencyObject);
        if (group is null || group.IsEditing)
        {
            _draggedTab = null;
            return;
        }

        _draggedTab = group;
        _tabDragStart = eventArguments.GetPosition(this);
    }

    private void TabsControl_PreviewMouseMove(object sender, MouseEventArgs eventArguments)
    {
        if (_draggedTab is null || eventArguments.LeftButton != MouseButtonState.Pressed)
            return;

        var position = eventArguments.GetPosition(this);
        if (Math.Abs(position.X - _tabDragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(position.Y - _tabDragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        try
        {
            DragDrop.DoDragDrop(tabsControl, _draggedTab, DragDropEffects.Move);
        }
        finally
        {
            _draggedTab = null;
        }
    }

    private void TabsControl_DragOver(object sender, DragEventArgs eventArguments)
    {
        if (_draggedTab is not null ||
            eventArguments.Data.GetDataPresent(typeof(ProbeGroup)) ||
            eventArguments.Data.GetDataPresent(typeof(ProbeChart)))
            eventArguments.Effects = DragDropEffects.Move;
        else
            eventArguments.Effects = DragDropEffects.None;
        eventArguments.Handled = true;
    }

    private void TabsControl_Drop(object sender, DragEventArgs eventArguments)
    {
        var target = FindProbeGroup(eventArguments.OriginalSource as DependencyObject);
        if (target is null)
            return;

        if (eventArguments.Data.GetData(typeof(ProbeChart)) is ProbeChart draggedChart)
        {
            if (!target.Charts.Contains(draggedChart))
                _viewModel.MoveChartToGroup(draggedChart, target);
            eventArguments.Handled = true;
            return;
        }

        var dragged = _draggedTab ?? (eventArguments.Data.GetDataPresent(typeof(ProbeGroup)) ? eventArguments.Data.GetData(typeof(ProbeGroup)) as ProbeGroup : null);
        if (dragged is null || ReferenceEquals(target, dragged))
            return;

        _viewModel.MoveTab(dragged, target);
        eventArguments.Handled = true;
    }

    private void TabGroupChip_DragOver(object sender, DragEventArgs eventArguments)
    {
        eventArguments.Effects = eventArguments.Data.GetDataPresent(typeof(ProbeGroup))
            ? DragDropEffects.Move
            : DragDropEffects.None;
        eventArguments.Handled = true;
    }

    private void TabGroupChip_Drop(object sender, DragEventArgs eventArguments)
    {
        if (sender is not FrameworkElement { DataContext: TabGroup tabGroup })
            return;

        if (eventArguments.Data.GetData(typeof(ProbeGroup)) is not ProbeGroup draggedTab)
            return;

        _viewModel.MoveTabToGroup(draggedTab, tabGroup, selectTab: true);
        eventArguments.Handled = true;
    }

    private void TabGroupChip_MouseLeftButtonDown(object sender, MouseButtonEventArgs eventArguments)
    {
        if (IsInsideButton(eventArguments.OriginalSource as DependencyObject))
            return;

        if (sender is not FrameworkElement { DataContext: TabGroup tabGroup })
            return;

        if (eventArguments.ClickCount == 2 && !tabGroup.IsEditing)
        {
            _renamingTabGroupOriginal = tabGroup.Name;
            tabGroup.IsEditing = true;
            eventArguments.Handled = true;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                var box = FindDescendant<TextBox>(sender as DependencyObject);
                if (box is null)
                    return;

                box.Focus();
                box.SelectAll();
            }), DispatcherPriority.Input);
            return;
        }

        if (!tabGroup.IsEditing)
            _viewModel.SelectedTabGroup = tabGroup;
    }

    private void TabGroupName_KeyDown(object sender, KeyEventArgs eventArguments)
    {
        if (sender is not FrameworkElement { DataContext: TabGroup tabGroup })
            return;

        if (eventArguments.Key == Key.Enter)
        {
            FinishTabGroupRename(tabGroup);
            eventArguments.Handled = true;
        }
        else if (eventArguments.Key == Key.Escape)
        {
            CancelTabGroupRename(tabGroup);
            eventArguments.Handled = true;
        }
    }

    private void TabGroupName_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs eventArguments)
    {
        if (sender is FrameworkElement { DataContext: TabGroup tabGroup })
            FinishTabGroupRename(tabGroup);
    }

    private void FinishTabGroupRename(TabGroup tabGroup)
    {
        if (!tabGroup.IsEditing)
            return;

        tabGroup.IsEditing = false;
        if (!_viewModel.TryRenameTabGroup(tabGroup, tabGroup.Name) && _renamingTabGroupOriginal is not null)
            tabGroup.Name = _renamingTabGroupOriginal;
        _renamingTabGroupOriginal = null;
    }

    private void CancelTabGroupRename(TabGroup tabGroup)
    {
        if (!tabGroup.IsEditing)
            return;

        if (_renamingTabGroupOriginal is not null)
            tabGroup.Name = _renamingTabGroupOriginal;
        _renamingTabGroupOriginal = null;
        tabGroup.IsEditing = false;
    }

    private static bool IsInsideButton(DependencyObject? node)
    {
        while (node is not null)
        {
            if (node is ButtonBase)
                return true;
            node = VisualTreeHelper.GetParent(node);
        }
        return false;
    }

    private static ProbeGroup? FindProbeGroup(DependencyObject? node)
    {
        while (node is not null)
        {
            if (node is FrameworkElement { DataContext: ProbeGroup group })
                return group;
            node = VisualTreeHelper.GetParent(node);
        }
        return null;
    }

    private void TabHeader_MouseLeftButtonDown(object sender, MouseButtonEventArgs eventArguments)
    {
        if (eventArguments.ClickCount != 2 || IsInsideButton(eventArguments.OriginalSource as DependencyObject))
            return;

        if (sender is not FrameworkElement { DataContext: ProbeGroup group })
            return;

        _renamingTabOriginal = group.Name;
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
            FinishTabRename(group);
            eventArguments.Handled = true;
        }
        else if (eventArguments.Key == Key.Escape)
        {
            CancelTabRename(group);
            eventArguments.Handled = true;
        }
    }

    private void TabName_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs eventArguments)
    {
        if (sender is FrameworkElement { DataContext: ProbeGroup group })
            FinishTabRename(group);
    }

    private void FinishTabRename(ProbeGroup group)
    {
        if (!group.IsEditing)
            return;

        group.IsEditing = false;
        if (!_viewModel.TryRenameTab(group, group.Name) && _renamingTabOriginal is not null)
            group.Name = _renamingTabOriginal;
        _renamingTabOriginal = null;
    }

    private void CancelTabRename(ProbeGroup group)
    {
        if (!group.IsEditing)
            return;

        if (_renamingTabOriginal is not null)
            group.Name = _renamingTabOriginal;
        _renamingTabOriginal = null;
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
                ViewModels.ChartSortMode.LastPing => "Last ping",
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
            return ms % 1000 == 0 ? $"{ms / 1000} s" : $"{ms / 1000.0:0.###} s";
        return value;
    }

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        => throw new System.NotSupportedException();
}

public class BoolToFontWeightConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        => value is true ? FontWeights.Bold : FontWeights.Normal;

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        => throw new System.NotSupportedException();
}

public class BoolToFlowDirectionConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        => value is true ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        => throw new System.NotSupportedException();
}

public class BoolToGridLengthConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        => value is true ? new GridLength(1, GridUnitType.Star) : new GridLength(0);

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
