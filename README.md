# VisualPing

VisualPing is a Windows desktop tool that shows network probes as a live heatmap.
Each 4x4 pixel cell is one sample. The colour shows how good the sample was.

It supports five probes: ping, TCP connect, HTTPS, DNS and jitter.
Only one probe runs at a time. History stays in memory only.

## Probes

| Probe | What it measures | Heatmap value |
| --- | --- | --- |
| Ping | Round trip time to a host | Round trip time |
| TCP | Time to open a TCP connection, then the socket closes | Connect time |
| HTTPS | DNS, TCP connect, TLS and first byte time, then the total. Sends HEAD and uses GET if HEAD is refused. Follows at most two redirects. | Total, DNS, TLS or first byte (you choose) |
| DNS | Time to resolve a host. Uses the system resolver, or a UDP query to the server you type. | Query time |
| Jitter | Time gap between small UDP packets sent at a fixed rate, plus send loss. For SIP and RTP checks. | Gap between packets |

Notes:

- A failed probe makes a failed sample. The run continues.
- HTTPS reports a non-2xx status as a failed sample and shows the status code.
- The jitter probe sends plain UDP datagrams. It does not use RTP headers, echo
  servers, STUN or NAT tests. It sees loss only when the socket reports an error,
  for example when the port is closed. For real call quality, point it at an
  RTP echo endpoint.
- The app never sends data anywhere except the target you enter.

## Colour legend

The legend under the map names the colours for the current probe:

- Bright green: fast. Green fades to dark green as the value rises to the timeout.
- Red: failed sample.
- Cadet blue: destination network unreachable (ping only).
- Magenta: destination host unreachable (ping only).
- Black: empty cell.

For jitter, green means the gap was close to the chosen interval. The first
packet has no gap yet and is shown as on time.

For HTTPS coloured by total time, the scale is four times the timeout, because
the timeout applies to each of DNS, TCP connect, TLS and the first byte.

## Views

- The map fills the left side. The colour rule follows the selected probe.
- Statistics on the right: sample count, current value, average, packet loss,
  duration, and the numbers that fit the probe:
  - TCP: connect time.
  - HTTPS: DNS, TCP connect, TLS, first byte.
  - DNS: address count.
  - Jitter: average gap and loss.
- Quick settings: interval, timeout, history capacity (100 to 50,000), auto-start,
  grid, always on top.
- Double-click the map to switch pure display. In pure display the map fills the
  window and you can drag the window with the mouse.
- The probe picker and its fields are in the bottom bar. Only the fields for the
  selected probe are shown.
- Switching the probe clears the in-memory history, so one map holds one kind
  of sample.

## Settings

Save Settings and Load Settings write an XML file. These keys are saved:

- `Address`, `IntervalMilliseconds`, `TimeoutMilliseconds`, `HistoryCapacity`,
  `AutoStart`, `ShowGrid`, `AlwaysOnTop`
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

The app targets .NET 10 for Windows. Run it from Visual Studio, or start the
built `VisualPing.exe`.

The release workflow (`.github/workflows/release.yml`) publishes
`VisualPing.csproj` only. The test project is not part of a release.

## Tests

The test project uses xUnit. It covers:

- history buffer and statistics,
- settings round trip and old settings files,
- the timing math of each probe,
- redirect-independent sample building with a fake transport,
- the DNS packet format.

Tests use only `127.0.0.1`, `192.0.2.x`, `203.0.113.x` and `example.com`
placeholders. Real-network tests in `ManualNetworkTests.cs` are marked
`Skip` and must be run by hand.
