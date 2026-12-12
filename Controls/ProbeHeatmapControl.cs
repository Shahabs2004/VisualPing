using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VisualPing.Models;

namespace VisualPing.Controls;

public sealed class ProbeHeatmapControl : FrameworkElement
{
    public static readonly DependencyProperty PixelSizeProperty = DependencyProperty.Register(
        nameof(PixelSize), typeof(int), typeof(ProbeHeatmapControl),
        new FrameworkPropertyMetadata(4, OnRenderingPropertyChanged));

    private const int MinimumPixelSize = 3;
    private const int MaximumPixelSize = 32;
    private readonly Dictionary<Color, SolidColorBrush> _brushes = new();
    private DrawingGroup? _drawing;
    private Point _lastMousePosition;
    private string? _lastTooltipText;

    public ProbeHeatmapControl()
    {
        var tip = new ToolTip();
        ToolTip = tip;
        ToolTipService.SetInitialShowDelay(this, 250);
        ToolTipService.SetShowDuration(this, 10000);
    }

    protected override HitTestResult? HitTestCore(PointHitTestParameters hitTestParameters)
        => new PointHitTestResult(this, hitTestParameters.HitPoint);

    protected override GeometryHitTestResult? HitTestCore(GeometryHitTestParameters hitTestParameters)
        => new GeometryHitTestResult(this, IntersectionDetail.FullyContains);
    private double _renderedWidth;
    private double _renderedHeight;

    private static readonly SolidColorBrush BackgroundBrush = CreateBrush(Colors.Black);
    private static readonly Pen GridPen = CreateGridPen();
    private static readonly Pen CurrentBorderPen = CreateCurrentBorderPen();

    public static readonly DependencyProperty HistoryProperty = DependencyProperty.Register(
        nameof(History), typeof(IProbeHistory), typeof(ProbeHeatmapControl),
        new FrameworkPropertyMetadata(null, OnRenderingPropertyChanged));

    public static readonly DependencyProperty RefreshTriggerProperty = DependencyProperty.Register(
        nameof(RefreshTrigger), typeof(long), typeof(ProbeHeatmapControl),
        new FrameworkPropertyMetadata(0L, OnRenderingPropertyChanged));

    public static readonly DependencyProperty ShowGridProperty = DependencyProperty.Register(
        nameof(ShowGrid), typeof(bool), typeof(ProbeHeatmapControl),
        new FrameworkPropertyMetadata(true, OnRenderingPropertyChanged));

    public static readonly DependencyProperty TimeoutMillisecondsProperty = DependencyProperty.Register(
        nameof(TimeoutMilliseconds), typeof(int), typeof(ProbeHeatmapControl),
        new FrameworkPropertyMetadata(1000, OnRenderingPropertyChanged));

    public static readonly DependencyProperty IntervalMillisecondsProperty = DependencyProperty.Register(
        nameof(IntervalMilliseconds), typeof(int), typeof(ProbeHeatmapControl),
        new FrameworkPropertyMetadata(1000, OnRenderingPropertyChanged));

    public static readonly DependencyProperty ProbeKindProperty = DependencyProperty.Register(
        nameof(ProbeKind), typeof(ProbeKind), typeof(ProbeHeatmapControl),
        new FrameworkPropertyMetadata(ProbeKind.Ping, OnRenderingPropertyChanged));

    public static readonly DependencyProperty HttpsMetricProperty = DependencyProperty.Register(
        nameof(HttpsMetric), typeof(HttpsColorMetric), typeof(ProbeHeatmapControl),
        new FrameworkPropertyMetadata(HttpsColorMetric.Total, OnRenderingPropertyChanged));

    public static readonly DependencyProperty ColourScaleProperty = DependencyProperty.Register(
        nameof(ColourScale), typeof(ColourScale), typeof(ProbeHeatmapControl),
        new FrameworkPropertyMetadata(ColourScale.Default, OnRenderingPropertyChanged));

    public static readonly DependencyProperty ShowHttpsPhasesProperty = DependencyProperty.Register(
        nameof(ShowHttpsPhases), typeof(bool), typeof(ProbeHeatmapControl),
        new FrameworkPropertyMetadata(false, OnRenderingPropertyChanged));

    public IProbeHistory? History
    {
        get => (IProbeHistory?)GetValue(HistoryProperty);
        set => SetValue(HistoryProperty, value);
    }

    public long RefreshTrigger
    {
        get => (long)GetValue(RefreshTriggerProperty);
        set => SetValue(RefreshTriggerProperty, value);
    }

    public bool ShowGrid
    {
        get => (bool)GetValue(ShowGridProperty);
        set => SetValue(ShowGridProperty, value);
    }

    public int TimeoutMilliseconds
    {
        get => (int)GetValue(TimeoutMillisecondsProperty);
        set => SetValue(TimeoutMillisecondsProperty, value);
    }

    public int IntervalMilliseconds
    {
        get => (int)GetValue(IntervalMillisecondsProperty);
        set => SetValue(IntervalMillisecondsProperty, value);
    }

    public ProbeKind ProbeKind
    {
        get => (ProbeKind)GetValue(ProbeKindProperty);
        set => SetValue(ProbeKindProperty, value);
    }

    public HttpsColorMetric HttpsMetric
    {
        get => (HttpsColorMetric)GetValue(HttpsMetricProperty);
        set => SetValue(HttpsMetricProperty, value);
    }

    public ColourScale ColourScale
    {
        get => (ColourScale)GetValue(ColourScaleProperty);
        set => SetValue(ColourScaleProperty, value);
    }

    public bool ShowHttpsPhases
    {
        get => (bool)GetValue(ShowHttpsPhasesProperty);
        set => SetValue(ShowHttpsPhasesProperty, value);
    }

    public int PixelSize
    {
        get => (int)GetValue(PixelSizeProperty);
        set => SetValue(PixelSizeProperty, value);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        _lastMousePosition = e.GetPosition(this);
        _lastTooltipText = null;

        if (History is null || ActualWidth <= 0 || ActualHeight <= 0)
        {
            UpdateTooltipContent();
            return;
        }

        var pixelSize = Math.Clamp(PixelSize, MinimumPixelSize, MaximumPixelSize);
        var columns = (int)Math.Floor(ActualWidth / pixelSize);
        var rows = (int)Math.Floor(ActualHeight / pixelSize);
        if (columns <= 0 || rows <= 0)
        {
            UpdateTooltipContent();
            return;
        }

        var point = _lastMousePosition;
        var columnIndex = (int)(point.X / pixelSize);
        var rowIndex = (int)(point.Y / pixelSize);
        if (columnIndex < 0 || columnIndex >= columns || rowIndex < 0 || rowIndex >= rows)
        {
            UpdateTooltipContent();
            return;
        }

        var usePhases = ProbeKind == ProbeKind.Https && ShowHttpsPhases;
        var rowsPerSample = usePhases ? 4 : 1;
        var sampleRowIndex = rowIndex / rowsPerSample;
        var index = sampleRowIndex * columns + columnIndex;
        var sampleRows = Math.Max(1, rows / rowsPerSample);
        var samples = History.GetLatest((int)Math.Min(int.MaxValue, (long)columns * sampleRows));
        if (index < 0 || index >= samples.Length)
        {
            UpdateTooltipContent();
            return;
        }

        var sample = samples[index];
        _lastTooltipText = $"{sample.Timestamp:HH:mm:ss}  {sample.Kind}\n{(sample.IsSuccess ? sample.LatencyMilliseconds?.ToString("F1") + " ms" : "Failed")}";
        UpdateTooltipContent();
    }

    private void UpdateTooltipContent()
    {
        if (ToolTip is ToolTip tip)
            tip.Content = _lastTooltipText;
    }

    protected override void OnToolTipOpening(ToolTipEventArgs e)
    {
        base.OnToolTipOpening(e);

        if (ToolTip is not ToolTip tip || string.IsNullOrWhiteSpace(_lastTooltipText))
        {
            e.Handled = true;
            return;
        }

        tip.Content = _lastTooltipText;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _lastTooltipText = null;
        UpdateTooltipContent();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);

        if (_drawing is null || _renderedWidth != ActualWidth || _renderedHeight != ActualHeight)
        {
            _drawing = BuildDrawing();
            _renderedWidth = ActualWidth;
            _renderedHeight = ActualHeight;
        }

        drawingContext.DrawDrawing(_drawing);
    }

    private DrawingGroup BuildDrawing()
    {
        var drawing = new DrawingGroup();

        using (var context = drawing.Open())
        {
            var bounds = new Rect(0, 0, ActualWidth, ActualHeight);
            context.DrawRectangle(BackgroundBrush, null, bounds);

            var gridSpacing = Math.Clamp(PixelSize, MinimumPixelSize, MaximumPixelSize);
            if (ShowGrid && bounds.Width > 0 && bounds.Height > 0)
                context.DrawGeometry(null, GridPen, BuildGridGeometry(bounds, gridSpacing));

            var pixelSize = Math.Clamp(PixelSize, MinimumPixelSize, MaximumPixelSize);
            var columns = (int)Math.Floor(bounds.Width / pixelSize);
            var rows = (int)Math.Floor(bounds.Height / pixelSize);

            if (columns <= 0 || rows <= 0)
            {
                context.Close();
                return Finish(drawing);
            }

            var usePhases = ProbeKind == ProbeKind.Https && ShowHttpsPhases;
            var rowsPerSample = usePhases ? 4 : 1;
            var sampleRows = Math.Max(1, rows / rowsPerSample);
            var visibleCapacity = (int)Math.Min(int.MaxValue, (long)columns * sampleRows);
            var samples = History?.GetLatest(visibleCapacity) ?? Array.Empty<ProbeSample>();

            for (var index = 0; index < samples.Length; index++)
            {
                var x = index % columns * pixelSize;
                var y = (index / columns) * rowsPerSample * pixelSize;

                if (usePhases && samples[index].IsSuccess)
                {
                    var phaseMetrics = new[]
                    {
                        HttpsColorMetric.Dns,
                        HttpsColorMetric.Connect,
                        HttpsColorMetric.Tls,
                        HttpsColorMetric.FirstByte
                    };

                    for (var phaseIndex = 0; phaseIndex < phaseMetrics.Length; phaseIndex++)
                    {
                        var color = ProbeColourMap.GetSampleColor(
                            samples[index],
                            ProbeKind,
                            phaseMetrics[phaseIndex],
                            TimeoutMilliseconds,
                            IntervalMilliseconds,
                            ColourScale);
                        context.DrawRectangle(GetBrush(color), null, new Rect(x, y + phaseIndex * pixelSize, pixelSize, pixelSize));
                    }
                }
                else
                {
                    var color = ProbeColourMap.GetSampleColor(
                        samples[index],
                        ProbeKind,
                        HttpsMetric,
                        TimeoutMilliseconds,
                        IntervalMilliseconds,
                        ColourScale);

                    context.DrawRectangle(GetBrush(color), null, new Rect(x, y, pixelSize, pixelSize));
                }
            }

            if (samples.Length > 0)
            {
                var lastIndex = samples.Length - 1;
                var borderX = lastIndex % columns * pixelSize;
                var borderY = (lastIndex / columns) * rowsPerSample * pixelSize;
                context.DrawRectangle(null, CurrentBorderPen, new Rect(borderX, borderY, pixelSize, rowsPerSample * pixelSize));
            }
        }

        return Finish(drawing);
    }

    private static DrawingGroup Finish(DrawingGroup drawing)
    {
        drawing.Freeze();
        return drawing;
    }

    private StreamGeometry BuildGridGeometry(Rect bounds, double spacing)
    {
        var geometry = new StreamGeometry();

        using (var context = geometry.Open())
        {
            for (var x = 0.0; x < bounds.Width; x += spacing)
            {
                context.BeginFigure(new Point(x, 0), false, false);
                context.LineTo(new Point(x, bounds.Height), true, false);
            }

            for (var y = 0.0; y < bounds.Height; y += spacing)
            {
                context.BeginFigure(new Point(0, y), false, false);
                context.LineTo(new Point(bounds.Width, y), true, false);
            }
        }

        geometry.Freeze();
        return geometry;
    }

    private SolidColorBrush GetBrush(Color color)
    {
        if (!_brushes.TryGetValue(color, out var brush))
        {
            brush = CreateBrush(color);
            _brushes.Add(color, brush);
        }

        return brush;
    }

    private static SolidColorBrush CreateBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Pen CreateGridPen()
    {
        var pen = new Pen(CreateBrush(Color.FromArgb(40, 255, 255, 255)), 1);
        pen.Freeze();
        return pen;
    }

    private static Pen CreateCurrentBorderPen()
    {
        var pen = new Pen(CreateBrush(Colors.White), 1.5);
        pen.Freeze();
        return pen;
    }

    private static void OnRenderingPropertyChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs args)
    {
        var heatmap = (ProbeHeatmapControl)dependencyObject;
        heatmap._drawing = null;
        heatmap.InvalidateVisual();
    }
}
