using System.Net;
using System.Net.Sockets;

namespace TabletDisplayServer.Network;

public sealed class TcpVideoStreamer : IDisposable
{
    private readonly TcpListener _listener;
    private TcpClient? _client;
    private NetworkStream? _stream;
    private readonly object _lock = new();

    public bool HasClient
    {
        get { lock (_lock) { return _client is { Connected: true }; } }
    }

    public TcpVideoStreamer(int port)
    {
        _listener = new TcpListener(IPAddress.Any, port);
        _listener.Start();
        Console.WriteLine($"[TcpVideoStreamer] Listening on 0.0.0.0:{port}");
    }

    public async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync(ct);
                client.NoDelay = true;
                client.SendBufferSize = 1024 * 1024;
                Console.WriteLine($"[TcpVideoStreamer] Client connected: {client.Client.RemoteEndPoint}");

                lock (_lock)
                {
                    _client?.Dispose();
                    _client = client;
                    _stream = client.GetStream();
                }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                Console.WriteLine($"[TcpVideoStreamer] Accept error: {ex.Message}");
                await Task.Delay(500, ct).ConfigureAwait(false);
            }
        }
    }

    public async Task SendFrameAsync(byte[] frameData, CancellationToken ct)
    {
        NetworkStream? stream;
        lock (_lock) { stream = _stream; }
        if (stream == null) return;

        try
        {
            // 4-byte big-endian length prefix followed by frame data
            byte[] header =
            [
                (byte)(frameData.Length >> 24),
                (byte)(frameData.Length >> 16),
                (byte)(frameData.Length >> 8),
                (byte)frameData.Length
            ];

            await stream.WriteAsync(header, ct);
            await stream.WriteAsync(frameData, ct);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Console.WriteLine($"[TcpVideoStreamer] Send error: {ex.Message}");
            lock (_lock)
            {
                _client?.Dispose();
                _client = null;
                _stream = null;
            }
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _client?.Dispose();
            _client = null;
            _stream = null;
        }
        _listener.Stop();
    }
}
