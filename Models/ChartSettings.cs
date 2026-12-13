namespace VisualPing.Models;

public sealed class ChartSettings
{
    public string Name { get; set; } = string.Empty;
    public ProbeKind ProbeKind { get; set; } = ProbeKind.Ping;
    public string Address { get; set; } = "127.0.0.1";
    public string TcpHost { get; set; } = "127.0.0.1";
    public int TcpPort { get; set; } = 80;
    public string HttpsUrl { get; set; } = "https://example.com/";
    public string DnsHost { get; set; } = "example.com";
    public string DnsServer { get; set; } = string.Empty;
    public string JitterHost { get; set; } = "127.0.0.1";
    public int JitterPort { get; set; } = 5060;
    public int HistoryCapacity { get; set; } = 50000;
    public bool ShowHttpsPhases { get; set; }
}