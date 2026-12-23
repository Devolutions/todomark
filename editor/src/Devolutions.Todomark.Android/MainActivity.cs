namespace Devolutions.Todomark.Mobile;

using System;
using System.IO;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Provider;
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

// todomark://sync?…, the link in the code a computer shows to set up sync here (SyncInvite).
[IntentFilter(
    [Intent.ActionView],
    Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable],
    DataScheme = "todomark",
    DataHost = "sync")]
public sealed class MainActivity : AvaloniaMainActivity
{
    private const int PhotoRequest = 0x7D01;

    // The longest side of a photo kept for a line: enough to read a label or a receipt, small enough to sync.
    private const int PhotoSide = 1600;

    private TaskCompletionSource<bool>? photoTaken;

    private Java.IO.File? photoFile;

    // The running activity, for what needs one: the camera.
    public static MainActivity? Current { get; private set; }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Current = this;
        this.TakeFile(this.Intent);
    }

    protected override void OnDestroy()
    {
        if (Current == this)
        {
            Current = null;
        }

        // Gone while the camera was up: the wait ends (no photo) rather than hanging.
        this.photoTaken?.TrySetResult(false);
        this.photoTaken = null;

        base.OnDestroy();
    }

    // The phone's camera app takes the photo, into a file of this app's cache that it is lent for the purpose (no camera
    // permission needed). Returned as JPEG, upright, at most PhotoSide across; null when cancelled.
    public async Task<byte[]?> TakePhoto()
    {
        this.photoTaken?.TrySetResult(false);
        Java.IO.File folder = new(this.CacheDir, "camera");
        folder.Mkdirs();
        this.photoFile = new Java.IO.File(folder, "photo.jpg");
        this.photoFile.Delete();
        Android.Net.Uri uri = AndroidX.Core.Content.FileProvider.GetUriForFile(this, this.PackageName + ".files", this.photoFile)!;
        Intent intent = new(MediaStore.ActionImageCapture);
        intent.PutExtra(MediaStore.ExtraOutput, uri);
        intent.AddFlags(ActivityFlags.GrantWriteUriPermission | ActivityFlags.GrantReadUriPermission);
        TaskCompletionSource<bool> taken = new();
        this.photoTaken = taken;
        try
        {
            this.StartActivityForResult(intent, PhotoRequest);
        }
        catch (ActivityNotFoundException)
        {
            // No camera app on this phone.
            return null;
        }

        string path = this.photoFile.AbsolutePath;
        if (!await taken.Task || !File.Exists(path) || new FileInfo(path).Length == 0)
        {
            return null;
        }

        return await Task.Run(() => Shrink(path));
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == PhotoRequest)
        {
            this.photoTaken?.TrySetResult(resultCode == Result.Ok);
            this.photoTaken = null;
        }
    }

    // Read at the smallest power-of-two scale still larger than PhotoSide, scaled down to it, turned as the camera held it.
    private static byte[]? Shrink(string path)
    {
        BitmapFactory.Options bounds = new() { InJustDecodeBounds = true };
        BitmapFactory.DecodeFile(path, bounds);
        int side = Math.Max(bounds.OutWidth, bounds.OutHeight);
        if (side <= 0)
        {
            return null;
        }

        int sample = 1;
        while (side / (sample * 2) >= PhotoSide)
        {
            sample *= 2;
        }

        using Bitmap? read = BitmapFactory.DecodeFile(path, new BitmapFactory.Options { InSampleSize = sample });
        if (read == null)
        {
            return null;
        }

        float scale = Math.Min(1f, PhotoSide / (float)Math.Max(read.Width, read.Height));
        Android.Graphics.Matrix turn = new();
        turn.PostScale(scale, scale);
        int degrees = new Android.Media.ExifInterface(path).GetAttributeInt(Android.Media.ExifInterface.TagOrientation, (int)Android.Media.Orientation.Normal) switch
        {
            (int)Android.Media.Orientation.Rotate90 => 90,
            (int)Android.Media.Orientation.Rotate180 => 180,
            (int)Android.Media.Orientation.Rotate270 => 270,
            _ => 0,
        };
        turn.PostRotate(degrees);
        using Bitmap upright = Bitmap.CreateBitmap(read, 0, 0, read.Width, read.Height, turn, true)!;
        using MemoryStream jpeg = new();
        upright.Compress(Bitmap.CompressFormat.Jpeg!, 85, jpeg);
        File.Delete(path);
        return jpeg.ToArray();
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
