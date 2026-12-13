# VisualPing

[![CI](https://github.com/Shahabs2004/VisualPing/actions/workflows/ci.yml/badge.svg)](https://github.com/Shahabs2004/VisualPing/actions/workflows/ci.yml)
[![Release](https://github.com/Shahabs2004/VisualPing/actions/workflows/release.yml/badge.svg)](https://github.com/Shahabs2004/VisualPing/actions/workflows/release.yml)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/platform-Windows-0078D6)](https://www.microsoft.com/windows)
[![License](https://img.shields.io/badge/license-not%20specified-lightgrey)](#license)

🌐 **Languages:** [English](README.md) · [Persian (فارسی)](docs/i18n/README.fa.md) · [French (Français)](docs/i18n/README.fr.md) · [Chinese (中文)](docs/i18n/README.zh.md)

VisualPing is a Windows desktop tool that probes a network target and shows every sample as a live heatmap.
Each 4x4 pixel cell is one sample. The colour of the cell shows how good that sample was.

It supports five probes: ping, TCP connect, HTTPS, DNS, and jitter.
You can run many charts at once, each with its own probe and target.

## Features

- Five probe types on one heatmap: ping, TCP, HTTPS, DNS, jitter.
- Many charts at once. Add, remove, name, and sort charts.
- Four layouts: auto, horizontal, vertical, tiled.
- Click a chart to open its info popup. The popup shows target, sample count, success percent, loss, and full statistics.
- Per-chart settings dialog (interval, timeout, history size, HTTPS phases).
- Import addresses from a text file. Export all charts to one CSV.
- Save and load all settings to an XML file. Old settings files still load.
- Pure display mode: the map fills the window and you can drag the window.
- Auto-start, grid, always on top, pixel size, latency threshold.
- Colour legend that follows the selected probe.

## Probes

| Probe | What it measures | Heatmap value |
| --- | --- | --- |
| Ping | Round trip time to a host | Round trip time |
| TCP | Time to open a TCP connection, then the socket closes | Connect time |
| HTTPS | DNS, TCP connect, TLS, and first byte time, then the total. Sends HEAD and uses GET if HEAD is refused. Follows at most two redirects. | Total, DNS, TLS, or first byte (you choose) |
| DNS | Time to resolve a host. Uses the system resolver, or a UDP query to the server you type. | Query time |
| Jitter | Time gap between small UDP packets sent at a fixed rate, plus send loss. For SIP and RTP checks. | Gap between packets |

Notes:

- A failed probe makes a failed sample. The run continues.
- HTTPS reports a non-2xx status as a failed sample and shows the status code.
- The jitter probe sends plain UDP datagrams. It does not use RTP headers, echo servers, STUN, or NAT tests. It sees loss only when the socket reports an error, for example when the port is closed. For real call quality, point it at an RTP echo endpoint.
- The app never sends data anywhere except the target you enter.

## Colour legend

The legend under the map names the colours for the current probe:

- Bright green: fast. Green fades to dark green as the value rises to the timeout.
- Red: failed sample.
- Cadet blue: destination network unreachable (ping only).
- Magenta: destination host unreachable (ping only).
- Black: empty cell.

For jitter, green means the gap was close to the chosen interval. The first packet has no gap yet and is shown as on time.

For HTTPS coloured by total time, the scale is four times the timeout, because the timeout applies to each of DNS, TCP connect, TLS, and the first byte.

## Views

- The map fills the left side. The colour rule follows the selected probe.
- Statistics on the right: sample count, current value, average, packet loss, duration, and the numbers that fit the probe.
  - TCP: connect time.
  - HTTPS: DNS, TCP connect, TLS, first byte.
  - DNS: address count.
  - Jitter: average gap and loss.
- Quick settings: interval, timeout, history capacity (100 to 50,000), auto-start, grid, always on top.
- Double-click the map to switch to pure display. In pure display the map fills the window and you can drag the window with the mouse.
- The probe picker and its fields are in the bottom bar. Only the fields for the selected probe are shown.
- Switching the probe clears the in-memory history, so one map holds one kind of sample.

## Multiple charts

- The first chart is the primary chart. It drives the global statistics and the main probe selection.
- Add more charts with the add button. Remove a chart with its remove button. The primary chart cannot be removed.
- Give a chart a name. If no name is set, the target is shown.
- Sort charts by name, IP address, or probe type.
- Each chart has its own probe, target, history, and settings.
- Click a chart to open its info popup. Click outside the popup to close it.

## Import and export

- Import addresses from a text file. One address per line. Lines starting with `#` and blank lines are ignored.
- Optional prefix sets the probe type: `ping:`, `tcp:`, `https:`, `dns:`, `jitter:`. With no prefix, the selected probe type is used.
- `tcp` / `jitter`: host or host:port (default ports 80 and 5060).
- `dns`: host or host,server.
- `https`: full URL.
- `ping`: host.
- Append `| Name` to give a chart a name.
- `import-sample.txt` is shipped with the app and shows the format.
- Export all charts to one CSV file. The CSV has one row per sample, with chart index, target, timestamp, kind, success, latency, DNS, connect, TLS, first byte, address count, status code, and error.

## Settings

Save Settings and Load Settings write an XML file. These keys are saved:

- `Address`, `IntervalMilliseconds`, `TimeoutMilliseconds`, `HistoryCapacity`, `AutoStart`, `ShowGrid`, `AlwaysOnTop`
- `LastProbe`, `HttpsColorMetric`
- `TcpHost`, `TcpPort`
- `HttpsUrl`
- `DnsHost`, `DnsServer`
- `JitterHost`, `JitterPort`

Old settings files stay valid. A file without the new keys loads with defaults.

## Build

```sh
dotnet build -c Release
dotnet test tests/VisualPing.Tests/VisualPing.Tests.csproj -c Release
```

The app targets .NET 10 for Windows. Run it from Visual Studio, or start the built `VisualPing.exe`.

The release workflow (`.github/workflows/release.yml`) publishes `VisualPing.csproj` only. The test project is not part of a release.

## Tests

The test project uses xUnit. It covers:

- history buffer and statistics,
- settings round trip and old settings files,
- the timing math of each probe,
- redirect-independent sample building with a fake transport,
- the DNS packet format.

Tests use only `127.0.0.1`, `192.0.2.x`, `203.0.113.x`, and `example.com` placeholders. Real-network tests in `ManualNetworkTests.cs` are marked `Skip` and must be run by hand.

## CI and releases

- `.github/workflows/ci.yml` builds and tests on every push and pull request.
- `.github/workflows/release.yml` publishes on a tag push, or by manual dispatch with an existing tag.
- Pushing a tag like `v2.5.0` triggers a release with three zip files: multi-file, single-file, and self-contained single-file.

## License

No license file is included in this repository. All rights are reserved by default. Contact the author before reuse.