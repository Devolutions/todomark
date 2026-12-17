namespace Devolutions.Todomark.Desktop;

using System;
using System.Runtime.InteropServices;

// Windows only lets the program the user is working in put a window in front; any other one gets a flashing taskbar
// button instead. Coming back from the tray or from a second start is the user asking for the window, so when the plain
// request is refused this joins the input queue of the window in front for the time of the call, which Windows accepts.
internal static class ForegroundWindow
{
    public static bool IsInFront(IntPtr window) => OperatingSystem.IsWindows() && GetForegroundWindow() == window;

    // The taskbar (or the tray's overflow) is the window in front: what a click on a tray icon makes it.
    public static bool IsTaskbarInFront()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        char[] name = new char[64];
        int length = GetClassName(GetForegroundWindow(), name, name.Length);
        string cls = new(name, 0, Math.Max(0, length));
        return cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland";
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, char[] name, int max);

    public static void BringToFront(IntPtr window)
    {
        if (!OperatingSystem.IsWindows() || window == IntPtr.Zero)
        {
            return;
        }

        if (IsIconic(window))
        {
            ShowWindow(window, Restore);
        }

        if (SetForegroundWindow(window) && GetForegroundWindow() == window)
        {
            return;
        }

        IntPtr front = GetForegroundWindow();
        uint mine = GetCurrentThreadId();
        uint theirs = front == IntPtr.Zero ? 0 : GetWindowThreadProcessId(front, IntPtr.Zero);
        bool attached = theirs != 0 && theirs != mine && AttachThreadInput(mine, theirs, true);
        try
        {
            BringWindowToTop(window);
            SetForegroundWindow(window);
        }
        finally
        {
            if (attached)
            {
                AttachThreadInput(mine, theirs, false);
            }
        }
    }

    private const int Restore = 9;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr processId);

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint from, uint to, bool attach);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
