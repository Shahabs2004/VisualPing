using System.Net.NetworkInformation;
using System.Windows.Media;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using VisualPing.Models;

namespace VisualPing.Controls;

public sealed record ProbeLegendItem(Color Color, string Label, bool ShowSwatch = true);

public static class ProbeColourMap
{
    private const int FullGreen = 255;
    private const int SlowestGreen = 40;
    private const double FastMilliseconds = 10;

    public static Color GetSampleColor(
        ProbeSample sample,
        ProbeKind kind,
        HttpsColorMetric httpsMetric,
        double timeoutMilliseconds,
        double intervalMilliseconds,
        ColourScale colourScale = ColourScale.Default)
    {
        if (!sample.IsSuccess)
        {
            if (kind == ProbeKind.Ping)
            {
                return sample.PingStatus switch
                {
                    IPStatus.DestinationNetworkUnreachable => Colors.CadetBlue,
                    IPStatus.DestinationHostUnreachable => Colors.Magenta,
                    IPStatus.TimedOut => Colors.Red,
                    IPStatus.Unknown => Colors.Red,
                    _ => Colors.Black
                };
            }

            return Colors.Red;
        }

        var value = GetValue(sample, kind, httpsMetric, intervalMilliseconds);
        var scale = Math.Max(1, GetScale(kind, httpsMetric, timeoutMilliseconds, intervalMilliseconds));

        var intensity = GetGreen(value, scale);
        return colourScale switch
        {
            ColourScale.Blue => Color.FromRgb(0, 0, (byte)intensity),
            ColourScale.Grayscale => Color.FromRgb((byte)intensity, (byte)intensity, (byte)intensity),
            _ => Color.FromRgb(0, (byte)intensity, 0)
        };
    }

    // The first jitter packet has no gap yet, so it counts as on time.
    private static double GetValue(ProbeSample sample, ProbeKind kind, HttpsColorMetric httpsMetric, double intervalMilliseconds)
        => kind == ProbeKind.Jitter
            ? Math.Abs((sample.LatencyMilliseconds ?? intervalMilliseconds) - intervalMilliseconds)
            : ProbeSampleFactory.SelectColourValue(sample, kind, httpsMetric) ?? 0;

    // An HTTPS request may use the timeout for DNS, connect, TLS and the first byte.
    private static double GetScale(ProbeKind kind, HttpsColorMetric httpsMetric, double timeoutMilliseconds, double intervalMilliseconds)
        => kind == ProbeKind.Jitter
            ? intervalMilliseconds
            : kind == ProbeKind.Https && httpsMetric == HttpsColorMetric.Total
                ? timeoutMilliseconds * 4
                : timeoutMilliseconds;

    private static int GetGreen(double value, double scale)
        => value <= FastMilliseconds
            ? FullGreen
            : (int)Math.Clamp(FullGreen - value * FullGreen / scale, SlowestGreen, FullGreen);

    public static IReadOnlyList<ProbeLegendItem> GetLegend(ProbeKind kind, HttpsColorMetric httpsMetric, ColourScale colourScale = ColourScale.Default)
    {
        var fast = colourScale switch
        {
            ColourScale.Blue => Color.FromRgb(0, 0, FullGreen),
            ColourScale.Grayscale => Color.FromRgb(FullGreen, FullGreen, FullGreen),
            _ => Color.FromRgb(0, FullGreen, 0)
        };
        var slow = colourScale switch
        {
            ColourScale.Blue => Color.FromRgb(0, 0, 90),
            ColourScale.Grayscale => Color.FromRgb(90, 90, 90),
            _ => Color.FromRgb(0, 90, 0)
        };

        var items = new List<ProbeLegendItem>
        {
            new(fast, kind == ProbeKind.Jitter ? "On time" : "Fast"),
            new(slow, kind == ProbeKind.Jitter ? "Jittery" : "Slow")
        };

        items.Add(new ProbeLegendItem(Colors.Red, kind == ProbeKind.Jitter ? "Send failed" : "Failed"));

        if (kind == ProbeKind.Ping)
        {
            items.Add(new ProbeLegendItem(Colors.CadetBlue, "Network unreachable"));
            items.Add(new ProbeLegendItem(Colors.Magenta, "Host unreachable"));
        }

        if (kind == ProbeKind.Https)
        {
            items.Add(new ProbeLegendItem(
                Colors.White,
                httpsMetric switch
                {
                    HttpsColorMetric.Dns => "Colour: DNS time",
                    HttpsColorMetric.Connect => "Colour: connect time",
                    HttpsColorMetric.Tls => "Colour: TLS time",
                    HttpsColorMetric.FirstByte => "Colour: first byte",
                    _ => "Colour: total time"
                },
                ShowSwatch: false));
        }

        return items;
    }
}
