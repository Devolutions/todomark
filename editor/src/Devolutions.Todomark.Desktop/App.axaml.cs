namespace Devolutions.Todomark.Desktop;

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Devolutions.Todomark.Desktop.Resources;

public partial class App : Application
{
    private MainWindow? window;

    public override void Initialize()
    {
        Devolutions.Todomark.Views.TodoKeys.UsePlatformGestures();
        Devolutions.Todomark.Views.TodoKeys.UseKeyNames(WindowStrings.Key_Ctrl, WindowStrings.Key_Shift);
        AvaloniaXamlLoader.Load(this);

        // The Win+Alt+N quick-add shortcut is registered on Windows only.
        if (OperatingSystem.IsWindows())
        {
            // White on a dark taskbar, black on a light one, like the system's own icons; again when the theme changes.
            this.UseTaskbarTrayIcon();
            if (this.PlatformSettings is { } platform)
            {
                platform.ColorValuesChanged += (_, _) => this.UseTaskbarTrayIcon();
            }
        }

        if (!OperatingSystem.IsWindows() && TrayIcon.GetIcons(this) is { Count: > 0 } icons)
        {
            icons[0].ToolTipText = DialogStrings.Tray_Tip;
            if (OperatingSystem.IsMacOS())
            {
                // One colour that macOS tints itself, black on a light menu bar and white on a dark one.
                using System.IO.Stream picture = Avalonia.Platform.AssetLoader.Open(new Uri("avares://Todomark/Assets/tray-mac.png"));
                icons[0].Icon = new WindowIcon(picture);
                MacOSProperties.SetIsTemplateIcon(icons[0], true);
            }
        }
    }

    private bool? trayOnLightTaskbar;

    private void UseTaskbarTrayIcon()
    {
        bool light = TaskbarIsLight();
        if (light == this.trayOnLightTaskbar || TrayIcon.GetIcons(this) is not { Count: > 0 } icons)
        {
            return;
        }

        this.trayOnLightTaskbar = light;
        using System.IO.Stream picture = Avalonia.Platform.AssetLoader.Open(new Uri(light ? "avares://Todomark/Assets/tray-black.ico" : "avares://Todomark/Assets/tray-white.ico"));
        icons[0].Icon = new WindowIcon(picture);
    }

    // The taskbar follows "Windows mode", not "app mode": a light app theme can sit on a dark taskbar.
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static bool TaskbarIsLight()
    {
        try
        {
            using Microsoft.Win32.RegistryKey? key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("SystemUsesLightTheme") is int value && value != 0;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            return false;
        }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (this.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            this.window = new MainWindow(desktop.Args ?? []);
            desktop.MainWindow = this.window;
            if (Array.IndexOf(desktop.Args ?? [], StartWithWindows.TrayArgument) >= 0)
            {
                this.window.StartInTray();
            }
            else
            {
                this.window.Show();
            }

            StartWithWindows.Refresh();
            if (!Program.MultiInstance)
            {
                SingleInstance.Listen(args => Avalonia.Threading.Dispatcher.UIThread.Post(() => this.window?.OpenFromAnotherStart(args)));
            }

            QuitSignal.Listen(() => Avalonia.Threading.Dispatcher.UIThread.Post(() => this.window?.ExitApp()));
            if (OperatingSystem.IsMacOS())
            {
                this.ListenToMac(desktop);
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    // macOS hands over a file opened from the Finder (a double-click, Open With, a drop on the Dock icon) as an event,
    // not on the command line, and says when the Dock icon is clicked while no window shows.
    private void ListenToMac(IClassicDesktopStyleApplicationLifetime desktop)
    {
        if (this.TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activation)
        {
            activation.Activated += (_, e) =>
            {
                if (e is FileActivatedEventArgs opened)
                {
                    string[] files = [.. System.Linq.Enumerable.OfType<string>(System.Linq.Enumerable.Select(opened.Files, static f => Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(f)))];
                    if (files.Length > 0)
                    {
                        this.window?.OpenFromAnotherStart(files);
                    }
                }
                else if (e.Kind == ActivationKind.Reopen)
                {
                    this.window?.ShowFromTray();
                }
            };
        }

        // Quit (the menu, ⌘Q, the Dock) closes the windows by default, and closing only hides ours: it exits instead,
        // asking about unsaved sheets first. With nothing to ask, ExitApp has shut the app down by the time it returns,
        // so a log-out is not held back; an exit already under way is left to finish.
        desktop.ShutdownRequested += (_, e) =>
        {
            if (this.window is not { IsExiting: false } open)
            {
                return;
            }

            e.Cancel = true;
            open.ExitApp();
        };
    }

    private Avalonia.Threading.DispatcherTimer? trayClickTimer;

    // Read at the first click of a double-click, before showing anything changes it.
    private bool trayWindowWasInFront;

    // The tray icon has only Clicked: a double-click is a second click within the system's double-click time. Quick add
    // waits out that time and a little more (Clicked comes when the button is released, later than the press Windows
    // times), so a double-click always shows the window, never the box.
    private void OnTrayClicked(object? sender, EventArgs e)
    {
        if (sender is not TrayIcon)
        {
            this.window?.ShowQuickAdd();
            return;
        }

        // A double-click switches the window: away to the tray when it was in front, back in front otherwise.
        if (this.trayClickTimer is { IsEnabled: true })
        {
            this.trayClickTimer.Stop();
            this.window?.CloseQuickAdd();
            if (this.trayWindowWasInFront)
            {
                this.window?.HideToTray();
            }
            else
            {
                this.window?.ShowFromTray();
            }

            return;
        }

        this.trayWindowWasInFront = this.window?.WasInFront == true;

        TimeSpan doubleClick = this.PlatformSettings?.GetDoubleTapTime(Avalonia.Input.PointerType.Mouse) ?? TimeSpan.FromMilliseconds(500);
        if (this.trayClickTimer == null)
        {
            this.trayClickTimer = new Avalonia.Threading.DispatcherTimer();
            this.trayClickTimer.Tick += (_, _) =>
            {
                this.trayClickTimer.Stop();
                this.window?.ShowQuickAdd();
            };
        }

        this.trayClickTimer.Interval = doubleClick + TimeSpan.FromMilliseconds(150);
        this.trayClickTimer.Start();
    }

    public void RestartAfterRenderError() => this.window?.RestartAfterRenderError();

    private void OnTrayShow(object? sender, EventArgs e) => this.window?.ShowFromTray();

    // A dialog needs its owner on screen.
    private void OnTraySettings(object? sender, EventArgs e)
    {
        this.window?.ShowFromTray();
        this.window?.OpenAppSettings();
    }

    private void OnTrayExit(object? sender, EventArgs e) => this.window?.ExitApp();
}
