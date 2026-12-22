namespace Devolutions.Todomark.Mobile;

using System;
using System.IO;
using System.Text;
using Android.Content;
using Android.Database;
using Android.Provider;
using AndroidUri = Android.Net.Uri;

// A document from the system's file picker or another app's "Open with": read and written through the content resolver,
// which reaches files in Drive, OneDrive, Downloads or on an SD card alike.
public sealed class ContentDocument : ISheetDocument
{
    private readonly ContentResolver resolver;

    private readonly AndroidUri uri;

    private ContentDocument(ContentResolver resolver, AndroidUri uri, string name, bool canWrite)
    {
        this.resolver = resolver;
        this.uri = uri;
        this.Name = name;
        this.CanWrite = canWrite;
    }

    public string Name { get; }

    public string? Uri => this.uri.ToString();

    public bool CanWrite { get; }

    // Keeps the access the picker granted across restarts where the provider allows it, so the file reopens next time.
    public static ContentDocument Open(Context context, AndroidUri uri, bool keepAccess)
    {
        ContentResolver resolver = context.ContentResolver ?? throw new InvalidOperationException("No content resolver");
        if (keepAccess)
        {
            try
            {
                resolver.TakePersistableUriPermission(uri, ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);
            }
            catch (Java.Lang.SecurityException)
            {
                try
                {
                    resolver.TakePersistableUriPermission(uri, ActivityFlags.GrantReadUriPermission);
                }
                catch (Java.Lang.SecurityException)
                {
                    // Granted for this run only (an "Open with" from a file manager): it opens, but is not reopened later.
                }
            }
        }

        bool canWrite = context.CheckCallingOrSelfUriPermission(uri, ActivityFlags.GrantWriteUriPermission) == Android.Content.PM.Permission.Granted
            || uri.Scheme == ContentResolver.SchemeFile;
        string name = DisplayName(resolver, uri);
        string? type = null;
        try
        {
            type = resolver.GetType(uri);
        }
        catch (Java.Lang.Exception)
        {
            // No type known: the name decides.
        }

        return new ContentDocument(resolver, uri, name, canWrite) { IsSheet = IsSheetName(name) || type is not null && (type.StartsWith("text/", StringComparison.OrdinalIgnoreCase) || type == "application/x-todomark") };
    }

    // Text, or named like a sheet: what the app may open. Anything else (a photo, an archive) is left alone, never edited.
    public bool IsSheet { get; private init; }

    private static bool IsSheetName(string name) => Path.GetExtension(name).ToLowerInvariant() is ".todomark" or ".todo" or ".txt" or ".md" or ".markdown";

    private static string DisplayName(ContentResolver resolver, AndroidUri uri)
    {
        try
        {
            using ICursor? cursor = resolver.Query(uri, [IOpenableColumns.DisplayName], null, null, null);
            if (cursor != null && cursor.MoveToFirst() && cursor.GetString(0) is { Length: > 0 } name)
            {
                return name;
            }
        }
        catch (Java.Lang.Exception)
        {
            // Some providers answer no queries; the address's last part names it instead.
        }

        return uri.LastPathSegment is { Length: > 0 } last ? Path.GetFileName(last) : "tasks.todomark";
    }

    public string Read()
    {
        using Stream stream = this.resolver.OpenInputStream(this.uri) ?? throw new IOException("The document could not be read.");
        using MemoryStream copy = new();
        stream.CopyTo(copy);
        byte[] bytes = copy.ToArray();
        (this.encoding, int skip) = TodoFileStore.Detect(bytes);
        return TodoLineEndings.Normalize(this.encoding.GetString(bytes, skip, bytes.Length - skip));
    }

    // UTF-8 (with or without a BOM), UTF-16 or code page 1252, kept as found, like a sheet saved on a computer.
    private Encoding encoding = new UTF8Encoding(false);

    // "wt" truncates: a shorter text never leaves the end of the longer one behind.
    public void Write(string text)
    {
        using Stream stream = this.resolver.OpenOutputStream(this.uri, "wt") ?? throw new IOException("The document could not be written.");
        byte[] bytes = [.. this.encoding.GetPreamble(), .. this.encoding.GetBytes(text)];
        stream.Write(bytes, 0, bytes.Length);
        stream.Flush();
    }

    // A copy saved where the user picked (Save a copy): written once, then left alone.
    public static void WriteCopy(Context context, AndroidUri uri, string text)
    {
        ContentResolver resolver = context.ContentResolver ?? throw new InvalidOperationException("No content resolver");
        using Stream stream = resolver.OpenOutputStream(uri, "wt") ?? throw new IOException("The document could not be written.");
        byte[] bytes = new UTF8Encoding(false).GetBytes(text);
        stream.Write(bytes, 0, bytes.Length);
    }

    public static string NameOf(Context context, AndroidUri uri) => context.ContentResolver is { } resolver ? DisplayName(resolver, uri) : uri.LastPathSegment ?? string.Empty;
}
