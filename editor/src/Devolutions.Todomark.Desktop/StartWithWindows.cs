namespace Devolutions.Todomark.Desktop;

using System;
using Microsoft.Win32;

// "Start with Windows" for the MSI and the portable copy: the user's Run key starts Todomark in the tray at sign-in.
// The MSIX cannot write there; it declares a startup task that Windows lists under Settings > Apps > Startup.
internal static class StartWithWindows
{
    public const string TrayArgument = "--tray";

    // What the MSI runs before it removes the files, so no entry is left pointing at them.
    public const string RemoveArgument = "--remove-startup";

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private const string ValueName = "Todomark";

    // "app": the setting below; "windows": the MSIX, switched in Windows' own settings; "none": other platforms.
    public static string Mode => !OperatingSystem.IsWindows() ? "none" : UpdateChecker.InstallKind == "msix" ? "windows" : "app";

    // Only this copy's entry: one that starts another Todomark (installed beside a portable one) is not this switch's.
    public static bool IsOn => Mode == "app" && Read() is { } current && Command is { } command && string.Equals(current, command, StringComparison.OrdinalIgnoreCase);

    public static void Set(bool on)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (on && Command is { } command)
            {
                key.SetValue(ValueName, command);
            }
            else
            {
                key.DeleteValue(ValueName, false);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            Program.Log(ex);
        }
    }

    // Only the entry that starts this copy: a portable Todomark kept beside the installed one keeps its own.
    public static void RemoveOwn()
    {
        if (Read() is { } current && Command is { } command && string.Equals(current, command, StringComparison.OrdinalIgnoreCase))
        {
            Set(false);
        }
    }

    // A portable folder that was moved: the entry follows the copy that is running.
    public static void Refresh()
    {
        if (Mode != "app" || Program.MultiInstance || Read() is not { } current || Command is not { } command || string.Equals(current, command, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        // Only an entry whose program is gone: one that still starts another copy is that copy's.
        string exe = current.StartsWith('"') && current.IndexOf('"', 1) is > 1 and int end ? current[1..end] : current;
        if (!System.IO.File.Exists(exe))
        {
            Set(true);
        }
    }

    private static string? Command => Environment.ProcessPath is { } exe ? "\"" + exe + "\" " + TrayArgument : null;

    private static string? Read()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) as string;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            return null;
        }
    }
}
