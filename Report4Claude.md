# Report: VisualPing - five probes on one heatmap

Branch: `feat/probes`. Not merged into `master`.
The old ping behaviour and the settings file format are unchanged, except where this report says so.

## What changed and why

VisualPing was a ping-only tool: one graph control, one sample model, one service.
The ping logic was mixed with the drawing and the statistics. This work adds four more
network probes and shows every probe on the same heatmap.

### One sample model for every probe

- `Models/ProbeKind.cs` - Ping, Tcp, Https, Dns, Jitter.
- `Models/ProbeSample.cs` - one sample for any probe: time, success, error text, value, colour class.
- `Models/ProbeMeasurement.cs` - a detailed result: total time, DNS time, connect time, TLS time,
  first byte time, status code, address count, gap time, loss. A probe fills only the fields it has.
- `Models/ProbeRequest.cs` - the target for one probe run (host, port, URL, DNS server, interval).
- `Models/ProbeHistory.cs` - the ring buffer. It holds `ProbeSample` values. The capacity, the
  statistics and the loss count work the same for every probe.
- Renamed to keep one name per thing: `IPingHistory` to `IProbeHistory`,
  `PingHistoryStatistics` to `ProbeHistoryStatistics`, `PingSample` to `ProbeSample`,
  `PingHistory` to `ProbeHistory`, `PingGraphControl` to `ProbeHeatmapControl`,
  `IPingMonitorService` to `IProbeMonitorService`, `PingMonitorService` to `ProbeMonitorService`.

### Transports

`Services/IProbeTransport.cs` is the only interface the service and the view model use.
`Services/SystemProbeTransport.cs` does the real work:

| Probe | How it works |
| --- | --- |
| Ping | ICMP echo, as before |
| TCP | `TcpClient` connect, then the socket closes |
| HTTPS | DNS, TCP connect, TLS and first byte, then the total. Sends HEAD and uses GET when HEAD is refused. Follows at most two redirects. A non-2xx status is a failed sample. The timeout applies to each step, not to the total. |
| DNS | The system resolver, or one UDP query to the server you type. `Services/DnsWireFormat.cs` builds and reads the packet, so a custom server needs no library. |
| Jitter | Small UDP datagrams at a fixed rate. The sample value is the gap from the last successful send. A failed send counts as loss. The first packet has no gap. |

The HTTP client is built by hand (`TcpClient` + `SslStream`) so the project keeps no new package.

`SystemProbeTransport` got one optional constructor parameter: a
`RemoteCertificateValidationCallback`. The app passes nothing and uses the normal validation.
The tests use it to trust the local self-signed certificate.

`App.xaml.cs` registers the transport with a small factory,
`builder.Services.AddSingleton<IProbeTransport>(_ => new SystemProbeTransport());`,
so the optional parameter stays out of the DI container.

### Colour and legend

`Controls/ProbeColourMap.cs` turns a sample into a colour for the current probe. It has no UI code,
so the tests can check it.

- Bright green to dark green as the value rises to the timeout.
- Red for a failed sample.
- Cadet blue for destination network unreachable, magenta for destination host unreachable (ping only).
- Black for an empty cell.
- Jitter: green means the gap was close to the chosen interval.
- HTTPS coloured by total time: the scale is 4 x the timeout, because each of the four steps gets
  its own timeout.

The legend under the map names these colours for the current probe.

### Window

- The map fills the left side. The right panel shows the statistics, the quick settings and the
  probe fields that fit the selected probe.
- The probe picker is in the bottom bar. Only the fields for the selected probe are shown, so the
  panel fits on a 768 px high screen.
- Switching the probe clears the in-memory history. One map holds one kind of sample.
- The dotted focus border around the map was removed (`a4b5dfa`).

### Settings

`Services/SettingsXml.cs` reads and writes the XML file. Old files still load: a missing key keeps
its default. New keys: `LastProbe`, `HttpsColorMetric`, `TcpHost`, `TcpPort`, `HttpsUrl`,
`DnsHost`, `DnsServer`, `JitterHost`, `JitterPort`.

### Tests and CI

- `tests/VisualPing.Tests/VisualPing.Tests.csproj` - new xUnit project, added to `VisualPing.sln`.
- `tests/VisualPing.Tests/SystemProbeTransportTests.cs` - 9 tests of the HTTPS probe against a local
  server: HEAD, GET fallback, redirect (including the two-redirect limit), non-2xx, TLS time,
  per-step timeout, and a rejected untrusted certificate.
- `tests/VisualPing.Tests/LoopbackHttpServer.cs` - a TCP-level HTTP and TLS server on `127.0.0.1`.
  It records the method and the path, and one test sets the answer.
- `tests/VisualPing.Tests/SelfSignedCertificate.cs` - a certificate made in memory with
  `CertificateRequest` (ECDsa P-256, SAN `127.0.0.1` and `localhost`).
- Other new tests: `ProbeHistoryTests`, `ProbeMonitorServiceTests`, `ProbeSampleFactoryTests`,
  `ProbeColourMapTests`, `DnsWireFormatTests`, `SettingsXmlTests`.
- `tests/VisualPing.Tests/ManualNetworkTests.cs` - 4 tests that use the real network. They are
  marked `Skip` so a build machine needs no internet.
- `.github/workflows/ci.yml` - build and test on every push and on every pull request.
  Runner `windows-latest`, because both projects target `net10.0-windows`.
  Permission `contents: read`. No publish, no secrets.

## Files changed

- `Models/` - new: `ProbeKind`, `ProbeSample`, `ProbeMeasurement`, `ProbeRequest`, `ProbeHistory`,
  `ProbeHistoryStatistics`, `IProbeHistory`, `HttpsColorMetric`. Removed the old `Ping*` files.
- `Services/` - new: `IProbeTransport`, `SystemProbeTransport`, `DnsWireFormat`, `SettingsXml`.
  Renamed `PingMonitorService` to `ProbeMonitorService`, `IPingMonitorService` to
  `IProbeMonitorService`. `WpfSettingsService` writes and reads the new keys.
- `Controls/` - new `ProbeColourMap`. Renamed `PingGraphControl` to `ProbeHeatmapControl`.
- `ViewModels/MainWindowViewModel.cs` - probe selection, the fields for each probe, the legend text,
  the auto-start, and the settings load and save.
- `MainWindow.xaml`, `MainWindow.xaml.cs`, `App.xaml`, `App.xaml.cs` - the new layout, the panel and
  the transport registration.
- `VisualPing.csproj`, `VisualPing.sln` - added the test project.
- `README.md` - new. The probes, the legend, the per-step timeout, the 4 x scale, the settings keys.
- `tests/VisualPing.Tests/` - the test project and the files listed above.
- `.github/workflows/ci.yml` - new.

No change to `App.config` or to the release workflow.

## Tests

Real output on this machine (Windows, .NET SDK 11.0.100):

```
dotnet build VisualPing.sln --configuration Release
Build succeeded.  0 Warning(s)  0 Error(s)

dotnet test tests/VisualPing.Tests/VisualPing.Tests.csproj --configuration Release --no-build
Passed!  - Failed: 0, Passed: 47, Skipped: 4, Total: 51, Duration: 1 s - VisualPing.Tests.dll (net10.0)
```

The 4 skipped tests are the manual network tests.

The test order matters in one place: `LoopbackHttpServer` accepts one connection at a time.
Each transport test starts and stops its own server, so the tests do not share a port.

## What is not tested

- **Real network paths: NOT TESTED by the automatic run.** The 4 manual tests need the real
  network and are skipped. The machine's network is slow (`example.com` takes 1.2 to 2 s), so a
  real HTTPS run needs a timeout of about 5000 ms.
- The ping transport is not covered by a new test. Its code did not change.
- The TCP, DNS and jitter transports have no transport-level test. Their sample building and the
  history and statistics logic are tested with a fake transport.
- ICMP and UDP loss on a real lossy link: NOT TESTED.
- The window was checked by hand on this machine at about 768 px height. No other screen size,
  no high-DPI screen and no other Windows version was checked.
- The CI workflow parses as valid YAML, but it was not run on GitHub from this machine.

## Checklist for the next check

1. Run the app and start each probe once: ping, TCP, HTTPS, DNS, jitter.
2. Check the legend colours match the probe you picked.
3. Save settings, then load them. An old settings file must still load.
4. Switch the probe. The map must clear and the fields of the new probe must show.
5. On CI: the `build-and-test` job must be green on a pull request.
