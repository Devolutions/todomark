namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

// Copies of a sheet taken just before a save replaces it, so a damaged file (a power cut, a sync client, a bug) can be
// brought back. Kept outside the sheet's folder, where a sync client would copy them everywhere.
// Cheap on purpose: a save only compares a time kept in memory; the folder is touched once every few minutes.
public static class TodoBackups
{
    // At most one copy per sheet in this time, unless the save loses most of the sheet.
    public static readonly TimeSpan Every = TimeSpan.FromMinutes(10);

    private const int Newest = 30;

    private const int Days = 14;

    private static readonly Dictionary<string, DateTime> LastTaken = new(StringComparer.OrdinalIgnoreCase);

    private static readonly object Gate = new();

    // Settable for tests.
    public static string Root { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Devolutions", "Todomark", "backups");

    // One folder per sheet: its name, then a short hash of its full path, so two "tasks.todomark" stay apart.
    public static string FolderFor(string sheetPath)
    {
        string full = Path.GetFullPath(sheetPath);
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(full.ToUpperInvariant()));
        return Path.Combine(Root, Path.GetFileNameWithoutExtension(full) + "-" + Convert.ToHexString(hash, 0, 4).ToLowerInvariant());
    }

    // Text a disk or a sync client damaged: NUL characters, which no text sheet holds.
    public static bool LooksDamaged(string text) => text.Contains('\0', StringComparison.Ordinal);

    // Before a save replaces oldText with newText. Nothing when the old text is damaged (a backup of garbage would push a
    // good one out) or a copy was taken a moment ago, unless the new text drops more than half of a sheet of some size.
    // encode gives the bytes as the sheet holds them (its code page, its BOM), so the copy is the file as it was.
    public static void BeforeReplace(string sheetPath, string oldText, string newText, DateTime now, Func<string, byte[]>? encode = null)
    {
        if (oldText.Length == 0 || LooksDamaged(oldText))
        {
            return;
        }

        bool shrinks = oldText.Length > 1024 && newText.Length < oldText.Length / 2;
        lock (Gate)
        {
            if (!shrinks && LastTaken.TryGetValue(sheetPath, out DateTime last) && now - last < Every)
            {
                return;
            }

            LastTaken[sheetPath] = now;
        }

        try
        {
            string folder = FolderFor(sheetPath);
            Directory.CreateDirectory(folder);

            // Down to the millisecond, and never over an existing copy: two quick shrinking saves keep both versions.
            string target = Path.Combine(folder, now.ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture) + Path.GetExtension(sheetPath));
            // Forced to disk before the sheet is replaced: after a power cut the copy must be there if the new sheet is.
            using (FileStream stream = new(target, FileMode.CreateNew, FileAccess.Write))
            {
                stream.Write(encode?.Invoke(oldText) ?? new UTF8Encoding(false).GetBytes(oldText));
                stream.Flush(flushToDisk: true);
            }

            Prune(folder, now);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A backup that cannot be written never stops the save itself.
        }
    }

    // The same for a file on disk that no store has read (a Save as target): its own bytes are kept, whatever their
    // encoding, so a legacy sheet's accents survive in the copy.
    public static void BeforeReplaceFile(string sheetPath, string newText, DateTime now)
    {
        byte[] old;
        try
        {
            old = File.ReadAllBytes(sheetPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return;
        }

        (Encoding encoding, int skip) = TodoFileStore.Detect(old);
        BeforeReplace(sheetPath, encoding.GetString(old, skip, old.Length - skip), newText, now, _ => old);
    }

    // A copy's text, read the way a sheet is: UTF-8, UTF-16 by its BOM, or the legacy code page.
    public static string Read(string backupPath)
    {
        byte[] bytes = File.ReadAllBytes(backupPath);
        (Encoding encoding, int skip) = TodoFileStore.Detect(bytes);
        return encoding.GetString(bytes, skip, bytes.Length - skip);
    }

    // The copies of a sheet, newest first.
    public static IReadOnlyList<FileInfo> Of(string sheetPath)
    {
        DirectoryInfo folder = new(FolderFor(sheetPath));
        return folder.Exists ? [.. folder.GetFiles().Where(static f => !f.Name.EndsWith(".tmp", StringComparison.Ordinal)).OrderByDescending(static f => f.Name, StringComparer.Ordinal)] : [];
    }

    // The newest copies, then the last one of each day for two weeks; the rest go.
    private static void Prune(string folder, DateTime now)
    {
        List<FileInfo> files = [.. new DirectoryInfo(folder).GetFiles().OrderByDescending(static f => f.Name, StringComparer.Ordinal)];
        HashSet<string> days = [];
        foreach ((FileInfo file, int index) in files.Select(static (f, i) => (f, i)))
        {
            string day = file.Name.Length >= 8 ? file.Name[..8] : file.Name;
            bool recentDay = DateTime.TryParseExact(day, "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out DateTime date) && now.Date - date <= TimeSpan.FromDays(Days);
            if (index < Newest || (recentDay && days.Add(day)))
            {
                days.Add(day);
                continue;
            }

            file.Delete();
        }
    }
}
