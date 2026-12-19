namespace Devolutions.Todomark.Mobile;

using System;
using Foundation;

// What the shared screens (MainView, MobileSheet, MobileSettings) ask of the platform they run on: the iOS answers.
internal static class MobilePlatform
{
    public const string Name = "iOS";

    // Library/Application Support in the app's container: private to the app, and in the device's backup.
    public static string DataRoot { get; } = Folder(NSSearchPathDirectory.ApplicationSupportDirectory);

    // The app's Documents folder: the Files app shows it (On My iPhone > Todomark), so a sheet made here can be copied,
    // shared or backed up like any file. Only sheets go there.
    public static string? SheetsFolder { get; } = Folder(NSSearchPathDirectory.DocumentDirectory);

    private static string Folder(NSSearchPathDirectory directory) =>
        NSSearchPath.GetDirectories(directory, NSSearchPathDomain.User, true) is [{ Length: > 0 } path, ..]
            ? path
            : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    // A failure of the system's own file calls, reported like an IOException.
    public static bool IsError(Exception ex) => ex is NSErrorException or ObjCRuntime.ObjCException;

    // To the device's console, which Xcode and Console.app show.
    public static void Log(string text) => Console.Error.WriteLine("Todomark: " + text);
}
