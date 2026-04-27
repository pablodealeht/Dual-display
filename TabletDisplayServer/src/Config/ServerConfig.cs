namespace TabletDisplayServer.Config;

public sealed class StreamResolution
{
    public int Width { get; set; } = 1280;
    public int Height { get; set; } = 720;
}

public sealed class ServerConfig
{
    public int TargetMonitorIndex { get; set; } = 0;
    public StreamResolution StreamResolution { get; set; } = new();
    public int TargetFps { get; set; } = 60;
    public int TargetBitrateKbps { get; set; } = 10000;
    public int ListenPort { get; set; } = 5000;
    public string EncoderPreference { get; set; } = "auto";
    public bool VirtualMonitorEnabled { get; set; } = false;
    public Dictionary<string, string> MonitorNames { get; set; } = new();

    public int TcpControlPort => ListenPort + 1;

    public string GetMonitorName(int index, string defaultName) =>
        MonitorNames.TryGetValue(index.ToString(), out var name) && !string.IsNullOrWhiteSpace(name)
            ? name : defaultName;
}
