using System.Diagnostics;
using FFmpeg.AutoGen;
using TabletDisplayServer.Capture;
using TabletDisplayServer.Config;
using TabletDisplayServer.Encoding;
using TabletDisplayServer.Input;
using TabletDisplayServer.Network;

namespace TabletDisplayServer;

public record ServerStats(double Fps, long EncodeMs, long SendMs, int Dropped, bool HasClient);

public sealed class ServerService : IDisposable
{
    public event Action<string>? StatusChanged;
    public event Action<ServerStats>? StatsUpdated;
    public event Action<int, int>? DeviceConnected;
    public event Action<int>? MonitorSwitchRequested;

    private readonly ServerConfig _config;
    private IEncoder? _encoder;
    private DxgiCapture? _capture;
    private TcpVideoStreamer? _videoStreamer;
    private TcpControlChannel? _tcpControl;
    private UdpDiscoveryBeacon? _beacon;
    private CancellationTokenSource? _cts;
    private Task? _runTask;

    public bool IsRunning => _runTask is { IsCompleted: false };

    public ServerService(ServerConfig config)
    {
        _config = config;
        ffmpeg.RootPath = AppContext.BaseDirectory;
    }

    public static string GetLocalIp()
    {
        try
        {
            using var socket = new System.Net.Sockets.Socket(
                System.Net.Sockets.AddressFamily.InterNetwork,
                System.Net.Sockets.SocketType.Dgram, 0);
            socket.Connect("8.8.8.8", 65530);
            return (socket.LocalEndPoint as System.Net.IPEndPoint)?.Address.ToString() ?? "—";
        }
        catch { return "—"; }
    }

    public static List<(int Index, string Name, int Width, int Height)> ListMonitors()
    {
        var monitors = new List<(int, string, int, int)>();
        using var factory = new SharpDX.DXGI.Factory1();
        int idx = 0;
        foreach (var adapter in factory.Adapters1)
        {
            foreach (var output in adapter.Outputs)
            {
                var desc = output.Description;
                var b = desc.DesktopBounds;
                monitors.Add((idx, desc.DeviceName.Trim(), b.Right - b.Left, b.Bottom - b.Top));
                output.Dispose();
                idx++;
            }
            adapter.Dispose();
        }
        return monitors;
    }

    public void Start()
    {
        if (IsRunning) return;
        _cts = new CancellationTokenSource();
        _runTask = Task.Run(() => RunAsync(_cts.Token));
    }

    public async Task StopAsync()
    {
        _cts?.Cancel();
        if (_runTask != null)
            try { await _runTask; } catch { }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        try
        {
            StatusChanged?.Invoke("Inicializando encoder...");
            _encoder = SelectEncoder();

            StatusChanged?.Invoke("Inicializando captura...");
            _capture = new DxgiCapture(_config.TargetMonitorIndex);
            _capture.Initialize();

            _videoStreamer = new TcpVideoStreamer(_config.ListenPort);
            var touchSim = new TouchInputSimulator();
            _tcpControl = new TcpControlChannel(_config, touchSim);
            _tcpControl.Start();

            _beacon = new UdpDiscoveryBeacon(5002, _config.ListenPort, _config.TcpControlPort);
            _beacon.Start();

            _tcpControl.DeviceConnected += (w, h) => DeviceConnected?.Invoke(w, h);
            _tcpControl.MonitorSwitchRequested += idx => MonitorSwitchRequested?.Invoke(idx);
            _ = _tcpControl.AcceptLoopAsync(ct);
            _ = _videoStreamer.AcceptLoopAsync(ct);

            StatusChanged?.Invoke("Esperando conexión...");
            await CaptureLoopAsync(ct);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            StatusChanged?.Invoke($"Error: {ex.Message}");
        }
        finally
        {
            _encoder?.Dispose();  _encoder = null;
            _capture?.Dispose();  _capture = null;
            _videoStreamer?.Dispose(); _videoStreamer = null;
            _tcpControl?.Dispose(); _tcpControl = null;
            _beacon?.Dispose(); _beacon = null;
            StatusChanged?.Invoke("Detenido");
        }
    }

    private async Task CaptureLoopAsync(CancellationToken ct)
    {
        var frameInterval = TimeSpan.FromSeconds(1.0 / _config.TargetFps);
        var statsInterval = TimeSpan.FromSeconds(2);
        var sw = Stopwatch.StartNew();
        var statsSw = Stopwatch.StartNew();
        int frameCount = 0, dropped = 0;
        long totalEncMs = 0, totalSendMs = 0;
        uint frameId = 0;
        byte[]? lastRaw = null;
        bool wasStreaming = false;

        while (!ct.IsCancellationRequested)
        {
            var frameStart = sw.Elapsed;
            try
            {
                byte[]? raw = _capture!.CaptureFrame(_config.StreamResolution.Width, _config.StreamResolution.Height);
                if (raw != null) lastRaw = raw;
                else if (lastRaw == null) { await Task.Delay(1, ct); continue; }
                else raw = lastRaw;

                bool hasClient = _videoStreamer!.HasClient;

                if (!hasClient)
                {
                    if (wasStreaming) { StatusChanged?.Invoke("Esperando conexión..."); wasStreaming = false; }
                    var s = frameInterval - (sw.Elapsed - frameStart);
                    if (s > TimeSpan.Zero) await Task.Delay(s, ct);
                    continue;
                }

                if (!wasStreaming) { StatusChanged?.Invoke("Transmitiendo"); wasStreaming = true; }

                bool keyframe = frameId % 60 == 0;
                var t0 = sw.Elapsed;
                byte[]? encoded = _encoder!.EncodeFrame(raw, _config.StreamResolution.Width, _config.StreamResolution.Height, keyframe);
                totalEncMs += (long)(sw.Elapsed - t0).TotalMilliseconds;

                if (encoded == null) { dropped++; continue; }

                var t1 = sw.Elapsed;
                await _videoStreamer.SendFrameAsync(encoded, ct);
                totalSendMs += (long)(sw.Elapsed - t1).TotalMilliseconds;

                frameCount++;
                frameId++;

                if (statsSw.Elapsed >= statsInterval)
                {
                    double fps = frameCount / statsSw.Elapsed.TotalSeconds;
                    StatsUpdated?.Invoke(new ServerStats(
                        fps,
                        frameCount > 0 ? totalEncMs / frameCount : 0,
                        frameCount > 0 ? totalSendMs / frameCount : 0,
                        dropped, true));
                    frameCount = 0; dropped = 0; totalEncMs = 0; totalSendMs = 0;
                    statsSw.Restart();
                }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { Console.WriteLine($"[Server] Loop error: {ex.Message}"); await Task.Delay(100, ct); }

            var sleep = frameInterval - (sw.Elapsed - frameStart);
            if (sleep > TimeSpan.Zero) await Task.Delay(sleep, ct);
        }
    }

    private IEncoder SelectEncoder()
    {
        var pref = _config.EncoderPreference.ToLowerInvariant();
        IEncoder[] candidates = pref switch
        {
            "nvenc"     => [new NvencEncoder()],
            "quicksync" => [new QuickSyncEncoder()],
            "software"  => [new SoftwareEncoder()],
            _           => [new NvencEncoder(), new QuickSyncEncoder(), new SoftwareEncoder()]
        };

        foreach (var enc in candidates)
        {
            if (enc.TryInitialize(_config.StreamResolution.Width, _config.StreamResolution.Height,
                    _config.TargetFps, _config.TargetBitrateKbps))
            {
                foreach (var other in candidates.Where(e => e != enc)) other.Dispose();
                return enc;
            }
            enc.Dispose();
        }
        throw new InvalidOperationException("No se encontró ningún encoder disponible.");
    }

    public void Dispose() => StopAsync().GetAwaiter().GetResult();
}
