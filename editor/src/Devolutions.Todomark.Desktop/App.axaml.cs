namespace Devolutions.Todomark.Desktop;

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

public partial class App : Application
{
    private MainWindow? window;

    public override void Initialize()
    {
        Devolutions.Todomark.Views.TodoKeys.UsePlatformGestures();
        AvaloniaXamlLoader.Load(this);

        // The Win+Alt+N quick-add shortcut is registered on Windows only.
        if (!OperatingSystem.IsWindows() && TrayIcon.GetIcons(this) is { Count: > 0 } icons)
        {
            icons[0].ToolTipText = "Todomark: click to add a task, double-click to open";
        }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (this.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            this.window = new MainWindow(desktop.Args ?? []);
            desktop.MainWindow = this.window;
            this.window.Show();
            if (!Program.MultiInstance)
            {
                SingleInstance.Listen(args => Avalonia.Threading.Dispatcher.UIThread.Post(() => this.window?.OpenFromAnotherStart(args)));
            }

            QuitSignal.Listen(() => Avalonia.Threading.Dispatcher.UIThread.Post(() => this.window?.ExitApp()));
        }

        base.OnFrameworkInitializationCompleted();
    }

    private Avalonia.Threading.DispatcherTimer? trayClickTimer;

    // The tray icon has only Clicked: a double-click is a second click within the system's double-click time. Quick add
    // waits out that time, so a double-click shows or hides the window without the box flashing open and shut first.
    private void OnTrayClicked(object? sender, EventArgs e)
    {
        if (sender is not TrayIcon)
        {
            this.window?.ShowQuickAdd();
            return;
        }

        if (this.trayClickTimer is { IsEnabled: true })
        {
            this.trayClickTimer.Stop();
            this.window?.CloseQuickAdd();
            this.window?.ToggleFromTray();
            return;
        }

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

        this.trayClickTimer.Interval = doubleClick;
        this.trayClickTimer.Start();
    }

    public void RestartAfterRenderError() => this.window?.RestartAfterRenderError();

    private void OnTrayShow(object? sender, EventArgs e) => this.window?.ShowFromTray();

    private void OnTrayExit(object? sender, EventArgs e) => this.window?.ExitApp();
}
