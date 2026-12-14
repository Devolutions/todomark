namespace Devolutions.Todomark.Desktop;

using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;

// Win+Alt+N from anywhere, N as in the in-app Ctrl+N. Windows only: Avalonia has no global hotkey API.
public sealed class GlobalHotKey : IDisposable
{
    private const int Id = 0x7D01;

    private const uint ModAlt = 0x1;

    private const uint ModWin = 0x8;

    private const uint ModNoRepeat = 0x4000;

    private const uint VkN = 0x4E;

    private const uint WmHotKey = 0x0312;

    private readonly IntPtr handle;

    private GlobalHotKey(IntPtr handle) => this.handle = handle;

    public event EventHandler? Pressed;

    // Null when another app already owns the combination or the platform is not Windows.
    public static GlobalHotKey? Register(Window window)
    {
        if (!OperatingSystem.IsWindows() || window.TryGetPlatformHandle()?.Handle is not { } handle || handle == IntPtr.Zero)
        {
            return null;
        }

        if (!RegisterHotKey(handle, Id, ModWin | ModAlt | ModNoRepeat, VkN))
        {
            return null;
        }

        GlobalHotKey hotKey = new(handle);
        Win32Properties.AddWndProcHookCallback(window, hotKey.OnMessage);
        return hotKey;
    }

    public void Dispose() => UnregisterHotKey(this.handle, Id);

    private IntPtr OnMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotKey && wParam == Id)
        {
            handled = true;
            this.Pressed?.Invoke(this, EventArgs.Empty);
        }

        return IntPtr.Zero;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint key);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
