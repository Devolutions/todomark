namespace Devolutions.Todomark.Mobile;

using System;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

public partial class App : Application
{
    public MainView? MainView { get; private set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (this.ApplicationLifetime is ISingleViewApplicationLifetime single)
        {
            this.MainView = new MainView();
            single.MainView = this.MainView;
        }

        // Android may end a backgrounded app without warning: everything is written the moment it leaves the screen.
        if (this.TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activation)
        {
            activation.Deactivated += (_, _) => this.MainView?.SaveAll();

            // Back on screen: a document another app or device changed meanwhile is read again.
            activation.Activated += (_, _) => this.MainView?.Sheet?.Refresh();
        }

        base.OnFrameworkInitializationCompleted();
    }

    // Set by MainActivity when it is started with a file ("Open with", a tap in a file manager) before the view exists.
    public static global::Android.Net.Uri? PendingOpen { get; set; }

    public static void Log(Exception? ex)
    {
        try
        {
            string path = System.IO.Path.Combine(MobileSettings.Root, "errors.log");
            System.IO.File.AppendAllText(path, DateTime.Now.ToString("u") + " " + ex + Environment.NewLine + Environment.NewLine);
        }
        catch (System.IO.IOException)
        {
        }

        global::Android.Util.Log.Error("Todomark", ex?.ToString() ?? "unknown error");
    }
}
