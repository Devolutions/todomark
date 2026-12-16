namespace Devolutions.Todomark.Desktop;

using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;

// The quick-add shortcut from anywhere (Win+Alt+N unless changed in Settings, N as in the in-app Ctrl+N). Windows only:
// Avalonia has no global hotkey API.
public sealed class GlobalHotKey : IDisposable
{
    private const int Id = 0x7D01;

    private const uint ModAlt = 0x1;

    private const uint ModControl = 0x2;

    private const uint ModShift = 0x4;

    private const uint ModWin = 0x8;

    private const uint ModNoRepeat = 0x4000;

    private const uint WmHotKey = 0x0312;

    private readonly Window window;

    private readonly IntPtr handle;

    private GlobalHotKey(Window window, IntPtr handle)
    {
        this.window = window;
        this.handle = handle;
    }

    public event EventHandler? Pressed;

    // Null when another app already owns the combination or the platform is not Windows.
    public static GlobalHotKey? Register(Window window, TodoHotKey keys)
    {
        if (!OperatingSystem.IsWindows() || window.TryGetPlatformHandle()?.Handle is not { } handle || handle == IntPtr.Zero)
        {
            return null;
        }

        uint modifiers = ModNoRepeat | (keys.Ctrl ? ModControl : 0) | (keys.Alt ? ModAlt : 0) | (keys.Shift ? ModShift : 0) | (keys.Win ? ModWin : 0);
        if (!RegisterHotKey(handle, Id, modifiers, keys.VirtualKey))
        {
            return null;
        }

        GlobalHotKey hotKey = new(window, handle);
        Win32Properties.AddWndProcHookCallback(window, hotKey.OnMessage);
        return hotKey;
    }

    public void Dispose()
    {
        UnregisterHotKey(this.handle, Id);
        Win32Properties.RemoveWndProcHookCallback(this.window, this.OnMessage);
    }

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
