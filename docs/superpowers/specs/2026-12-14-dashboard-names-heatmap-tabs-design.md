# Web dashboard names, web heatmap, and tabs in the main window

Date: 2026-12-14
Status: awaiting approval

## Intent

The HTTP dashboard is not as useful as the app window, and the app window is hard
to use with many targets. Three changes:

1. The dashboard must show the chart name the user sees in the app.
2. The dashboard must show the heatmap, not only the line ("spike") chart.
3. The main app must group charts in tabs, with editable names and colours, and
   per-tab display settings, so a user can load and group very many items.

## Goals

- Card title on the dashboard is the chart name. Target, probe and tab appear
  below it.
- Each dashboard card can show a heatmap with the same colours as the app.
- A dashboard switch: Heatmap / Line / Both. Default Both. The choice survives a
  page reload.
- The main window has a tab bar. Each tab has a name, a colour and its own
  display settings, and holds its own chart list.
- Import and Add probe put new charts in the selected tab.
- Start All / Stop All act on the selected tab only.

## Non-goals

- Per-tab interval, timeout and history capacity. These stay global.
- A free colour picker. Each tab picks from 8 fixed colours.
- Drag to reorder tabs, or moving charts between tabs.
- Filtering the dashboard by tab, or a login on the HTTP endpoint.
- Changing probe behaviour, metric names or colour rules.
- Rework of the Statistics side panel (see Known limits).

## Constraints

- .NET 10 WPF, CommunityToolkit.Mvvm, no new NuGet packages.
- Settings files written before this change must still load, and must give the
  same charts and the same behaviour.
- `dotnet build VisualPing.sln --configuration Release` and
  `dotnet test tests/VisualPing.Tests/VisualPing.Tests.csproj -c Release` pass.
- Work in three PRs, one per item, in the order 1, 2, 3.

## Item 1 - Names on the dashboard (small)

The chart view model already has `Name` and `DisplayName` (name, else target).
The JSON builder does not send them.

- `/api/charts` chart objects gain `name` (`DisplayName`). The `group` field and
  the `/metrics` `group="..."` label come with tabs in item 3, so this item does
  not add a placeholder.
- Card layout: name in bold, then `target - probe - N samples`.

Files: `ViewModels/MainWindowViewModel.cs`, `Services/HttpMetricsServer.cs`.

## Item 2 - Heatmap on the dashboard (medium)

### Approaches

| Approach | Trade-off |
|---|---|
| **Server sends each sample's colour** | One colour rule for app and web. Payload grows. |
| Page copies the colour rule in JS | Two copies of the same rule drift apart. |
| Server renders a PNG/SVG per chart | Pixel-exact, but heavy with 256 charts. |

Picked: server sends the colour. `ProbeColourMap.GetSampleColor` stays the only
place that decides colour, and `ProbeColourMap.GetLegend` gives the legend.

### Payload

`/api/charts` keeps its shape but gets smaller and carries colours:

```json
[{"group":"Web","name":"api 1","target":"api.example.com (Ping)",
  "probe":"Ping",
  "palette":["#00ff00","#40ff00","#ff0000"],
  "legend":[{"c":"#00ff00","label":"Fast"},{"c":"#ff0000","label":"Failed"}],
  "samples":[[12.3,0],[15.1,1],[null,2]]}]
```

- A sample is `[latency, colourIndex]`. `latency` is null on failure.
  `colourIndex` points into that chart's `palette`, which holds only the
  colours that chart uses.
- The timestamp is dropped. Nothing on the page shows time, and `t` was most of
  the old payload.
- Each chart object also gains `group` (its tab name) in item 3.
- At most 120 samples per chart (was 200). With 256 charts a poll is then about
  350 KB on localhost.
- The JSON is built with a `StringBuilder`, not `JsonSerializer`.

### Page

- Top bar: `Heatmap | Line | Both`, stored in `localStorage`.
- Heatmap: a canvas of 420x160, 6 px cells, columns = `floor(width / 6)`, cells
  filled in sample order, black background, white outline on the newest cell.
  This matches the app's `ProbeHeatmapControl` layout rules.
- Legend chips come from each chart's `legend`.
- Each card keeps its canvas between polls and is only redrawn, instead of
  rebuilding the whole list, so 256 charts stay usable.
- A card whose target list is empty shows "No samples yet."

Files: `Services/ChartsJsonBuilder.cs` (new, pure and testable),
`ViewModels/MainWindowViewModel.cs`, `Services/HttpMetricsServer.cs`.

## Item 3 - Tabs (large)

### Approaches

| Approach | Trade-off |
|---|---|
| **Group model plus a tab bar** | Clear model, one chart list per tab, real tabs. |
| Filter combo on the flat chart list | Cheapest, but no names, colours or per-tab settings. |
| One window per group | Many windows, no single tab bar, harder to start and stop. |

Picked: the group model. It gives names, colours, per-tab settings and a plain
chart list per tab.

### Model

New `ViewModels/ProbeGroup.cs`:

- `Name` (default "Tab 1"), `ColorHex` (one of 8 palette colours), `IsEditing`
  (inline rename).
- `Charts` (`ObservableCollection<ProbeChart>`). May be empty.
- Display settings: `PixelSize`, `SelectedColourScale`, `SelectedHttpsMetric`,
  `ShowSpikeCharts`, `ShowGrid`, `ChartLayoutMode`, `SelectedProbe`.

Palette: Slate `#64748B`, Blue `#3B82F6`, Green `#22C55E`, Amber `#F59E0B`,
Red `#EF4444`, Violet `#A855F7`, Cyan `#06B6D4`, Rose `#F43F5E`.

### View model

- `Groups` (`ObservableCollection<ProbeGroup>`), `SelectedGroup`.
- `Charts` becomes `SelectedGroup.Charts` and raises `PropertyChanged` when the
  tab changes, so existing bindings and the layout code keep working.
- The display properties on the view model (`PixelSize`, `SelectedColourScale`,
  `SelectedHttpsMetric`, `ShowSpikeCharts`, `ShowGrid`, `ChartLayoutMode`,
  `SelectedProbe`) become pass-throughs to `SelectedGroup`. All notifications for
  them fire when the tab changes.
- The first chart of the app is no longer special: `IsRemovable` is true
  everywhere, `RemoveProbe` drops the `Charts.Count <= 1` rule, and an empty tab
  is allowed. The "Start monitoring to see probe history" text binds to a
  `IsSelectedTabEmpty` property.
- Start All / Stop All and `ToggleProbeCommand` act on `SelectedGroup.Charts`.
  The button text follows `SelectedGroup.Charts.Any(c => c.IsRunning)`.
- Auto-start starts the first tab.
- Commands: `AddGroup`, `CloseGroup`, `DuplicateGroup`, `SetGroupColour`,
  `RenameGroup`.

### Tab bar

- A `DockPanel` row between the header and the chart host: a `TabControl`
  (ItemsSource `Groups`, SelectedItem `SelectedGroup`) and a `+` button on the
  right that adds a tab.
- Header: 10 px colour swatch, name, chart count in grey, and a pencil button
  that sets `IsEditing`. While editing, a `TextBox` replaces the name; Enter or
  lost focus ends the edit.
- Right-click menu on a header: Rename, Colour (8 items with a check on the
  current one), Duplicate, Close. Close stops that tab's monitors and disposes
  its charts.
- The selected tab's colour shows as a 3 px line above the chart host.

### Settings

- New `Models/ChartGroupSettings.cs`: `Name`, `ColorHex`, the seven display
  settings, `ProbeKind` and `Charts` (`List<ChartSettings>`).
- `PingSettings.Groups` (`List<ChartGroupSettings>`).
- Load: if `Groups` has items, use them. Else wrap the old flat `Charts` (or the
  old single-chart fields) in one group named "Default" with the global display
  settings. This keeps old files working.
- Save: write `Groups`, and also write `Charts` as the flattened list so an older
  build still finds charts.

Files: `ViewModels/ProbeGroup.cs`, `Models/ChartGroupSettings.cs`,
`Models/PingSettings.cs`, `ViewModels/MainWindowViewModel.cs`, `MainWindow.xaml`,
`MainWindow.xaml.cs`, `App.xaml` (tab styles).

## Known limits

- The Statistics side panel keeps showing the injected (first) monitor, as it
  does today. Per-chart numbers stay in each chart's popup.
- A poll still sends every sample. If 256 charts feel slow, the next step is a
  `since` parameter that sends only new samples.

## Tests

- `ChartsJsonBuilderTests` (new): name and group present; a failure sample points
  at a red palette entry; the sample cap holds; palette indices are in range.
- `SettingsXmlTests` additions: an old file with a flat `Charts` list loads as one
  group; a round trip keeps group name, colour and display settings.
- The tab logic runs in the view model, which the test project does not build. It
  is checked by build and by a manual run.

## Check plan

1. `dotnet build VisualPing.sln --configuration Release`.
2. `dotnet test tests/VisualPing.Tests/VisualPing.Tests.csproj -c Release`.
3. Manual, by the user: make two tabs with names and colours, import into one,
   start it, open the dashboard, switch Heatmap / Line / Both, compare colours
   with the app window.

I cannot see the WPF window or the browser page, so I cannot confirm how they
look. The build and the tests are what I can check.

## Open questions for the plan

None. These are my calls, made in line with the answers given:
name, colour and display settings per tab; Start All on the current tab;
heatmap colours from the server; Heatmap / Line / Both switch.
