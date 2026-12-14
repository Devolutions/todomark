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
            icons[0].ToolTipText = "Todomark: click to add a task";
        }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (this.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            this.window = new MainWindow(desktop.Args ?? []);
            desktop.MainWindow = this.window;
            this.window.Show();
            QuitSignal.Listen(() => Avalonia.Threading.Dispatcher.UIThread.Post(() => this.window?.ExitApp()));
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void OnTrayClicked(object? sender, EventArgs e) => this.window?.ShowQuickAdd();

    private void OnTrayShow(object? sender, EventArgs e) => this.window?.ShowFromTray();

    private void OnTrayExit(object? sender, EventArgs e) => this.window?.ExitApp();
}
