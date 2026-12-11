using VisualPing.Services;

namespace VisualPing.Tests;

/// <summary>
/// HTTPS probe checks against a server on 127.0.0.1. They need no network
/// connection and no installed certificate.
/// </summary>
public sealed class SystemProbeTransportTests
{
    private const int Timeout = 2000;

    [Fact]
    public async Task Https_StatusOk_IsASuccessfulSample()
    {
        await using var server = LoopbackHttpServer.Start(_ => LoopbackHttpServer.Answer(200, "OK"));
        var transport = new SystemProbeTransport();

        var measurement = await transport.HttpsAsync(server.BaseUrl + "/page", Timeout, CancellationToken.None);

        Assert.True(measurement.Success, measurement.Error);
        Assert.Equal(200, measurement.StatusCode);
        Assert.NotNull(measurement.TotalMilliseconds);
        Assert.NotNull(measurement.ConnectMilliseconds);
        Assert.NotNull(measurement.FirstByteMilliseconds);
        Assert.Null(measurement.TlsMilliseconds);

        var request = Assert.Single(server.Requests);
        Assert.Equal("HEAD", request.Method);
        Assert.Equal("/page", request.Path);
    }

    [Fact]
    public async Task Https_WithTls_MeasuresTheHandshake()
    {
        using var certificate = SelfSignedCertificate.Create();
        await using var server = LoopbackHttpServer.Start(_ => LoopbackHttpServer.Answer(200, "OK"), certificate);
        var transport = new SystemProbeTransport((_, _, _, _) => true);

        var measurement = await transport.HttpsAsync(server.TlsUrl, Timeout, CancellationToken.None);

        Assert.True(measurement.Success, measurement.Error);
        Assert.Equal(200, measurement.StatusCode);
        Assert.True(measurement.TlsMilliseconds > 0, $"The TLS time was {measurement.TlsMilliseconds} ms.");
        Assert.NotNull(measurement.FirstByteMilliseconds);
    }

    [Fact]
    public async Task Https_WithTls_AnUntrustedCertificateFailsByDefault()
    {
        using var certificate = SelfSignedCertificate.Create();
        await using var server = LoopbackHttpServer.Start(_ => LoopbackHttpServer.Answer(200, "OK"), certificate);
        var transport = new SystemProbeTransport();

        var measurement = await transport.HttpsAsync(server.TlsUrl, Timeout, CancellationToken.None);

        Assert.False(measurement.Success);
        Assert.NotNull(measurement.Error);
        Assert.Null(measurement.StatusCode);
        Assert.Null(measurement.FirstByteMilliseconds);
    }

    [Fact]
    public async Task Https_ServerError_IsAFailedSampleWithTheStatusCode()
    {
        await using var server = LoopbackHttpServer.Start(_ => LoopbackHttpServer.Answer(503, "Service Unavailable"));
        var transport = new SystemProbeTransport();

        var measurement = await transport.HttpsAsync(server.BaseUrl, Timeout, CancellationToken.None);

        Assert.False(measurement.Success);
        Assert.Equal(503, measurement.StatusCode);
        Assert.Equal("HTTP 503", measurement.Error);
        Assert.NotNull(measurement.TotalMilliseconds);
        Assert.NotNull(measurement.FirstByteMilliseconds);
    }

    [Fact]
    public async Task Https_HeadRefused_UsesGet()
    {
        await using var server = LoopbackHttpServer.Start(request =>
            request.Method == "HEAD"
                ? LoopbackHttpServer.Answer(405, "Method Not Allowed")
                : LoopbackHttpServer.Answer(200, "OK"));
        var transport = new SystemProbeTransport();

        var measurement = await transport.HttpsAsync(server.BaseUrl, Timeout, CancellationToken.None);

        Assert.True(measurement.Success, measurement.Error);
        Assert.Equal(200, measurement.StatusCode);
        Assert.Equal(["HEAD", "GET"], server.Requests.Select(request => request.Method));
    }

    [Fact]
    public async Task Https_OneRedirect_IsFollowed()
    {
        await using var server = LoopbackHttpServer.Start(request =>
            request.Path == "/start"
                ? LoopbackHttpServer.Answer(302, "Found", "/final")
                : LoopbackHttpServer.Answer(200, "OK"));
        var transport = new SystemProbeTransport();

        var measurement = await transport.HttpsAsync(server.BaseUrl + "/start", Timeout, CancellationToken.None);

        Assert.True(measurement.Success, measurement.Error);
        Assert.Equal(200, measurement.StatusCode);
        Assert.Equal(["/start", "/final"], server.Requests.Select(request => request.Path));
    }

    [Fact]
    public async Task Https_MoreThanTwoRedirects_IsAFailedSample()
    {
        await using var server = LoopbackHttpServer.Start(_ => LoopbackHttpServer.Answer(302, "Found", "/next"));
        var transport = new SystemProbeTransport();

        var measurement = await transport.HttpsAsync(server.BaseUrl, Timeout, CancellationToken.None);

        Assert.False(measurement.Success);
        Assert.Equal("The request was redirected more than twice.", measurement.Error);
        Assert.Equal(3, server.Requests.Count);
    }

    [Fact]
    public async Task Https_NoResponse_GivesUpAtTheStepTimeout()
    {
        await using var server = LoopbackHttpServer.Start(async (_, token) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), token);
            return LoopbackHttpServer.Answer(200, "OK");
        });
        var transport = new SystemProbeTransport();
        var startedAt = System.Diagnostics.Stopwatch.StartNew();

        var measurement = await transport.HttpsAsync(server.BaseUrl, 300, CancellationToken.None);

        startedAt.Stop();
        Assert.False(measurement.Success);
        Assert.Equal("The HTTPS request timed out after 300 ms.", measurement.Error);
        Assert.Null(measurement.FirstByteMilliseconds);
        Assert.NotNull(measurement.TotalMilliseconds);
        Assert.InRange(startedAt.ElapsedMilliseconds, 250, 10_000);
    }

    [Fact]
    public async Task Https_SlowSteps_EachStepHasItsOwnTimeout()
    {
        await using var server = LoopbackHttpServer.Start(async (request, token) =>
        {
            await Task.Delay(400, token);

            return request.Path switch
            {
                "/step1" => LoopbackHttpServer.Answer(302, "Found", "/step2"),
                "/step2" => LoopbackHttpServer.Answer(302, "Found", "/step3"),
                _ => LoopbackHttpServer.Answer(200, "OK")
            };
        });
        var transport = new SystemProbeTransport();

        var measurement = await transport.HttpsAsync(server.BaseUrl + "/step1", 1000, CancellationToken.None);

        Assert.True(measurement.Success, measurement.Error);
        Assert.True(
            measurement.TotalMilliseconds > 1000,
            $"The total was {measurement.TotalMilliseconds} ms, so the steps did not exceed one timeout.");
    }
}
