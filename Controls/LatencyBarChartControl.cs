using System.Windows;
using System.Windows.Media;
using VisualPing.Models;

namespace VisualPing.Controls;

/// <summary>
/// Draws the newest samples as vertical bars. A bar goes red when the latency is high.
/// Failed samples show a short dark red bar.
/// </summary>
public sealed class LatencyBarChartControl : FrameworkElement
{
    private const int MaxBars = 80;

    public static readonly DependencyProperty HistoryProperty =
        DependencyProperty.Register(nameof(History), typeof(IProbeHistory), typeof(LatencyBarChartControl),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnRedraw));

    public static readonly DependencyProperty RefreshTriggerProperty =
        DependencyProperty.Register(nameof(RefreshTrigger), typeof(object), typeof(LatencyBarChartControl),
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
        if (d is LatencyBarChartControl control)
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

        var history = History;
        if (history is null || history.Count == 0)
        {
            DrawText(drawingContext, "no data", width, height);
            return;
        }

        var all = history.ToList();
        var samples = all.Count > MaxBars ? all.GetRange(all.Count - MaxBars, MaxBars) : all;

        double min = double.MaxValue;
        double max = double.MinValue;
        foreach (var sample in samples)
        {
            if (sample.IsSuccess && sample.LatencyMilliseconds.HasValue)
            {
                var value = sample.LatencyMilliseconds.Value;
                if (value < min) min = value;
                if (value > max) max = value;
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
        var slot = plotWidth / samples.Count;
        var barWidth = Math.Max(1, slot - 1);

        var failedBrush = new SolidColorBrush(Color.FromRgb(0x7F, 0x1D, 0x1D));
        failedBrush.Freeze();

        for (var index = 0; index < samples.Count; index++)
        {
            var sample = samples[index];
            var x = pad + index * slot;

            if (!sample.IsSuccess || !sample.LatencyMilliseconds.HasValue)
            {
                drawingContext.DrawRectangle(failedBrush, null, new Rect(x, pad + plotHeight - 3, barWidth, 3));
                continue;
            }

            var normalized = (sample.LatencyMilliseconds.Value - min) / (max - min);
            var barHeight = Math.Max(1, normalized * plotHeight);
            var brush = new SolidColorBrush(BarColour(normalized));
            brush.Freeze();
            drawingContext.DrawRectangle(brush, null,
                new Rect(x, pad + plotHeight - barHeight, barWidth, barHeight));
        }

        var baselinePen = new Pen(new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55)), 1);
        baselinePen.Freeze();
        drawingContext.DrawLine(baselinePen, new Point(pad, pad + plotHeight), new Point(pad + plotWidth, pad + plotHeight));
    }

    private static Color BarColour(double normalized)
    {
        // Green for a low latency, amber in the middle, red at the top.
        if (normalized < 0.5)
        {
            var t = normalized / 0.5;
            return Blend(Color.FromRgb(0x22, 0xC5, 0x5E), Color.FromRgb(0xF5, 0x9E, 0x0B), t);
        }

        return Blend(Color.FromRgb(0xF5, 0x9E, 0x0B), Color.FromRgb(0xEF, 0x44, 0x44), (normalized - 0.5) / 0.5);
    }

    private static Color Blend(Color from, Color to, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return Color.FromRgb(
            (byte)(from.R + (to.R - from.R) * amount),
            (byte)(from.G + (to.G - from.G) * amount),
            (byte)(from.B + (to.B - from.B) * amount));
    }

    private static void DrawText(DrawingContext dc, string text, double width, double height)
    {
        var dpi = Application.Current?.MainWindow is { } window ? VisualTreeHelper.GetDpi(window).PixelsPerDip : 1.0;
        var formatted = new FormattedText(
            text,
            System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface("Segoe UI"),
            10,
            Brushes.Gray,
            dpi);
        dc.DrawText(formatted, new Point((width - formatted.Width) / 2, (height - formatted.Height) / 2));
    }
}
