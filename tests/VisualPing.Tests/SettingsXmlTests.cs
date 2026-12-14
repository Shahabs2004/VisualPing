using VisualPing.Models;
using VisualPing.Services;
using VisualPing.ViewModels;

namespace VisualPing.Tests;

public sealed class SettingsXmlTests
{
    [Fact]
    public void RoundTrip_KeepsEveryProbeSetting()
    {
        var settings = new PingSettings
        {
            Address = "127.0.0.2",
            IntervalMilliseconds = 500,
            TimeoutMilliseconds = 200,
            HistoryCapacity = 1234,
            AutoStart = true,
            ShowGrid = false,
            AlwaysOnTop = true,
            LastProbe = ProbeKind.Https,
            HttpsColorMetric = HttpsColorMetric.Tls,
            TcpHost = "127.0.0.3",
            TcpPort = 8443,
            HttpsUrl = "https://example.com/health",
            DnsHost = "example.com",
            DnsServer = "127.0.0.4",
            JitterHost = "127.0.0.5",
            JitterPort = 5060,
            PixelSize = 6,
            LatencyThresholdMilliseconds = 250,
            ColourScale = ColourScale.Grayscale,
            ShowHttpsPhases = true
        };

        var loaded = SettingsXml.Deserialize(SettingsXml.Serialize(settings));

        Assert.Equal(settings.Address, loaded.Address);
        Assert.Equal(settings.IntervalMilliseconds, loaded.IntervalMilliseconds);
        Assert.Equal(settings.TimeoutMilliseconds, loaded.TimeoutMilliseconds);
        Assert.Equal(settings.HistoryCapacity, loaded.HistoryCapacity);
        Assert.Equal(settings.AutoStart, loaded.AutoStart);
        Assert.Equal(settings.ShowGrid, loaded.ShowGrid);
        Assert.Equal(settings.AlwaysOnTop, loaded.AlwaysOnTop);
        Assert.Equal(settings.LastProbe, loaded.LastProbe);
        Assert.Equal(settings.HttpsColorMetric, loaded.HttpsColorMetric);
        Assert.Equal(settings.TcpHost, loaded.TcpHost);
        Assert.Equal(settings.TcpPort, loaded.TcpPort);
        Assert.Equal(settings.HttpsUrl, loaded.HttpsUrl);
        Assert.Equal(settings.DnsHost, loaded.DnsHost);
        Assert.Equal(settings.DnsServer, loaded.DnsServer);
        Assert.Equal(settings.JitterHost, loaded.JitterHost);
        Assert.Equal(settings.JitterPort, loaded.JitterPort);
        Assert.Equal(settings.PixelSize, loaded.PixelSize);
        Assert.Equal(settings.LatencyThresholdMilliseconds, loaded.LatencyThresholdMilliseconds);
        Assert.Equal(settings.ColourScale, loaded.ColourScale);
        Assert.Equal(settings.ShowHttpsPhases, loaded.ShowHttpsPhases);
    }

    [Fact]
    public void RoundTrip_KeepsTabPlacementAndFullScreenTabs()
    {
        var settings = new PingSettings
        {
            TabPlacement = TabPlacement.Left,
            ShowTabsInFullScreen = false
        };

        var loaded = SettingsXml.Deserialize(SettingsXml.Serialize(settings));

        Assert.Equal(TabPlacement.Left, loaded.TabPlacement);
        Assert.False(loaded.ShowTabsInFullScreen);
    }

    [Fact]
    public void RoundTrip_KeepsChartTypesAndTabLoop()
    {
        var settings = new PingSettings
        {
            ShowHeatmapCharts = false,
            ShowSpikeCharts = true,
            ShowBarCharts = true,
            TabLoopEnabled = true,
            TabLoopSeconds = 15
        };

        var loaded = SettingsXml.Deserialize(SettingsXml.Serialize(settings));

        Assert.False(loaded.ShowHeatmapCharts);
        Assert.True(loaded.ShowSpikeCharts);
        Assert.True(loaded.ShowBarCharts);
        Assert.True(loaded.TabLoopEnabled);
        Assert.Equal(15, loaded.TabLoopSeconds);
    }

    [Fact]
    public void Deserialize_FileWithoutChartTypeKeys_ShowsHeatmapOnly()
    {
        const string xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <PingSettings>
              <Address>192.0.2.10</Address>
            </PingSettings>
            """;

        var loaded = SettingsXml.Deserialize(xml);

        Assert.True(loaded.ShowHeatmapCharts);
        Assert.False(loaded.ShowSpikeCharts);
        Assert.False(loaded.ShowBarCharts);
        Assert.False(loaded.TabLoopEnabled);
        Assert.Equal(10, loaded.TabLoopSeconds);
    }

    [Fact]
    public void Deserialize_FileWithoutTabKeys_UsesTopAndShowsTabs()
    {
        const string xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <PingSettings>
              <Address>192.0.2.10</Address>
            </PingSettings>
            """;

        var loaded = SettingsXml.Deserialize(xml);

        Assert.Equal(TabPlacement.Top, loaded.TabPlacement);
        Assert.True(loaded.ShowTabsInFullScreen);
    }

    [Fact]
    public void Deserialize_LegacyFileWithoutNewKeys_UsesDefaults()
    {
        const string legacy = """
            <?xml version="1.0" encoding="utf-8"?>
            <PingSettings xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
              <Address>192.0.2.10</Address>
              <IntervalMilliseconds>2000</IntervalMilliseconds>
              <TimeoutMilliseconds>500</TimeoutMilliseconds>
              <HistoryCapacity>1000</HistoryCapacity>
              <AutoStart>false</AutoStart>
              <ShowGrid>true</ShowGrid>
              <AlwaysOnTop>false</AlwaysOnTop>
            </PingSettings>
            """;

        var loaded = SettingsXml.Deserialize(legacy);

        Assert.Equal("192.0.2.10", loaded.Address);
        Assert.Equal(2000, loaded.IntervalMilliseconds);
        Assert.Equal(ProbeKind.Ping, loaded.LastProbe);
        Assert.Equal(HttpsColorMetric.Total, loaded.HttpsColorMetric);
        Assert.Equal("127.0.0.1", loaded.TcpHost);
        Assert.Equal(80, loaded.TcpPort);
        Assert.Equal(5060, loaded.JitterPort);
        Assert.Equal(string.Empty, loaded.DnsServer);
        Assert.Equal(4, loaded.PixelSize);
        Assert.Equal(0, loaded.LatencyThresholdMilliseconds);
        Assert.Equal(ColourScale.Default, loaded.ColourScale);
        Assert.False(loaded.ShowHttpsPhases);
    }

    [Fact]
    public void Deserialize_RejectsDtd()
    {
        const string xml = """
            <?xml version="1.0"?>
            <!DOCTYPE PingSettings [<!ENTITY test "value">]>
            <PingSettings><Address>&test;</Address></PingSettings>
            """;

        var exception = Record.Exception(() => SettingsXml.Deserialize(xml));

        Assert.NotNull(exception);
        Assert.Contains("DTD", exception!.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Deserialize_RejectsInvalidDocument()
    {
        Assert.Throws<InvalidOperationException>(() => SettingsXml.Deserialize("<NotSettings />"));
    }
}
