using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Forms;
using Application = System.Windows.Application;

namespace TabletDisplayServer;

public partial class App : Application
{
    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint uPeriod);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint uPeriod);

    private NotifyIcon? _trayIcon;
    private MainWindow? _mainWindow;
    internal AdbWatcher? AdbWatcher { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        timeBeginPeriod(1); // elevate Windows timer resolution to 1ms

        Task.Run(() => FirewallHelper.EnsurePorts(5000, 5001, 5002));

        AdbWatcher = new AdbWatcher(5000, 5001);
        AdbWatcher.Start();

        _trayIcon = BuildTrayIcon();
        ShowMainWindow();
    }

    private NotifyIcon BuildTrayIcon()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Abrir TabletDisplay", null, (_, _) => ShowMainWindow());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Salir", null, (_, _) => ExitApp());

        var icon = new NotifyIcon
        {
            Text = "TabletDisplay",
            Icon = LoadAppIcon(),
            ContextMenuStrip = menu,
            Visible = true
        };
        icon.DoubleClick += (_, _) => ShowMainWindow();
        return icon;
    }

    private void ShowMainWindow()
    {
        if (_mainWindow == null || !_mainWindow.IsLoaded)
        {
            _mainWindow = new MainWindow();
            _mainWindow.Show();
        }
        else
        {
            _mainWindow.Visibility = Visibility.Visible;
            _mainWindow.WindowState = WindowState.Normal;
            _mainWindow.Activate();
        }
    }

    private void ExitApp()
    {
        AdbWatcher?.Dispose();
        _trayIcon?.Dispose();
        _mainWindow?.ForceClose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        timeEndPeriod(1);
        AdbWatcher?.Dispose();
        _trayIcon?.Dispose();
        base.OnExit(e);
    }

    private static Icon LoadAppIcon()
    {
        var icoPath = System.IO.Path.Combine(AppContext.BaseDirectory, "app.ico");
        if (System.IO.File.Exists(icoPath))
            return new Icon(icoPath, 32, 32);

        // fallback: draw a simple icon
        var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        using var br = new SolidBrush(Color.FromArgb(0, 210, 106));
        g.FillRoundedRectangle(br, new Rectangle(1, 1, 30, 22), 3);
        return Icon.FromHandle(bmp.GetHicon());
    }
}

internal static class GraphicsExtensions
{
    public static void FillRoundedRectangle(this Graphics g, Brush brush, Rectangle rect, int radius)
    {
        using var path = new System.Drawing.Drawing2D.GraphicsPath();
        path.AddArc(rect.X, rect.Y, radius * 2, radius * 2, 180, 90);
        path.AddArc(rect.Right - radius * 2, rect.Y, radius * 2, radius * 2, 270, 90);
        path.AddArc(rect.Right - radius * 2, rect.Bottom - radius * 2, radius * 2, radius * 2, 0, 90);
        path.AddArc(rect.X, rect.Bottom - radius * 2, radius * 2, radius * 2, 90, 90);
        path.CloseFigure();
        g.FillPath(brush, path);
    }
}
