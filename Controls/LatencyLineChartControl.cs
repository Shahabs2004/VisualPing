using System.Windows;
using System.Windows.Media;
using VisualPing.Models;

namespace VisualPing.Controls;

public sealed class LatencyLineChartControl : FrameworkElement
{
    public static readonly DependencyProperty HistoryProperty =
        DependencyProperty.Register(nameof(History), typeof(IProbeHistory), typeof(LatencyLineChartControl),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnRedraw));

    public static readonly DependencyProperty RefreshTriggerProperty =
        DependencyProperty.Register(nameof(RefreshTrigger), typeof(object), typeof(LatencyLineChartControl),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnRedraw));

    public IProbeHistory? History
    {
        get => (IProbeHistory?)GetValue(HistoryProperty);
        set => SetValue(HistoryProperty, value);
    }

    public object? RefreshTrigger
    {
        get => GetValue(RefreshTriggerProperty);
        set => SetValue(RefreshTriggerProperty, value);
    }

    private static void OnRedraw(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is LatencyLineChartControl control)
            control.InvalidateVisual();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);

        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 0 || height <= 0)
            return;

        var background = new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A));
        background.Freeze();
        drawingContext.DrawRectangle(background, null, new Rect(0, 0, width, height));

        var samples = History;
        if (samples is null || samples.Count == 0)
        {
            DrawText(drawingContext, "no data", width, height);
            return;
        }

        // Collect successful latencies for scaling.
        double min = double.MaxValue;
        double max = double.MinValue;
        var list = samples.ToList();
        foreach (var s in list)
        {
            if (s.IsSuccess && s.LatencyMilliseconds.HasValue)
            {
                var v = s.LatencyMilliseconds.Value;
                if (v < min) min = v;
                if (v > max) max = v;
            }
        }

        if (min == double.MaxValue)
        {
            DrawText(drawingContext, "no success", width, height);
            return;
        }

        if (Math.Abs(max - min) < 0.001)
        {
            min -= 1;
            max += 1;
        }

        const double pad = 4;
        var plotWidth = Math.Max(1, width - 2 * pad);
        var plotHeight = Math.Max(1, height - 2 * pad);
        var count = list.Count;
        var stepX = count > 1 ? plotWidth / (count - 1) : plotWidth;

        var pen = new Pen(new SolidColorBrush(Color.FromRgb(0x60, 0xA5, 0xFA)), 1.5);
        pen.Freeze();

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            bool inRun = false;
            for (var i = 0; i < count; i++)
            {
                var s = list[i];
                if (s.IsSuccess && s.LatencyMilliseconds.HasValue)
                {
                    var x = pad + i * stepX;
                    var normalized = (s.LatencyMilliseconds.Value - min) / (max - min);
                    var y = pad + plotHeight - normalized * plotHeight;
                    if (!inRun)
                    {
                        ctx.BeginFigure(new Point(x, y), false, false);
                        inRun = true;
                    }
                    else
                    {
                        ctx.LineTo(new Point(x, y), true, false);
                    }
                }
                else
                {
                    inRun = false;
                }
            }
        }
        geometry.Freeze();
        drawingContext.DrawGeometry(null, pen, geometry);

        // Draw a horizontal baseline at the minimum for reference.
        var baselinePen = new Pen(new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55)), 1);
        baselinePen.Freeze();
        drawingContext.DrawLine(baselinePen, new Point(pad, pad + plotHeight), new Point(pad + plotWidth, pad + plotHeight));
    }

    private static void DrawText(DrawingContext dc, string text, double width, double height)
    {
        var formatted = new FormattedText(
            text,
            System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface("Segoe UI"),
            10,
            Brushes.Gray,
            VisualTreeHelper.GetDpi(Application.Current.MainWindow).PixelsPerDip);
        dc.DrawText(formatted, new Point((width - formatted.Width) / 2, (height - formatted.Height) / 2));
    }
}
