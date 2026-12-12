using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Point = System.Windows.Point;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Cursors = System.Windows.Input.Cursors;
using VisualPing.ViewModels;

namespace VisualPing;

public partial class MainWindow : Window
{
    private readonly MainWindowViewModel _viewModel;
    private Point _dragStart;
    private bool _isDragCandidate;
    private System.Windows.Forms.NotifyIcon? _notifyIcon;

    public MainWindow(MainWindowViewModel viewModel)
    {
        InitializeComponent();
        _notifyIcon = new System.Windows.Forms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Text = "Visual Ping Monitor",
            Visible = false
        };
        _notifyIcon.DoubleClick += (_, _) => RestoreFromTray();
        _viewModel = viewModel;
        DataContext = _viewModel;
        _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        heatmap.MouseLeftButtonDown += PingGraph_MouseLeftButtonDown;
        heatmap.MouseMove += PingGraph_MouseMove;
        heatmap.MouseLeftButtonUp += PingGraph_MouseLeftButtonUp;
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
            if (heatmap.IsMouseCaptured)
                heatmap.ReleaseMouseCapture();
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
        heatmap.CaptureMouse();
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
        heatmap.ReleaseMouseCapture();
        DragMove();
    }

    private void PingGraph_MouseLeftButtonUp(object sender, MouseButtonEventArgs eventArguments)
    {
        _isDragCandidate = false;
        if (heatmap.IsMouseCaptured)
            heatmap.ReleaseMouseCapture();
    }

    private void UpdateLayout(double width)
    {
        var isPureDisplay = _viewModel.IsPureDisplay;
        var isCompact = width < 900;
        var chromeVisibility = isPureDisplay ? Visibility.Collapsed : Visibility.Visible;

        MinWidth = isPureDisplay ? 200 : 420;
        MinHeight = isPureDisplay ? 160 : 520;
        headerBorder.Visibility = chromeVisibility;
        pingControlsBorder.Visibility = chromeVisibility;
        statusBorder.Visibility = chromeVisibility;
        windowLayout.RowDefinitions[0].Height = isPureDisplay ? new GridLength(0) : GridLength.Auto;
        windowLayout.RowDefinitions[1].Height = new GridLength(1, GridUnitType.Star);
        windowLayout.RowDefinitions[2].Height = isPureDisplay ? new GridLength(0) : GridLength.Auto;
        windowLayout.RowDefinitions[3].Height = isPureDisplay ? new GridLength(0) : GridLength.Auto;

        contentScroll.VerticalScrollBarVisibility = !isPureDisplay && isCompact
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

        historyOverlay.Visibility = isPureDisplay ? Visibility.Collapsed : Visibility.Visible;
        historySummaryText.Visibility = !isPureDisplay && width < 700 ? Visibility.Collapsed : Visibility.Visible;
        heatmap.Cursor = isPureDisplay ? Cursors.SizeAll : Cursors.Arrow;
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);

        if (WindowState == WindowState.Minimized)
        {
            Hide();
            if (_notifyIcon is not null)
                _notifyIcon.Visible = true;
        }
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
        if (_notifyIcon is not null)
            _notifyIcon.Visible = false;
    }

    protected override void OnClosed(EventArgs eventArguments)
    {
        _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
        if (_notifyIcon is not null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
        }
        _viewModel.Dispose();
        base.OnClosed(eventArguments);
    }
}
