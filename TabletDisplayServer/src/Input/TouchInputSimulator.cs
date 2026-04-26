using System.Runtime.InteropServices;

namespace TabletDisplayServer.Input;

public sealed class TouchInputSimulator
{
    private const int INPUT_MOUSE = 0;
    private const uint MOUSEEVENTF_MOVE = 0x0001;
    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;
    private const uint MOUSEEVENTF_ABSOLUTE = 0x8000;
    private const uint MOUSEEVENTF_VIRTUALDESK = 0x4000;

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public nint dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public int type;
        public MOUSEINPUT mi;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    private const int SM_CXVIRTUALSCREEN = 78;
    private const int SM_CYVIRTUALSCREEN = 79;

    public void HandleTouchEvent(byte eventType, float normX, float normY, float pressure,
        int streamWidth, int streamHeight)
    {
        int screenWidth = GetSystemMetrics(SM_CXVIRTUALSCREEN);
        int screenHeight = GetSystemMetrics(SM_CYVIRTUALSCREEN);

        // Normalize to 0-65535 range for absolute positioning
        int absX = (int)(normX * 65535);
        int absY = (int)(normY * 65535);

        var mouseInput = new MOUSEINPUT
        {
            dx = absX,
            dy = absY,
            mouseData = 0,
            dwFlags = MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK,
            time = 0,
            dwExtraInfo = nint.Zero
        };

        uint clickFlag = 0;
        switch (eventType)
        {
            case 0: // down
                clickFlag = MOUSEEVENTF_LEFTDOWN;
                break;
            case 2: // up
                clickFlag = MOUSEEVENTF_LEFTUP;
                break;
            case 1: // move
                break;
            default:
                Console.WriteLine($"[TouchInput] Unknown event type: {eventType}");
                return;
        }

        if (clickFlag != 0)
        {
            var inputs = new INPUT[]
            {
                new() { type = INPUT_MOUSE, mi = mouseInput },
                new() { type = INPUT_MOUSE, mi = mouseInput with { dwFlags = clickFlag } }
            };
            uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
            if (sent != inputs.Length)
                Console.WriteLine($"[TouchInput] SendInput failed for event {eventType}");
        }
        else
        {
            var inputs = new INPUT[] { new() { type = INPUT_MOUSE, mi = mouseInput } };
            uint sent = SendInput(1, inputs, Marshal.SizeOf<INPUT>());
            if (sent != 1)
                Console.WriteLine($"[TouchInput] SendInput move failed");
        }
    }
}
