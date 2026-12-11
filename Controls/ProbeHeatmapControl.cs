using System.Windows;
using System.Windows.Media;
using VisualPing.Models;

namespace VisualPing.Controls;

public sealed class ProbeHeatmapControl : FrameworkElement
{
    private const double PixelSize = 4;
    private const double GridSpacing = 4;
    private readonly Dictionary<Color, SolidColorBrush> _brushes = new();
    private DrawingGroup? _drawing;
    private double _renderedWidth;
    private double _renderedHeight;

    private static readonly SolidColorBrush BackgroundBrush = CreateBrush(Colors.Black);
    private static readonly Pen GridPen = CreateGridPen();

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

            if (ShowGrid && bounds.Width > 0 && bounds.Height > 0)
                context.DrawGeometry(null, GridPen, BuildGridGeometry(bounds));

            var columns = (int)Math.Floor(bounds.Width / PixelSize);
            var rows = (int)Math.Floor(bounds.Height / PixelSize);

            if (columns <= 0 || rows <= 0)
                return Finish(drawing);

            var visibleCapacity = (int)Math.Min(int.MaxValue, (long)columns * rows);
            var samples = History?.GetLatest(visibleCapacity) ?? Array.Empty<ProbeSample>();

            for (var index = 0; index < samples.Length; index++)
            {
                var x = index % columns * PixelSize;
                var y = index / columns * PixelSize;
                var color = ProbeColourMap.GetSampleColor(
                    samples[index],
                    ProbeKind,
                    HttpsMetric,
                    TimeoutMilliseconds,
                    IntervalMilliseconds);

                context.DrawRectangle(GetBrush(color), null, new Rect(x, y, PixelSize, PixelSize));
            }
        }

        return Finish(drawing);
    }

    private static DrawingGroup Finish(DrawingGroup drawing)
    {
        drawing.Freeze();
        return drawing;
    }

    private StreamGeometry BuildGridGeometry(Rect bounds)
    {
        var geometry = new StreamGeometry();

        using (var context = geometry.Open())
        {
            for (var x = 0.0; x < bounds.Width; x += GridSpacing)
            {
                context.BeginFigure(new Point(x, 0), false, false);
                context.LineTo(new Point(x, bounds.Height), true, false);
            }

            for (var y = 0.0; y < bounds.Height; y += GridSpacing)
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

    private static void OnRenderingPropertyChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs args)
    {
        var heatmap = (ProbeHeatmapControl)dependencyObject;
        heatmap._drawing = null;
        heatmap.InvalidateVisual();
    }
}
