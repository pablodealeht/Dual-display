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
    private readonly UdpStreamer _udpStreamer;
    private readonly TouchInputSimulator _touchSimulator;
    private TcpListener? _listener;
    private TcpClient? _connectedClient;
    private CancellationTokenSource? _clientCts;
    private readonly object _lock = new();

    public bool IsClientConnected { get; private set; }
    public int ConnectedClientCount => IsClientConnected ? 1 : 0;

    public TcpControlChannel(ServerConfig config, UdpStreamer udpStreamer, TouchInputSimulator touchSimulator)
    {
        _config = config;
        _udpStreamer = udpStreamer;
        _touchSimulator = touchSimulator;
    }

    public void Start()
    {
        _listener = new TcpListener(IPAddress.Loopback, _config.TcpControlPort);
        _listener.Start();
        Console.WriteLine($"[TcpControl] Listening on 127.0.0.1:{_config.TcpControlPort}");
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

            var udpEndPoint = new IPEndPoint(((IPEndPoint)client.Client.RemoteEndPoint!).Address, _config.ListenPort);
            _udpStreamer.SetClient(udpEndPoint);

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
            _udpStreamer.ClearClient();
            client.Dispose();
            Console.WriteLine("[TcpControl] Client disconnected");
        }
    }

    private async Task SendHandshakeAsync(NetworkStream stream, CancellationToken ct)
    {
        var handshake = new
        {
            width = _config.StreamResolution.Width,
            height = _config.StreamResolution.Height,
            fps = _config.TargetFps,
            codec = "h264"
        };

        byte[] json = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(handshake));
        byte[] lengthPrefix = BitConverter.GetBytes(json.Length);
        if (BitConverter.IsLittleEndian) Array.Reverse(lengthPrefix);

        await stream.WriteAsync(lengthPrefix, ct);
        await stream.WriteAsync(json, ct);
        Console.WriteLine($"[TcpControl] Handshake sent: {_config.StreamResolution.Width}x{_config.StreamResolution.Height} @ {_config.TargetFps}fps");
    }

    private async Task ReadControlLoopAsync(NetworkStream stream, CancellationToken ct)
    {
        byte[] touchBuf = new byte[13]; // 1 + 4 + 4 + 4

        while (!ct.IsCancellationRequested)
        {
            int read = await ReadExactAsync(stream, touchBuf, 0, touchBuf.Length, ct);
            if (read < touchBuf.Length) break;

            byte eventType = touchBuf[0];
            float x = BitConverter.ToSingle(touchBuf, 1);
            float y = BitConverter.ToSingle(touchBuf, 5);
            float pressure = BitConverter.ToSingle(touchBuf, 9);

            _touchSimulator.HandleTouchEvent(eventType, x, y, pressure,
                _config.StreamResolution.Width, _config.StreamResolution.Height);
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
