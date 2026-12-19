namespace Devolutions.Todomark.Mobile;

using System;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;
using Avalonia.Threading;

[Application]
public sealed class TodomarkApplication : AvaloniaAndroidApplication<App>
{
    public TodomarkApplication(IntPtr javaReference, JniHandleOwnership transfer)
        : base(javaReference, transfer)
    {
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) => base.CustomizeAppBuilder(builder)
        .WithInterFont()
        .AfterSetup(_ => Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            // The sheets are saved files: a UI error is logged and the app stays up, rather than losing the session.
            App.Log(e.Exception);
            e.Handled = true;
        });
}

// One activity for the whole app. SingleTask: a file opened from another app comes to the running copy (OnNewIntent).
[Activity(
    Label = "Todomark",
    Theme = "@style/Todomark.Theme",
    Icon = "@mipmap/ic_launcher",
    MainLauncher = true,
    Exported = true,
    LaunchMode = LaunchMode.SingleTask,
    WindowSoftInputMode = Android.Views.SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Density)]
[IntentFilter(
    [Intent.ActionView, Intent.ActionEdit],
    Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable],
    DataSchemes = ["content", "file"],
    DataMimeTypes = ["text/plain", "text/markdown", "text/x-todomark", "application/x-todomark"])]

// Android knows no type for ".todomark": file managers hand such a file over as a stream of bytes. Offered any of those,
// the app opens only one named like a sheet (ContentDocument.IsSheet).
[IntentFilter(
    [Intent.ActionView, Intent.ActionEdit],
    Categories = [Intent.CategoryDefault],
    DataSchemes = ["content"],
    DataMimeTypes = ["application/octet-stream"])]
public sealed class MainActivity : AvaloniaMainActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        this.TakeFile(this.Intent);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        this.TakeFile(intent);
    }

    private void TakeFile(Intent? intent)
    {
        if (intent?.Action is not (Intent.ActionView or Intent.ActionEdit) || intent.Data is not { } uri)
        {
            return;
        }

        if (Avalonia.Application.Current is App { MainView: { } view })
        {
            Dispatcher.UIThread.Post(() => view.OpenUri(uri, keepAccess: false));
        }
        else
        {
            App.PendingOpen = uri;
        }
    }
}
