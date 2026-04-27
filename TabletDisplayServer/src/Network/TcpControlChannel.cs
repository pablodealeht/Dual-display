using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using TabletDisplayServer.Config;
using TabletDisplayServer.Input;

namespace TabletDisplayServer.Network;

public sealed class TcpControlChannel : IDisposable
{
    private readonly ServerConfig _config;
    private readonly TouchInputSimulator _touchSimulator;
    private TcpListener? _listener;
    private TcpClient? _connectedClient;
    private CancellationTokenSource? _clientCts;
    private readonly object _lock = new();

    public bool IsClientConnected { get; private set; }
    public int ConnectedClientCount => IsClientConnected ? 1 : 0;
    public (int Width, int Height)? DeviceResolution { get; private set; }
    public event Action<int, int>? DeviceConnected;
    public event Action<int>? MonitorSwitchRequested;

    public TcpControlChannel(ServerConfig config, TouchInputSimulator touchSimulator)
    {
        _config = config;
        _touchSimulator = touchSimulator;
    }

    public void Start()
    {
        _listener = new TcpListener(IPAddress.Any, _config.TcpControlPort);
        _listener.Start();
        Console.WriteLine($"[TcpControl] Listening on 0.0.0.0:{_config.TcpControlPort}");
    }

    public async Task AcceptLoopAsync(CancellationToken ct)
    {
        if (_listener == null) throw new InvalidOperationException("TcpControlChannel not started");

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync(ct);
                Console.WriteLine($"[TcpControl] Client connected: {client.Client.RemoteEndPoint}");

                lock (_lock)
                {
                    _clientCts?.Cancel();
                    _clientCts?.Dispose();
                    _connectedClient?.Dispose();
                    _connectedClient = client;
                    _clientCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                }

                _ = HandleClientAsync(client, _clientCts!.Token);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                Console.WriteLine($"[TcpControl] Accept error: {ex.Message}");
                await Task.Delay(500, ct).ConfigureAwait(false);
            }
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        IsClientConnected = true;
        var stream = client.GetStream();

        try
        {
            await SendHandshakeAsync(stream, ct);
            await ReadDeviceInfoAsync(stream, ct);

            await ReadControlLoopAsync(stream, ct);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Console.WriteLine($"[TcpControl] Client error: {ex.Message}");
        }
        finally
        {
            IsClientConnected = false;
            client.Dispose();
            Console.WriteLine("[TcpControl] Client disconnected");
        }
    }

    private async Task SendHandshakeAsync(NetworkStream stream, CancellationToken ct)
    {
        var monitors = ServerService.ListMonitors()
            .Select(m => new {
                index  = m.Index,
                name   = _config.GetMonitorName(m.Index, m.Name.Replace(@"\\.\", "")),
                width  = m.Width,
                height = m.Height
            })
            .ToArray();

        var handshake = new
        {
            width           = _config.StreamResolution.Width,
            height          = _config.StreamResolution.Height,
            fps             = _config.TargetFps,
            codec           = "h264",
            monitors        = monitors,
            current_monitor = _config.TargetMonitorIndex
        };

        byte[] json = System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(handshake));
        byte[] lengthPrefix = BitConverter.GetBytes(json.Length);
        if (BitConverter.IsLittleEndian) Array.Reverse(lengthPrefix);

        await stream.WriteAsync(lengthPrefix, ct);
        await stream.WriteAsync(json, ct);
        Console.WriteLine($"[TcpControl] Handshake sent: {_config.StreamResolution.Width}x{_config.StreamResolution.Height} @ {_config.TargetFps}fps, {monitors.Length} monitors");
    }

    private async Task ReadDeviceInfoAsync(NetworkStream stream, CancellationToken ct)
    {
        try
        {
            byte[] lenBuf = new byte[4];
            await ReadExactAsync(stream, lenBuf, 0, 4, ct);
            int len = System.Net.IPAddress.NetworkToHostOrder(BitConverter.ToInt32(lenBuf, 0));
            if (len <= 0 || len > 4096) return;

            byte[] jsonBuf = new byte[len];
            await ReadExactAsync(stream, jsonBuf, 0, len, ct);
            var json = System.Text.Json.JsonDocument.Parse(jsonBuf);
            int w = json.RootElement.GetProperty("screen_width").GetInt32();
            int h = json.RootElement.GetProperty("screen_height").GetInt32();
            DeviceResolution = (w, h);
            Console.WriteLine($"[TcpControl] Device screen: {w}x{h}");
            DeviceConnected?.Invoke(w, h);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[TcpControl] Device info read error: {ex.Message}");
        }
    }

    private async Task ReadControlLoopAsync(NetworkStream stream, CancellationToken ct)
    {
        byte[] typeBuf  = new byte[1];
        byte[] touchBuf = new byte[12]; // 4 + 4 + 4 (after type byte)
        byte[] lenBuf   = new byte[4];

        while (!ct.IsCancellationRequested)
        {
            int read = await ReadExactAsync(stream, typeBuf, 0, 1, ct);
            if (read < 1) break;

            byte eventType = typeBuf[0];

            if (eventType == 0x10) // JSON command
            {
                if (await ReadExactAsync(stream, lenBuf, 0, 4, ct) < 4) break;
                int len = System.Net.IPAddress.NetworkToHostOrder(BitConverter.ToInt32(lenBuf, 0));
                if (len <= 0 || len > 4096) break;

                byte[] jsonBuf = new byte[len];
                if (await ReadExactAsync(stream, jsonBuf, 0, len, ct) < len) break;

                HandleCommand(jsonBuf);
                continue;
            }

            // touch event: read remaining 12 bytes
            if (await ReadExactAsync(stream, touchBuf, 0, 12, ct) < 12) break;

            float x        = BinaryPrimitives.ReadSingleBigEndian(touchBuf.AsSpan(0));
            float y        = BinaryPrimitives.ReadSingleBigEndian(touchBuf.AsSpan(4));
            float pressure = BinaryPrimitives.ReadSingleBigEndian(touchBuf.AsSpan(8));

            _touchSimulator.HandleTouchEvent(eventType, x, y, pressure,
                _config.StreamResolution.Width, _config.StreamResolution.Height);
        }
    }

    private void HandleCommand(byte[] jsonBytes)
    {
        try
        {
            var doc = System.Text.Json.JsonDocument.Parse(jsonBytes);
            var cmd = doc.RootElement.GetProperty("cmd").GetString();
            if (cmd == "switch_monitor")
            {
                int index = doc.RootElement.GetProperty("index").GetInt32();
                Console.WriteLine($"[TcpControl] Monitor switch requested: {index}");
                MonitorSwitchRequested?.Invoke(index);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[TcpControl] Command error: {ex.Message}");
        }
    }

    private static async Task<int> ReadExactAsync(NetworkStream stream, byte[] buf, int offset, int count, CancellationToken ct)
    {
        int totalRead = 0;
        while (totalRead < count)
        {
            int read = await stream.ReadAsync(buf.AsMemory(offset + totalRead, count - totalRead), ct);
            if (read == 0) return totalRead;
            totalRead += read;
        }
        return totalRead;
    }

    public void Dispose()
    {
        _clientCts?.Cancel();
        _clientCts?.Dispose();
        _connectedClient?.Dispose();
        _listener?.Stop();
    }
}
