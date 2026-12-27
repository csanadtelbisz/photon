using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Platform;

namespace Photon.App.Services;

/// <summary>
/// Remembers which monitor Photon was launched from: the one holding the foreground window at
/// startup (normally Explorer), or the cursor's monitor when the shell desktop or taskbar was in front.
/// </summary>
internal static class LaunchScreen
{
    private const uint NearestMonitor = 2;
    private static IntPtr _monitor;
    private static bool _useCursor = true;

    public static void Capture()
    {
        var foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero) return;
        var name = new StringBuilder(64);
        GetClassName(foreground, name, name.Capacity);
        if (name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return;
        _monitor = MonitorFromWindow(foreground, NearestMonitor);
        _useCursor = false;
    }

    public static Screen? Find(IReadOnlyList<Screen> screens)
    {
        var monitor = _monitor;
        if (_useCursor && GetCursorPos(out var point)) monitor = MonitorFromPoint(point, NearestMonitor);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return null;
        var center = new PixelPoint((info.Monitor.Left + info.Monitor.Right) / 2, (info.Monitor.Top + info.Monitor.Bottom) / 2);
        return screens.FirstOrDefault(s => s.Bounds.Contains(center));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point(int x, int y)
    {
        public int X = x, Y = y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor, Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder text, int max);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(Point point, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
}
