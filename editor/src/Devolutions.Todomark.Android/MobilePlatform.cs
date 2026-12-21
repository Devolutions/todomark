namespace Devolutions.Todomark.Mobile;

using System;

// What the shared screens (MainView, MobileSheet, MobileSettings) ask of the platform they run on. The iOS app compiles
// those same files with its own MobilePlatform.
internal static class MobilePlatform
{
    public const string Name = "Android";

    // /data/data/net.devolutions.todomark/files: private to the app, and carried to a new phone by Android's backup
    // (allowBackup).
    public static string DataRoot => Android.App.Application.Context.FilesDir?.AbsolutePath ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    // Null: the app's own sheets stay in its private storage, in "sheets".
    public static string? SheetsFolder => null;

    // A failure of the platform's own file calls, reported like an IOException.
    public static bool IsError(Exception ex) => ex is Java.Lang.Exception;

    public static void Log(string text) => Android.Util.Log.Error("Todomark", text);

    // Private like DataRoot, but left out of the system's backup: for the sync key.
    public static string PrivateRoot => Android.App.Application.Context.NoBackupFilesDir?.AbsolutePath ?? DataRoot;

    // How the phone is named in the sync's history: "Google Pixel 7".
    public static string DeviceName => (Android.OS.Build.Manufacturer + " " + Android.OS.Build.Model).Trim();
}
