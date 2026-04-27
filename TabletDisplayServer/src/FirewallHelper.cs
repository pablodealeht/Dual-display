using System.Diagnostics;

namespace TabletDisplayServer;

public static class FirewallHelper
{
    public static void EnsurePorts(int videoPort, int controlPort, int discoveryPort)
    {
        EnsureRule("TabletDisplay-Video",     videoPort);
        EnsureRule("TabletDisplay-Control",   controlPort);
        EnsureRule("TabletDisplay-Discovery", discoveryPort);
    }

    private static void EnsureRule(string name, int port)
    {
        string check = Netsh($"advfirewall firewall show rule name=\"{name}\"");
        if (check.Contains("No rules match") || check.Contains("No hay reglas"))
            Netsh($"advfirewall firewall add rule name=\"{name}\" dir=in action=allow protocol=TCP localport={port}");
    }

    private static string Netsh(string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("netsh", args)
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            })!;
            string output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);
            return output;
        }
        catch { return string.Empty; }
    }
}
