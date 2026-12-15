using VisualPing.Models;
using VisualPing.Services;
using VisualPing.ViewModels;

namespace VisualPing.Tests;

public sealed class ChartGroupSettingsTests
{
    [Fact]
    public void Groups_RoundTripKeepsNameColourAndCharts()
    {
        var settings = new PingSettings
        {
            TabGroups = new List<string> { "Servers", "Network" },
            Groups = new List<ChartGroupSettings>
            {
                new()
                {
                    Name = "Web",
                    TabGroup = "Servers",
                    ColourHex = "#22C55E",
                    PixelSize = 6,
                    ShowSpikeCharts = true,
                    ProbeKind = ProbeKind.Https,
                    ChartLayoutMode = ChartLayoutMode.Tiled,
                    Charts = new List<ChartSettings>
                    {
                        new() { Name = "api", ProbeKind = ProbeKind.Https, HttpsUrl = "https://api.example.com/" }
                    }
                },
                new()
                {
                    Name = "Edge",
                    TabGroup = "Network",
                    ColourHex = "#EF4444",
                    Charts = new List<ChartSettings> { new() { Name = "edge", Address = "10.0.0.1" } }
                }
            }
        };

        var loaded = SettingsXml.Deserialize(SettingsXml.Serialize(settings));

        Assert.Equal(2, loaded.Groups.Count);
        Assert.Equal("Web", loaded.Groups[0].Name);
        Assert.Equal("#22C55E", loaded.Groups[0].ColourHex);
        Assert.Equal(6, loaded.Groups[0].PixelSize);
        Assert.True(loaded.Groups[0].ShowSpikeCharts);
        Assert.Equal(ChartLayoutMode.Tiled, loaded.Groups[0].ChartLayoutMode);
        Assert.Single(loaded.Groups[0].Charts);
        Assert.Equal("api", loaded.Groups[0].Charts[0].Name);
        Assert.Equal("Edge", loaded.Groups[1].Name);
        Assert.Equal("10.0.0.1", loaded.Groups[1].Charts[0].Address);
        Assert.Equal(new[] { "Servers", "Network" }, loaded.TabGroups);
        Assert.Equal("Servers", loaded.Groups[0].TabGroup);
        Assert.Equal("Network", loaded.Groups[1].TabGroup);
    }

    [Fact]
    public void OldFileWithoutGroups_StillLoadsItsFlatCharts()
    {
        var settings = new PingSettings
        {
            Address = "8.8.8.8",
            Charts = new List<ChartSettings>
            {
                new() { Name = "dns", Address = "8.8.8.8" },
                new() { Name = "web", HttpsUrl = "https://example.com/" }
            }
        };

        var loaded = SettingsXml.Deserialize(SettingsXml.Serialize(settings));

        Assert.Empty(loaded.Groups);
        Assert.Empty(loaded.TabGroups);
        Assert.Equal(2, loaded.Charts.Count);
        Assert.Equal("8.8.8.8", loaded.Address);
    }

    [Fact]
    public void OldXmlWithTabsButNoGroupData_PutsAllTabsInOneGroupNamedGroup1()
    {
        const string xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <PingSettings>
              <Address>192.0.2.10</Address>
              <Groups>
                <ChartGroupSettings>
                  <Name>Web</Name>
                  <Charts>
                    <ChartSettings><Name>api</Name><Address>10.0.0.1</Address></ChartSettings>
                  </Charts>
                </ChartGroupSettings>
                <ChartGroupSettings>
                  <Name>Edge</Name>
                  <Charts>
                    <ChartSettings><Name>edge</Name><Address>10.0.0.2</Address></ChartSettings>
                  </Charts>
                </ChartGroupSettings>
              </Groups>
            </PingSettings>
            """;

        var loaded = SettingsXml.Deserialize(xml);
        Assert.Empty(loaded.TabGroups);
        Assert.All(loaded.Groups, tab => Assert.Equal(string.Empty, tab.TabGroup));

        var resolved = MainWindowViewModel.ResolveTabGroups(loaded);

        var group = Assert.Single(resolved);
        Assert.Equal("Group 1", group.Group.Name);
        Assert.Equal(new[] { "Web", "Edge" }, group.Tabs.Select(tab => tab.Name));
    }

    [Fact]
    public void NewGroup_StartsWithTheFirstColour()
    {
        var group = new ProbeGroup();

        Assert.Equal(ProbeGroup.Colours[0], group.ColourHex);
        Assert.Equal("0", group.ChartCountText);
    }
}
