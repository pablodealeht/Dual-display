using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Extensions.Configuration;
using TabletDisplayServer.Config;

namespace TabletDisplayServer;

public partial class MainWindow : Window
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    [DllImport("user32.dll")]
    private static extern int ChangeDisplaySettingsEx(string lpszDeviceName, ref DEVMODE lpDevMode, IntPtr hwnd, uint dwflags, IntPtr lParam);
    private const uint CDS_UPDATEREGISTRY = 0x01;
    private const int DISP_CHANGE_SUCCESSFUL = 0;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public uint dmFields;
        public int dmPositionX, dmPositionY;
        public uint dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public uint dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public uint dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2;
        public uint dmPanningWidth, dmPanningHeight;
    }

    private static readonly int[] FpsOptions = [30, 45, 60, 90, 120];

    private static readonly (string Label, int BitrateKbps)[] QualityOptions =
    [
        ("Fluido  —  8 Mbps",   8_000),
        ("Balanceado  —  15 Mbps", 15_000),
        ("Nítido  —  25 Mbps",  25_000),
        ("Ultra  —  40 Mbps",   40_000),
    ];

    private static readonly (string Label, int W, int H)[] Resolutions =
    [
        ("1280 × 720  (HD)",       1280, 720),
        ("1920 × 1080  (FHD)",     1920, 1080),
        ("2560 × 1440  (QHD)",     2560, 1440),
        ("720 × 1280  (portrait)", 720,  1280),
        ("1080 × 1920  (portrait)", 1080, 1920),
    ];

    private ServerService? _server;
    private ServerConfig _config = new();
    private bool _forceClose;
    private bool _changingCombo;
    private (int W, int H) _detectedDevice;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        PositionBottomRight();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        int val = 1;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref val, sizeof(int));

        _config = LoadConfig();
        PopulateMonitorList();
        PopulateResolutionList();
        PopulateFpsList();
        PopulateQualityList();

        if (System.Windows.Application.Current is App app && app.AdbWatcher != null)
            app.AdbWatcher.UsbStateChanged += online => Dispatcher.InvokeAsync(() => UpdateUsbStatus(online));

        await StartServerAsync();
    }

    private void UpdateUsbStatus(bool online)
    {
        if (online)
        {
            UsbBadge.Background     = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x1a, 0x3a, 0x1a));
            UsbBadgeText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x3F, 0xB9, 0x50));
            UsbStatusText.Text      = "127.0.0.1";
            UsbStatusText.Foreground= new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xE6, 0xED, 0xF3));
            AdbHintText.Text        = "Listo — adb reverse configurado automáticamente";
        }
        else
        {
            UsbBadge.Background     = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x1a, 0x2a, 0x1a));
            UsbBadgeText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x6E, 0x76, 0x81));
            UsbStatusText.Text      = "Sin dispositivo";
            UsbStatusText.Foreground= new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x6E, 0x76, 0x81));
            AdbHintText.Text        = "Conectá el cable USB — se configura solo";
        }
    }

    private async Task StartServerAsync()
    {
        if (_server != null) await _server.StopAsync();

        _server = new ServerService(_config);
        _server.StatusChanged += status => Dispatcher.InvokeAsync(() =>
        {
            StatusText.Text = status;
            bool streaming = status == "Transmitiendo";
            StatusDot.Fill = new SolidColorBrush(streaming
                ? System.Windows.Media.Color.FromRgb(0x3F, 0xB9, 0x50)
                : System.Windows.Media.Color.FromRgb(0x6E, 0x76, 0x81));
        });

        _server.StatsUpdated += stats => Dispatcher.InvokeAsync(() =>
        {
            FpsText.Text     = $"{stats.Fps:F1}";
            EncodeText.Text  = $"{stats.EncodeMs}";
            SendText.Text    = $"{stats.SendMs}";
            DroppedText.Text = $"{stats.Dropped}";
        });

        _server.DeviceConnected += (w, h) => Dispatcher.InvokeAsync(() =>
        {
            _detectedDevice = (w, h);
            DeviceResText.Text = $"{w} × {h} px";
            DevicePanel.Visibility = Visibility.Visible;
        });

        _server.MonitorSwitchRequested += idx => Dispatcher.InvokeAsync(async () =>
        {
            _config.TargetMonitorIndex = idx;
            SaveConfig();
            _changingCombo = true;
            MonitorCombo.SelectedIndex = MonitorCombo.Items.Cast<MonitorItem>()
                .ToList().FindIndex(m => m.Index == idx);
            _changingCombo = false;
            await StartServerAsync();
            UpdateMonitorInfo();
        });

        _server.Start();
        WifiIpText.Text = ServerService.GetLocalIp();
        UpdateMonitorInfo();
    }

    private void PopulateMonitorList()
    {
        _changingCombo = true;
        MonitorCombo.Items.Clear();
        var monitors = ServerService.ListMonitors();
        foreach (var (idx, name, w, h) in monitors)
        {
            var customName = _config.GetMonitorName(idx, "");
            MonitorCombo.Items.Add(new MonitorItem(idx, name, w, h, customName));
        }
        MonitorCombo.SelectedIndex = monitors.FindIndex(m => m.Index == _config.TargetMonitorIndex);
        if (MonitorCombo.SelectedIndex < 0) MonitorCombo.SelectedIndex = 0;
        _changingCombo = false;
    }

    private void PopulateResolutionList()
    {
        _changingCombo = true;
        ResolutionCombo.Items.Clear();
        int matchIdx = 0;
        for (int i = 0; i < Resolutions.Length; i++)
        {
            var (label, w, h) = Resolutions[i];
            ResolutionCombo.Items.Add(label);
            if (w == _config.StreamResolution.Width && h == _config.StreamResolution.Height)
                matchIdx = i;
        }
        ResolutionCombo.SelectedIndex = matchIdx;
        _changingCombo = false;
    }

    private void PopulateFpsList()
    {
        _changingCombo = true;
        FpsCombo.Items.Clear();
        int matchIdx = 0;
        for (int i = 0; i < FpsOptions.Length; i++)
        {
            FpsCombo.Items.Add($"{FpsOptions[i]} fps");
            if (FpsOptions[i] == _config.TargetFps) matchIdx = i;
        }
        FpsCombo.SelectedIndex = matchIdx;
        _changingCombo = false;
    }

    private void PopulateQualityList()
    {
        _changingCombo = true;
        QualityCombo.Items.Clear();
        int matchIdx = 1; // default Balanceado
        for (int i = 0; i < QualityOptions.Length; i++)
        {
            QualityCombo.Items.Add(QualityOptions[i].Label);
            if (QualityOptions[i].BitrateKbps == _config.TargetBitrateKbps) matchIdx = i;
        }
        QualityCombo.SelectedIndex = matchIdx;
        _changingCombo = false;
    }

    private void UpdateMonitorInfo()
    {
        if (MonitorCombo.SelectedItem is MonitorItem m)
            MonitorInfoText.Text = $"Monitor {m.Index} · Stream {_config.StreamResolution.Width}×{_config.StreamResolution.Height} · Puerto {_config.ListenPort}";
    }

    private async void FpsCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_changingCombo || FpsCombo.SelectedIndex < 0) return;
        _config.TargetFps = FpsOptions[FpsCombo.SelectedIndex];
        SaveConfig();
        await StartServerAsync();
        UpdateMonitorInfo();
    }

    private async void QualityCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_changingCombo || QualityCombo.SelectedIndex < 0) return;
        _config.TargetBitrateKbps = QualityOptions[QualityCombo.SelectedIndex].BitrateKbps;
        SaveConfig();
        await StartServerAsync();
        UpdateMonitorInfo();
    }

    private async void MonitorCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_changingCombo || MonitorCombo.SelectedItem is not MonitorItem item) return;
        _config.TargetMonitorIndex = item.Index;
        SaveConfig();
        await StartServerAsync();
        UpdateMonitorInfo();
    }

    private async void ResolutionCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_changingCombo || ResolutionCombo.SelectedIndex < 0) return;
        var (_, w, h) = Resolutions[ResolutionCombo.SelectedIndex];
        _config.StreamResolution.Width  = w;
        _config.StreamResolution.Height = h;
        SaveConfig();

        // Try to change the virtual monitor resolution to match
        if (MonitorCombo.SelectedItem is MonitorItem mon)
            ApplyMonitorResolution(mon.DeviceName, w, h);

        await StartServerAsync();
        UpdateMonitorInfo();
    }

    private static void ApplyMonitorResolution(string deviceName, int width, int height)
    {
        var dm = new DEVMODE
        {
            dmDeviceName  = deviceName,
            dmSize        = (short)Marshal.SizeOf(typeof(DEVMODE)),
            dmPelsWidth   = (uint)width,
            dmPelsHeight  = (uint)height,
            dmFields      = 0x00080000 | 0x00100000  // DM_PELSWIDTH | DM_PELSHEIGHT
        };
        int result = ChangeDisplaySettingsEx(deviceName, ref dm, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero);
        if (result != DISP_CHANGE_SUCCESSFUL)
            Console.WriteLine($"[Display] ChangeDisplaySettingsEx result: {result}");
    }

    private async void AdaptResolution_Click(object sender, RoutedEventArgs e)
    {
        if (_detectedDevice == default) return;
        _config.StreamResolution.Width  = _detectedDevice.W;
        _config.StreamResolution.Height = _detectedDevice.H;
        SaveConfig();
        if (MonitorCombo.SelectedItem is MonitorItem mon)
            ApplyMonitorResolution(mon.DeviceName, _detectedDevice.W, _detectedDevice.H);
        PopulateResolutionList(); // actualiza el combo (puede no matchear un preset, queda en el más cercano)
        await StartServerAsync();
        UpdateMonitorInfo();
    }

    private void RenameMonitor_Click(object sender, RoutedEventArgs e)
    {
        if (MonitorCombo.SelectedItem is not MonitorItem mon) return;

        var current = _config.GetMonitorName(mon.Index, "");
        var dialog  = new RenameDialog(mon.DeviceName.Replace(@"\\.\", ""), current) { Owner = this };
        if (dialog.ShowDialog() != true) return;

        var name = dialog.ResultName.Trim();
        if (string.IsNullOrEmpty(name))
            _config.MonitorNames.Remove(mon.Index.ToString());
        else
            _config.MonitorNames[mon.Index.ToString()] = name;

        SaveConfig();
        _changingCombo = true;
        PopulateMonitorList();
        _changingCombo = false;
    }

    private void MinimizeToTray_Click(object sender, RoutedEventArgs e) =>
        Visibility = Visibility.Hidden;

    private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_forceClose)
        {
            e.Cancel = true;
            Visibility = Visibility.Hidden;
        }
    }

    public async void ForceClose()
    {
        _forceClose = true;
        if (_server != null) await _server.StopAsync();
        Close();
    }

    private void PositionBottomRight()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - Width - 16;
        Top  = area.Bottom - Height - 16;
    }

    private static ServerConfig LoadConfig()
    {
        var cfg = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false)
            .Build();

        var result = new ServerConfig();
        cfg.Bind(result);
        if (int.TryParse(cfg["target_monitor_index"], out int mi)) result.TargetMonitorIndex = mi;
        if (int.TryParse(cfg["target_fps"], out int fps)) result.TargetFps = fps;
        if (int.TryParse(cfg["target_bitrate_kbps"], out int br)) result.TargetBitrateKbps = br;
        if (int.TryParse(cfg["listen_port"], out int port)) result.ListenPort = port;
        if (!string.IsNullOrEmpty(cfg["encoder_preference"])) result.EncoderPreference = cfg["encoder_preference"]!;
        if (int.TryParse(cfg["stream_resolution:width"], out int w)) result.StreamResolution.Width = w;
        if (int.TryParse(cfg["stream_resolution:height"], out int h)) result.StreamResolution.Height = h;
        // load monitor_names section
        var namesSection = cfg.GetSection("monitor_names");
        foreach (var kv in namesSection.AsEnumerable(makePathsRelative: true))
            if (!string.IsNullOrEmpty(kv.Key) && kv.Value != null)
                result.MonitorNames[kv.Key] = kv.Value;
        return result;
    }

    private void SaveConfig()
    {
        var path = System.IO.Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        var json = System.Text.Json.JsonSerializer.Serialize(new
        {
            target_monitor_index = _config.TargetMonitorIndex,
            stream_resolution    = new { width = _config.StreamResolution.Width, height = _config.StreamResolution.Height },
            target_fps           = _config.TargetFps,
            target_bitrate_kbps  = _config.TargetBitrateKbps,
            listen_port          = _config.ListenPort,
            encoder_preference   = _config.EncoderPreference,
            monitor_names        = _config.MonitorNames
        }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        System.IO.File.WriteAllText(path, json);
    }
}

internal record MonitorItem(int Index, string DeviceName, int Width, int Height, string CustomName = "")
{
    public override string ToString()
    {
        string label = string.IsNullOrEmpty(CustomName)
            ? DeviceName.Replace(@"\\.\", "")
            : CustomName;
        return $"{label}  {Width}×{Height}";
    }
}
