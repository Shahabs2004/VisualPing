using System.Net.NetworkInformation;
using System.Windows.Media;
using VisualPing.Models;

namespace VisualPing.Controls;

public sealed record ProbeLegendItem(Color Color, string Label);

public static class ProbeColourMap
{
    public static Color GetSampleColor(
        ProbeSample sample,
        ProbeKind kind,
        HttpsColorMetric httpsMetric,
        double timeoutMilliseconds,
        double intervalMilliseconds)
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

        var value = kind == ProbeKind.Jitter
            ? Math.Abs((sample.LatencyMilliseconds ?? 0) - intervalMilliseconds)
            : ProbeSampleFactory.SelectColourValue(sample, kind, httpsMetric) ?? 0;

        var scale = Math.Max(1, kind == ProbeKind.Jitter ? intervalMilliseconds : timeoutMilliseconds);
        var green = value <= 10
            ? 255
            : (int)Math.Clamp(255.0 - value * 255.0 / scale, 0, 255);

        return Color.FromRgb(0, (byte)green, 0);
    }

    public static IReadOnlyList<ProbeLegendItem> GetLegend(ProbeKind kind, HttpsColorMetric httpsMetric)
    {
        var items = new List<ProbeLegendItem>
        {
            new(Color.FromRgb(0, 255, 0), kind == ProbeKind.Jitter ? "On time" : "Fast"),
            new(Color.FromRgb(0, 90, 0), kind == ProbeKind.Jitter ? "Jittery" : "Slow")
        };

        items.Add(new ProbeLegendItem(Colors.Red, kind == ProbeKind.Jitter ? "Sent failed" : "Failed"));

        if (kind == ProbeKind.Ping)
        {
            items.Add(new ProbeLegendItem(Colors.CadetBlue, "Network unreachable"));
            items.Add(new ProbeLegendItem(Colors.Magenta, "Host unreachable"));
        }

        if (kind == ProbeKind.Https)
        {
            items.Add(new ProbeLegendItem(
                Color.FromRgb(0, 255, 0),
                httpsMetric switch
                {
                    HttpsColorMetric.Dns => "Colour: DNS time",
                    HttpsColorMetric.Tls => "Colour: TLS time",
                    HttpsColorMetric.FirstByte => "Colour: first byte",
                    _ => "Colour: total time"
                }));
        }

        return items;
    }
}
