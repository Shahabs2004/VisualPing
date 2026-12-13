using VisualPing.Services;

namespace VisualPing.Tests;

/// <summary>
/// Real-network checks. They are skipped by default and must be run by hand,
/// because they need a network connection and may depend on the local firewall.
/// Remove the Skip argument to run one.
/// </summary>
public sealed class ManualNetworkTests
{
    [Fact(Skip = "Manual network test. Remove Skip to run.")]
    public async Task Tcp_ConnectsToTheLoopbackListener()
    {
        var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        var transport = new SystemProbeTransport();

        try
        {
            var measurement = await transport.TcpConnectAsync("127.0.0.1", port, 1000, CancellationToken.None);
            Assert.True(measurement.Success);
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact(Skip = "Manual network test. Remove Skip to run.")]
    public async Task Https_MeasuresEachPhase()
    {
        var transport = new SystemProbeTransport();
        var measurement = await transport.HttpsAsync("https://example.com/", 5000, CancellationToken.None);

        Assert.True(measurement.Success, measurement.Error);
        Assert.True(measurement.TlsMilliseconds >= 0);
        Assert.True(measurement.FirstByteMilliseconds >= 0);
        Assert.Equal(200, measurement.StatusCode);
    }

    [Fact(Skip = "Manual network test. Remove Skip to run.")]
    public async Task Dns_ResolvesAPlaceholderHost()
    {
        var transport = new SystemProbeTransport();
        var measurement = await transport.DnsAsync("example.com", null, 3000, CancellationToken.None);

        Assert.True(measurement.Success, measurement.Error);
        Assert.True(measurement.AddressCount >= 1);
    }

    [Fact(Skip = "Manual network test. Remove Skip to run.")]
    public async Task Ping_LoopbackSucceeds()
    {
        var transport = new SystemProbeTransport();
        var measurement = await transport.PingAsync("127.0.0.1", 1000, CancellationToken.None);

        Assert.True(measurement.Success, measurement.Error);
    }
}
