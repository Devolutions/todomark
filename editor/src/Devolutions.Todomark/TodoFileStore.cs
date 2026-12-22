namespace Devolutions.Todomark;

using System;
using System.IO;
using System.Text;
using System.Threading;

// Reads and writes one list file, and reports edits made outside the app (a sync client, another editor, an agent).
public sealed class TodoFileStore : IDisposable
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    // How the file was encoded when last read, so a save writes it back the same way.
    private Encoding encoding = Utf8NoBom;

    private readonly FileSystemWatcher? watcher;

    private readonly Timer debounce;

    // Volatile: written under the lock, read by BaseText without it (a string reference is read whole).
    private volatile string lastText = string.Empty;

    public TodoFileStore(string path)
    {
        this.Path = System.IO.Path.GetFullPath(path);
        this.debounce = new Timer(_ => this.CheckDisk(), null, Timeout.Infinite, Timeout.Infinite);
        string? folder = System.IO.Path.GetDirectoryName(this.Path);
        if (folder != null && Directory.Exists(folder))
        {
            try
            {
                FileSystemWatcher watching = new(folder, System.IO.Path.GetFileName(this.Path))
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                };
                watching.Changed += this.OnDiskEvent;
                watching.Created += this.OnDiskEvent;
                watching.Renamed += this.OnDiskEvent;
                watching.EnableRaisingEvents = true;
                this.watcher = watching;
            }
            catch (PlatformNotSupportedException)
            {
                // iOS has no file watcher. A save still finds a version written by someone else before it writes
                // (Save returns false), so nothing is overwritten unseen; it is only noticed later.
            }
        }
    }

    public string Path { get; }

    // Raised on a thread-pool thread with the new text.
    public event EventHandler<string>? ChangedOnDisk;

    public string Load()
    {
        this.lastText = File.Exists(this.Path) ? this.ReadShared(this.Path, true) : string.Empty;
        return this.lastText;
    }

    // Returns false, writing nothing, when the file changed on disk since it was last read or written: a sync client's
    // version is never overwritten without the user choosing to.
    public bool Save(string text, bool force = false)
    {
        lock (this.gate)
        {
            // Forced, it writes even unchanged text: the disk may hold something else, damaged or not.
            if (text == this.lastText && !force)
            {
                return true;
            }

            // The file as it is now: compared with the base, and kept as the backup byte for byte, whatever its encoding,
            // and whoever wrote it (a forced save replaces someone else's version).
            byte[]? old = File.Exists(this.Path) ? ReadBytes(this.Path) : null;
            string? oldText = old == null ? null : Decode(old, out _);
            if (!force && oldText != null && oldText != this.lastText)
            {
                return false;
            }

            string temp = TempFor(this.Path);
            try
            {
                WriteDurably(temp, this.Encode(text));
                if (old != null)
                {
                    TodoBackups.BeforeReplace(this.Path, oldText!, text, DateTime.Now, _ => old);
                }

                ReplaceWith(temp, this.Path);
            }
            finally
            {
                DeleteLeftover(temp);
            }

            // Only once it is on disk: a failed save must not make the file look changed by someone else next time.
            this.lastText = text;
            return true;
        }
    }

    // Any text file the app owns (a copy of an unsaved sheet, a file saved with Save as): a temporary file beside it,
    // forced to disk, then moved over it, so the file is either the old one or the new one, never part of either.
    public static void WriteTextSafely(string path, string text)
    {
        string temp = TempFor(path);
        try
        {
            WriteDurably(temp, Utf8NoBom.GetBytes(text));
            ReplaceWith(temp, path);
        }
        finally
        {
            DeleteLeftover(temp);
        }
    }

    // A write that failed leaves its temporary behind, a whole copy of the sheet; each retry would add one. Best effort:
    // the failure being reported is the write's own.
    private static void DeleteLeftover(string temp)
    {
        try
        {
            File.Delete(temp);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Still held by whoever refused the move; nothing more to do.
        }
    }

    // A name of its own per write, so two writers of one file (an autosave and a Save as onto it) never share a temporary.
    private static string TempFor(string path) => path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";

    // Flushed through the disk cache: without it a power cut after the move can leave an empty or zero-filled file,
    // because the move reached the disk before the bytes did. The length check catches a disk that wrote less.
    private static void WriteDurably(string path, byte[] bytes)
    {
        using (FileStream stream = new(path, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }

        if (new FileInfo(path).Length != bytes.Length)
        {
            throw new IOException("The file was not fully written: " + path);
        }
    }

    // An antivirus, the search indexer or a sync client often holds a just-written file for a moment, and Windows then
    // refuses to replace it. The move is all or nothing, so the sheet on disk stays whole while it is retried.
    private static void ReplaceWith(string temp, string path)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temp, path, true);
                return;
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException && attempt < 10)
            {
                Thread.Sleep(50);
            }
        }
    }

    public bool Exists => File.Exists(this.Path);

    // The last version read from or written to disk: the common base for a three-way merge. Read without the lock, which a
    // save holds through its disk writes: the editor reads it on every keystroke and must not wait for the disk.
    public string BaseText => this.lastText;

    private readonly object gate = new();

    // Read and compared with one line ending: a file that mixes them is not changed for that alone, and gets the one most of
    // its lines use at its next save.
    // Reads the file without moving the merge base.
    public string ReadDisk() => File.Exists(this.Path) ? this.ReadShared(this.Path, false) : string.Empty;

    // The host took the disk version (reloaded it): saves compare against it from now on.
    public void Accept(string text)
    {
        lock (this.gate)
        {
            this.lastText = text;
        }
    }

    // The name of the encoding a save will use, for the status bar: null for plain UTF-8.
    public string? EncodingNote => this.encoding switch
    {
        UTF8Encoding u when u.GetPreamble().Length > 0 => "UTF-8 with BOM",
        UTF8Encoding => null,
        UnicodeEncoding => "UTF-16",
        _ => this.encoding.WebName,
    };

    // UTF-8 (with or without a BOM, kept as found) and UTF-16 by their BOM; bytes that are not valid UTF-8 are a legacy
    // Windows file, read as code page 1252 so its accents survive a save instead of turning into U+FFFD.
    private string ReadShared(string path, bool remember)
    {
        string text = Decode(ReadBytes(path), out Encoding found);
        if (remember)
        {
            this.encoding = found;
        }

        return text;
    }

    private static byte[] ReadBytes(string path)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using MemoryStream copy = new();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static string Decode(byte[] bytes, out Encoding found)
    {
        (found, int skip) = Detect(bytes);
        return TodoLineEndings.Normalize(found.GetString(bytes, skip, bytes.Length - skip));
    }

    public static (Encoding Encoding, int Skip) Detect(byte[] bytes)
    {
        if (bytes is [0xEF, 0xBB, 0xBF, ..])
        {
            return (new UTF8Encoding(true), 3);
        }

        if (bytes is [0xFF, 0xFE, ..])
        {
            return (new UnicodeEncoding(false, true), 2);
        }

        if (bytes is [0xFE, 0xFF, ..])
        {
            return (new UnicodeEncoding(true, true), 2);
        }

        try
        {
            StrictUtf8.GetCharCount(bytes);
            return (Utf8NoBom, 0);
        }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return (Encoding.GetEncoding(1252), 0);
        }
    }

    // A backup brought back: the next save writes it in its own encoding, not in the one of the damaged file it replaces.
    public void UseEncodingOf(string file)
    {
        lock (this.gate)
        {
            this.encoding = Detect(File.ReadAllBytes(file)).Encoding;
        }
    }

    // A character the file's legacy code page cannot hold (an emoji typed into a 1252 file) moves the file to UTF-8
    // rather than saving it as "?".
    private byte[] Encode(string text)
    {
        if (this.encoding.CodePage == 1252)
        {
            Encoding strict = Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            try
            {
                return strict.GetBytes(text);
            }
            catch (EncoderFallbackException)
            {
                this.encoding = Utf8NoBom;
            }
        }

        byte[] preamble = this.encoding.GetPreamble();
        byte[] body = this.encoding.GetBytes(text);
        return preamble.Length == 0 ? body : [.. preamble, .. body];
    }

    private void OnDiskEvent(object sender, FileSystemEventArgs e) => this.debounce.Change(300, Timeout.Infinite);

    private void CheckDisk()
    {
        try
        {
            if (!File.Exists(this.Path))
            {
                return;
            }

            string text = this.ReadShared(this.Path, false);
            bool changed;
            lock (this.gate)
            {
                changed = text != this.lastText;
            }

            // lastText moves only when the host accepts the text (Accept) so Save can still see the conflict.
            if (changed)
            {
                this.ChangedOnDisk?.Invoke(this, text);
            }
        }
        catch (IOException)
        {
            // The writer still holds the file: the next change event retries.
            this.debounce.Change(500, Timeout.Infinite);
        }
    }

    public void Dispose()
    {
        this.watcher?.Dispose();
        this.debounce.Dispose();
    }
}
