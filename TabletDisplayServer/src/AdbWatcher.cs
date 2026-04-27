using System.Diagnostics;

namespace TabletDisplayServer;

public sealed class AdbWatcher : IDisposable
{
    private readonly int _videoPort;
    private readonly int _controlPort;
    private CancellationTokenSource? _cts;
    private readonly HashSet<string> _configured = [];

    // Prefer bundled adb.exe next to the executable; fall back to PATH
    private static readonly string AdbExe =
        File.Exists(Path.Combine(AppContext.BaseDirectory, "tools", "adb.exe"))
            ? Path.Combine(AppContext.BaseDirectory, "tools", "adb.exe")
            : "adb";

    public event Action<bool>? UsbStateChanged; // true = device online

    public AdbWatcher(int videoPort, int controlPort)
    {
        _videoPort   = videoPort;
        _controlPort = controlPort;
    }

    public void Start()
    {
        _cts = new CancellationTokenSource();
        Task.Run(() => WatchAsync(_cts.Token));
    }

    private async Task WatchAsync(CancellationToken ct)
    {
        bool wasConnected = false;

        while (!ct.IsCancellationRequested)
        {
            var devices = GetOnlineDevices();
            bool connected = devices.Count > 0;

            foreach (var serial in devices)
            {
                if (_configured.Add(serial))
                    ApplyReverse(serial);
            }

            // remove serials no longer present so they re-apply if reconnected
            _configured.IntersectWith(devices);

            if (connected != wasConnected)
            {
                wasConnected = connected;
                UsbStateChanged?.Invoke(connected);
            }

            await Task.Delay(3000, ct).ConfigureAwait(false);
        }
    }

    private List<string> GetOnlineDevices()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(AdbExe, "devices")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            })!;
            string output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);

            return output.Split('\n')
                         .Skip(1)
                         .Where(l => l.Contains("\tdevice"))
                         .Select(l => l.Split('\t')[0].Trim())
                         .ToList();
        }
        catch { return []; }
    }

    private void ApplyReverse(string serial)
    {
        RunAdb($"-s {serial} reverse tcp:{_videoPort}   tcp:{_videoPort}");
        RunAdb($"-s {serial} reverse tcp:{_controlPort} tcp:{_controlPort}");
        Console.WriteLine($"[AdbWatcher] adb reverse applied for {serial}");
    }

    private static void RunAdb(string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(AdbExe, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true
            })!;
            p.WaitForExit(5000);
        }
        catch { }
    }

    public void Dispose() => _cts?.Cancel();
}
