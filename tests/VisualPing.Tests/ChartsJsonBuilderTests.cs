using System.Text.Json;
using VisualPing.Models;
using VisualPing.Services;

namespace VisualPing.Tests;

public sealed class ChartsJsonBuilderTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static ProbeSample Success(double latency, DateTimeOffset? at = null)
        => new(ProbeKind.Ping, at ?? Now, true, latency);

    private static ProbeSample Failure(DateTimeOffset? at = null)
        => new(ProbeKind.Ping, at ?? Now, false, null, "Timed out", PingStatus: System.Net.NetworkInformation.IPStatus.TimedOut);

    private static ChartSeries Series(IReadOnlyList<ProbeSample> samples, string name = "api 1")
        => new(name, "Web", "Servers", "api.example.com", ProbeKind.Ping, samples, HttpsColorMetric.Total, 1000, 1000, ColourScale.Default);

    [Fact]
    public void Build_SendsTheChartName()
    {
        var json = ChartsJsonBuilder.Build(new[] { Series(new[] { Success(12) }) });

        using var document = JsonDocument.Parse(json);
        var chart = document.RootElement[0];

        Assert.Equal("api 1", chart.GetProperty("name").GetString());
        Assert.Equal("Web", chart.GetProperty("group").GetString());
        Assert.Equal("Servers", chart.GetProperty("tabGroup").GetString());
        Assert.Equal("api.example.com", chart.GetProperty("target").GetString());
        Assert.Equal("Ping", chart.GetProperty("probe").GetString());
    }

    [Fact]
    public void Build_FailedSample_HasNoLatencyAndAPaletteColour()
    {
        var json = ChartsJsonBuilder.Build(new[] { Series(new[] { Failure() }) });

        using var document = JsonDocument.Parse(json);
        var chart = document.RootElement[0];
        var sample = chart.GetProperty("samples")[0];
        var palette = chart.GetProperty("palette");

        Assert.Equal(JsonValueKind.Null, sample[0].ValueKind);
        var colourIndex = sample[1].GetInt32();
        Assert.InRange(colourIndex, 0, palette.GetArrayLength() - 1);
        Assert.Equal("#ff0000", palette[colourIndex].GetString());
    }

    [Fact]
    public void Build_KeepsOnlyTheNewestSamples()
    {
        var samples = Enumerable.Range(1, 200).Select(index => Success(index)).ToList();

        var json = ChartsJsonBuilder.Build(new[] { Series(samples) });

        using var document = JsonDocument.Parse(json);
        var chartSamples = document.RootElement[0].GetProperty("samples");

        Assert.Equal(ChartsJsonBuilder.MaximumSamples, chartSamples.GetArrayLength());
        Assert.Equal(200, chartSamples[ChartsJsonBuilder.MaximumSamples - 1][0].GetDouble(), 3);
    }

    [Fact]
    public void Build_EverySampleColourIsInThePalette()
    {
        var samples = new[] { Success(5), Success(50), Success(900), Failure(), Success(10) };

        var json = ChartsJsonBuilder.Build(new[] { Series(samples) });

        using var document = JsonDocument.Parse(json);
        var chart = document.RootElement[0];
        var paletteLength = chart.GetProperty("palette").GetArrayLength();

        foreach (var sample in chart.GetProperty("samples").EnumerateArray())
            Assert.InRange(sample[1].GetInt32(), 0, paletteLength - 1);
    }

    [Fact]
    public void Build_UsesTheRequestedColourScale()
    {
        var series = Series(new[] { Success(10) }) with { ColourScale = ColourScale.Blue };

        var json = ChartsJsonBuilder.Build(new[] { series });

        using var document = JsonDocument.Parse(json);
        var palette = document.RootElement[0].GetProperty("palette");

        Assert.Equal("#0000ff", palette[0].GetString());
    }

    [Fact]
    public void Build_QuotesInNamesStayValidJson()
    {
        var json = ChartsJsonBuilder.Build(new[] { Series(new[] { Success(10) }, "the \"main\" host ") });

        using var document = JsonDocument.Parse(json);

        Assert.Equal("the \"main\" host ", document.RootElement[0].GetProperty("name").GetString());
    }

    [Fact]
    public void Build_WithoutCharts_ReturnsAnEmptyArray()
    {
        Assert.Equal("[]", ChartsJsonBuilder.Build(Array.Empty<ChartSeries>()));
    }
}
