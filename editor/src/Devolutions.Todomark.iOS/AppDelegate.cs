namespace Devolutions.Todomark.Mobile;

using System.IO;
using Avalonia;
using Avalonia.iOS;
using Avalonia.Threading;
using Foundation;
using UIKit;

// The app's entry point on iOS. Avalonia's delegate makes the window and the view, and passes on what the system says:
// the app going to the background (everything is saved then) and a file handed over by "Open with" (App.iOS.cs).
[Register("AppDelegate")]
public sealed class AppDelegate : AvaloniaAppDelegate<App>
{
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) => base.CustomizeAppBuilder(builder)
        .WithInterFont()
        .AfterSetup(_ => Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            // The sheets are saved files: a UI error is logged and the app stays up, rather than losing the session.
            App.Log(e.Exception);
            e.Handled = true;
        });
}

internal static class Program
{
    private static void Main(string[] args)
    {
        // Out of Documents, which the Files app shows: the copies kept before a sheet is replaced stay the app's own.
        TodoBackups.Root = Path.Combine(MobilePlatform.DataRoot, "backups");
        UIApplication.Main(args, null, typeof(AppDelegate));
    }
}
