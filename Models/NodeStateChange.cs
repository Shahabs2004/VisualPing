namespace VisualPing.Models;

public sealed record NodeStateChange(DateTimeOffset Timestamp, bool IsUp)
{
    public string StateText => IsUp ? "Up" : "Down";
    public string TimeText => Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
}
