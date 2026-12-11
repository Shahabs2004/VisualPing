using VisualPing.Models;

namespace VisualPing.Services;

public interface IProbeTransport
{
    Task<ProbeMeasurement> PingAsync(string host, int timeoutMilliseconds, CancellationToken cancellationToken);
    Task<ProbeMeasurement> TcpConnectAsync(string host, int port, int timeoutMilliseconds, CancellationToken cancellationToken);
    Task<ProbeMeasurement> HttpsAsync(string url, int timeoutMilliseconds, CancellationToken cancellationToken);
    Task<ProbeMeasurement> DnsAsync(string host, string? server, int timeoutMilliseconds, CancellationToken cancellationToken);
    Task<ProbeMeasurement> JitterAsync(string host, int port, int timeoutMilliseconds, CancellationToken cancellationToken);
}
