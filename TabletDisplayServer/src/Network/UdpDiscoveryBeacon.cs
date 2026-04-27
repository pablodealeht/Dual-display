using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace TabletDisplayServer.Network;

/// <summary>
/// Two-pronged discovery:
///  1. Sends UDP broadcast every 2 s so clients on fully-bridged LANs receive it passively.
///  2. Listens for probe packets sent by clients; replies with a unicast response so clients
///     on asymmetric networks (PC on Ethernet, phone on WiFi) still find the server.
/// </summary>
public sealed class UdpDiscoveryBeacon : IDisposable
{
    private readonly int _beaconPort;
    private readonly int _videoPort;
    private readonly int _controlPort;
    private CancellationTokenSource? _cts;

    public UdpDiscoveryBeacon(int beaconPort, int videoPort, int controlPort)
    {
        _beaconPort  = beaconPort;
        _videoPort   = videoPort;
        _controlPort = controlPort;
    }

    public void Start()
    {
        _cts = new CancellationTokenSource();
        Task.Run(() => BroadcastLoopAsync(_cts.Token));
        Task.Run(() => ProbeListenerAsync(_cts.Token));
    }

    // ── 1. Broadcast beacon ──────────────────────────────────────────────────
    private async Task BroadcastLoopAsync(CancellationToken ct)
    {
        using var udp = new UdpClient { EnableBroadcast = true };
        byte[] payload = BuildPayload();
        var endpoint = new IPEndPoint(IPAddress.Broadcast, _beaconPort);

        while (!ct.IsCancellationRequested)
        {
            try { await udp.SendAsync(payload, payload.Length, endpoint); }
            catch { }
            await Task.Delay(2000, ct).ConfigureAwait(false);
        }
    }

    // ── 2. Respond to probe packets from clients ─────────────────────────────
    private async Task ProbeListenerAsync(CancellationToken ct)
    {
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Any, _beaconPort));
        byte[] response = BuildPayload();

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var result = await udp.ReceiveAsync(ct);
                // reply directly to whoever asked
                await udp.SendAsync(response, response.Length, result.RemoteEndPoint);
                Console.WriteLine($"[Discovery] Probe from {result.RemoteEndPoint} → replied");
            }
            catch (OperationCanceledException) { break; }
            catch { }
        }
    }

    private byte[] BuildPayload() =>
        System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            service      = "TabletDisplay",
            video_port   = _videoPort,
            control_port = _controlPort
        }));

    public void Dispose() => _cts?.Cancel();
}
