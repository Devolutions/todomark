namespace Devolutions.Todomark.Desktop;

using System;
using Microsoft.Win32;

// "Start with Windows" for the MSI and the portable copy: the user's Run key starts Todomark in the tray at sign-in.
// The MSIX cannot write there; it declares a startup task that Windows lists under Settings > Apps > Startup.
// The Mac and Linux have the same switch, kept as one file of the user's: a launch agent, an autostart entry.
internal static class StartWithWindows
{
    public const string TrayArgument = "--tray";

    // What the MSI runs before it removes the files, so no entry is left pointing at them.
    public const string RemoveArgument = "--remove-startup";

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private const string ValueName = "Todomark";

    // "app": the setting below; "windows": the MSIX, switched in Windows' own settings; "none": other platforms.
    public static string Mode => !OperatingSystem.IsWindows() ? "app" : UpdateChecker.InstallKind == "msix" ? "windows" : "app";

    // Only this copy's entry: one that starts another Todomark (installed beside a portable one) is not this switch's.
    public static bool IsOn => Mode == "app" && Read() is { } current && Command is { } command && string.Equals(current, command, StringComparison.OrdinalIgnoreCase);

    public static void Set(bool on)
    {
        if (!OperatingSystem.IsWindows())
        {
            try
            {
                if (on && Command is { } entry)
                {
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(EntryPath)!);
                    System.IO.File.WriteAllText(EntryPath, entry);
                }
                else
                {
                    System.IO.File.Delete(EntryPath);
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.IO.IOException)
            {
                Program.Log(ex);
            }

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
        if (!OperatingSystem.IsWindows() || Mode != "app" || Program.MultiInstance || Read() is not { } current || Command is not { } command || string.Equals(current, command, StringComparison.OrdinalIgnoreCase))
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

    // The Mac: ~/Library/LaunchAgents. Linux: the desktops' shared autostart folder.
    private static string EntryPath
    {
        get
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (OperatingSystem.IsMacOS())
            {
                return System.IO.Path.Combine(home, "Library", "LaunchAgents", "com.devolutions.todomark.plist");
            }

            string config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } set ? set : System.IO.Path.Combine(home, ".config");
            return System.IO.Path.Combine(config, "autostart", "todomark.desktop");
        }
    }

    // What starts this copy: the Run key's value on Windows, the whole entry file elsewhere.
    private static string? Command
    {
        get
        {
            if (Environment.ProcessPath is not { } exe)
            {
                return null;
            }

            if (OperatingSystem.IsWindows())
            {
                return "\"" + exe + "\" " + TrayArgument;
            }

            if (OperatingSystem.IsMacOS())
            {
                // In the menu bar only, as on Windows: the Dock icon or the menu bar icon opens the window.
                string path = System.Security.SecurityElement.Escape(exe);
                return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n"
                    + "<plist version=\"1.0\">\n<dict>\n    <key>Label</key>\n    <string>com.devolutions.todomark</string>\n    <key>ProgramArguments</key>\n    <array>\n        <string>"
                    + path + "</string>\n        <string>" + TrayArgument + "</string>\n    </array>\n    <key>RunAtLoad</key>\n    <true/>\n</dict>\n</plist>\n";
            }

            // With its window: a Linux desktop may show no tray icon to open it from.
            return "[Desktop Entry]\nType=Application\nName=Todomark\nExec=\"" + exe.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"\nIcon=todomark\nX-GNOME-Autostart-enabled=true\n";
        }
    }

    private static string? Read()
    {
        if (!OperatingSystem.IsWindows())
        {
            try
            {
                return System.IO.File.Exists(EntryPath) ? System.IO.File.ReadAllText(EntryPath) : null;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.IO.IOException)
            {
                return null;
            }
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
