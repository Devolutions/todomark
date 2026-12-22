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
            activation.Deactivated += (_, _) =>
            {
                this.MainView?.LeaveNotes();
                this.MainView?.SaveAll();
                this.MainView?.SetSyncActive(false);
            };

            // Back on screen: a document another app or device changed meanwhile is read again.
            activation.Activated += (_, e) =>
            {
                this.MainView?.Sheet?.Refresh();
                this.MainView?.SetSyncActive(true);
                this.OnActivated(e);
                this.MainView?.ResumeNotes();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    // What else brings the app to the front on this platform: on iOS, a file handed over by "Open with".
    partial void OnActivated(ActivatedEventArgs e);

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

        MobilePlatform.Log(ex?.ToString() ?? "unknown error");
    }
}
