namespace Devolutions.Todomark.Mobile;

using System;
using System.IO;
using System.Text;
using Avalonia.Platform.Storage;
using Foundation;
using UniformTypeIdentifiers;

// A file from the system's picker or another app's "Open with": in iCloud Drive, another app's folder or On My iPhone.
// Read and written where it is, through the access the system granted to it (a security-scoped address, which Avalonia's
// storage file holds and opens around each read and write).
public sealed class StorageDocument : ISheetDocument
{
    public const string BookmarkPrefix = "bookmark:";

    private readonly IStorageFile file;

    private readonly string? bookmark;

    public StorageDocument(IStorageFile file, string? bookmark)
    {
        this.file = file;
        this.bookmark = bookmark;

        // The file's own name: the storage file's is the one Files shows, which can leave the extension out.
        this.Name = file.TryGetLocalPath() is { Length: > 0 } path ? Path.GetFileName(path) : file.Name;
    }

    public string Name { get; }

    // The bookmark that finds the file again at the next start, even renamed or moved; null when the system gave none.
    public string? Uri => this.bookmark == null ? null : BookmarkPrefix + this.bookmark;

    // Known at the first read: a file in a place that takes no changes opens to be read only.
    public bool CanWrite { get; private set; } = true;

    // Text, or named like a sheet: what the app may open. Anything else (a photo, an archive) is left alone, never edited.
    public bool IsSheet
    {
        get
        {
            string extension = Path.GetExtension(this.Name).TrimStart('.').ToLowerInvariant();
            return extension is "todomark" or "todo" or "txt" or "md" or "markdown"
                || extension.Length > 0 && UTType.CreateFromExtension(extension) is { } type && type.ConformsTo(UTTypes.Text);
        }
    }

    public string Read()
    {
        using Stream stream = this.file.OpenReadAsync().GetAwaiter().GetResult();

        // Asked while the stream holds the access to the file.
        if (this.file.TryGetLocalPath() is { Length: > 0 } path)
        {
            this.CanWrite = NSFileManager.DefaultManager.IsWritableFile(path);
        }

        using MemoryStream copy = new();
        stream.CopyTo(copy);
        byte[] bytes = copy.ToArray();
        (this.encoding, int skip) = TodoFileStore.Detect(bytes);
        return TodoLineEndings.Normalize(this.encoding.GetString(bytes, skip, bytes.Length - skip));
    }

    // UTF-8 (with or without a BOM), UTF-16 or code page 1252, kept as found, like a sheet saved on a computer.
    private Encoding encoding = new UTF8Encoding(false);

    // The stream replaces the file's content: a shorter text never leaves the end of the longer one behind.
    public void Write(string text) => WriteTo(this.file, [.. this.encoding.GetPreamble(), .. this.encoding.GetBytes(text)]);

    // A copy saved where the user picked (Save a copy): written once, then left alone.
    public static void WriteCopy(IStorageFile target, string text) => WriteTo(target, new UTF8Encoding(false).GetBytes(text));

    private static void WriteTo(IStorageFile target, byte[] bytes)
    {
        using Stream stream = target.OpenWriteAsync().GetAwaiter().GetResult();
        stream.Write(bytes, 0, bytes.Length);
        stream.Flush();
    }
}
