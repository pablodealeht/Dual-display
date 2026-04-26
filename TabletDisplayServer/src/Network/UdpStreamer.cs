using System.Net;
using System.Net.Sockets;

namespace TabletDisplayServer.Network;

public sealed class UdpStreamer : IDisposable
{
    private const int MaxPayloadSize = 1400;
    private const int HeaderSize = 10; // frame_id(4) + packet_index(2) + total_packets(2) + data_length(2)

    private readonly UdpClient _udpClient;
    private IPEndPoint? _clientEndPoint;
    private uint _frameId;
    private readonly object _lock = new();

    public bool HasClient => _clientEndPoint != null;

    public UdpStreamer(int port)
    {
        _udpClient = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
        Console.WriteLine($"[UdpStreamer] Listening on 127.0.0.1:{port}");
    }

    public void SetClient(IPEndPoint endPoint)
    {
        lock (_lock)
        {
            _clientEndPoint = endPoint;
            Console.WriteLine($"[UdpStreamer] Client set: {endPoint}");
        }
    }

    public void ClearClient()
    {
        lock (_lock)
        {
            _clientEndPoint = null;
        }
    }

    public async Task SendFrameAsync(byte[] frameData, CancellationToken ct)
    {
        IPEndPoint? ep;
        lock (_lock) { ep = _clientEndPoint; }
        if (ep == null) return;

        uint frameId = _frameId++;
        int maxPayload = MaxPayloadSize - HeaderSize;
        int totalPackets = (frameData.Length + maxPayload - 1) / maxPayload;

        if (totalPackets > 65535)
        {
            Console.WriteLine($"[UdpStreamer] Frame too large to fragment: {frameData.Length} bytes");
            return;
        }

        for (int i = 0; i < totalPackets; i++)
        {
            if (ct.IsCancellationRequested) return;

            int offset = i * maxPayload;
            int payloadLen = Math.Min(maxPayload, frameData.Length - offset);

            byte[] packet = new byte[HeaderSize + payloadLen];
            WriteUint32(packet, 0, frameId);
            WriteUint16(packet, 4, (ushort)i);
            WriteUint16(packet, 6, (ushort)totalPackets);
            WriteUint16(packet, 8, (ushort)payloadLen);
            Array.Copy(frameData, offset, packet, HeaderSize, payloadLen);

            try
            {
                await _udpClient.SendAsync(packet, packet.Length, ep).WaitAsync(ct);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex)
            {
                Console.WriteLine($"[UdpStreamer] Send error: {ex.Message}");
                return;
            }
        }
    }

    private static void WriteUint32(byte[] buf, int offset, uint value)
    {
        buf[offset] = (byte)(value >> 24);
        buf[offset + 1] = (byte)(value >> 16);
        buf[offset + 2] = (byte)(value >> 8);
        buf[offset + 3] = (byte)value;
    }

    private static void WriteUint16(byte[] buf, int offset, ushort value)
    {
        buf[offset] = (byte)(value >> 8);
        buf[offset + 1] = (byte)value;
    }

    public void Dispose()
    {
        _udpClient.Dispose();
    }
}
