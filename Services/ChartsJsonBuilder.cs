using System.Globalization;
using System.Text;
using System.Windows.Media;
using VisualPing.Controls;
using VisualPing.Models;

namespace VisualPing.Services;

/// <summary>
/// One chart as the dashboard needs it: the samples oldest first, plus what the
/// colour rule needs to colour them.
/// </summary>
public sealed record ChartSeries(
    string Name,
    string Group,
    string TabGroup,
    string Target,
    ProbeKind Kind,
    IReadOnlyList<ProbeSample> Samples,
    HttpsColorMetric HttpsMetric,
    int TimeoutMilliseconds,
    int IntervalMilliseconds,
    ColourScale ColourScale);

/// <summary>
/// Builds the <c>/api/charts</c> body. Colours come from <see cref="ProbeColourMap"/>,
/// so the page and the app always use the same rule.
/// </summary>
public static class ChartsJsonBuilder
{
    public const int MaximumSamples = 120;

    public static string Build(IReadOnlyList<ChartSeries> charts)
    {
        ArgumentNullException.ThrowIfNull(charts);

        var builder = new StringBuilder();
        builder.Append('[');
        for (var index = 0; index < charts.Count; index++)
        {
            if (index > 0)
                builder.Append(',');
            AppendChart(builder, charts[index]);
        }

        builder.Append(']');
        return builder.ToString();
    }

    private static void AppendChart(StringBuilder builder, ChartSeries chart)
    {
        var samples = Last(chart.Samples, MaximumSamples);
        var palette = new List<Color>();
        var paletteIndexes = new Dictionary<Color, int>();

        builder.Append("{\"name\":\"").Append(Escape(chart.Name)).Append('"');
        builder.Append(",\"group\":\"").Append(Escape(chart.Group)).Append('"');
        builder.Append(",\"tabGroup\":\"").Append(Escape(chart.TabGroup)).Append('"');
        builder.Append(",\"target\":\"").Append(Escape(chart.Target)).Append('"');
        builder.Append(",\"probe\":\"").Append(Escape(chart.Kind.ToString())).Append('"');

        var samplesJson = new StringBuilder();
        samplesJson.Append('[');
        for (var index = 0; index < samples.Count; index++)
        {
            var sample = samples[index];
            var colour = ProbeColourMap.GetSampleColor(
                sample,
                chart.Kind,
                chart.HttpsMetric,
                chart.TimeoutMilliseconds,
                chart.IntervalMilliseconds,
                chart.ColourScale);

            if (!paletteIndexes.TryGetValue(colour, out var colourIndex))
            {
                colourIndex = palette.Count;
                palette.Add(colour);
                paletteIndexes.Add(colour, colourIndex);
            }

            if (index > 0)
                samplesJson.Append(',');

            samplesJson.Append('[');
            if (sample.IsSuccess && sample.LatencyMilliseconds.HasValue)
                samplesJson.Append(sample.LatencyMilliseconds.Value.ToString("0.###", CultureInfo.InvariantCulture));
            else
                samplesJson.Append("null");
            samplesJson.Append(',').Append(colourIndex).Append(']');
        }
        samplesJson.Append(']');

        builder.Append(",\"palette\":[");
        for (var index = 0; index < palette.Count; index++)
        {
            if (index > 0)
                builder.Append(',');
            builder.Append('"').Append(ToHex(palette[index])).Append('"');
        }
        builder.Append(']');

        builder.Append(",\"legend\":[");
        var legend = ProbeColourMap.GetLegend(chart.Kind, chart.HttpsMetric, chart.ColourScale);
        var written = 0;
        foreach (var item in legend)
        {
            if (!item.ShowSwatch)
                continue;

            if (written > 0)
                builder.Append(',');
            written++;
            builder.Append("{\"c\":\"").Append(ToHex(item.Color)).Append('"');
            builder.Append(",\"label\":\"").Append(Escape(item.Label)).Append("\"}");
        }
        builder.Append(']');

        builder.Append(",\"samples\":").Append(samplesJson).Append('}');
    }

    private static List<ProbeSample> Last(IReadOnlyList<ProbeSample> samples, int count)
    {
        if (samples.Count <= count)
            return samples as List<ProbeSample> ?? samples.ToList();

        var last = new List<ProbeSample>(count);
        for (var index = samples.Count - count; index < samples.Count; index++)
            last.Add(samples[index]);
        return last;
    }

    private static string ToHex(Color colour) => $"#{colour.R:x2}{colour.G:x2}{colour.B:x2}";

    private static string Escape(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            switch (character)
            {
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '\n':
                case '\r':
                case '\t':
                    builder.Append(' ');
                    break;
                default:
                    if (character >= ' ')
                        builder.Append(character);
                    break;
            }
        }

        return builder.ToString();
    }
}
