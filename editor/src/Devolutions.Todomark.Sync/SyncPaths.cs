namespace Devolutions.Todomark.Sync;

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

// Which files belong to the library, shared by every provider and device so they all see the same set:
// - always: sheets, images wherever they sit, and anything under a sheet's .assets folder;
// - documents (PDF, Word, Excel…) once a sheet links to them with [[…]], so a linked file travels with its sheet
//   while the user's other files in the folder are left alone.
// Hidden files and folders never sync: they hold the provider's marker, the encryption key file and removed files.
public static partial class SyncPaths
{
    // GitHub refuses files over 100 MB; staying well under keeps uploads quick on a phone too.
    public const long MaxFileBytes = 50L * 1024 * 1024;

    // Documents are attachments, not archives: a smaller cap keeps one big file from slowing every device.
    public const long MaxDocumentBytes = 25L * 1024 * 1024;

    private static readonly string[] TextExtensions = [".todomark", ".todo", ".txt", ".md"];

    // The image types SPEC.md previews.
    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".gif", ".webp"];

    private static readonly string[] DocumentExtensions =
    [
        ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".odt", ".ods", ".odp", ".rtf", ".csv",
        ".svg", ".heic", ".bmp", ".tif", ".tiff", ".zip", ".json", ".xml", ".log",
    ];

    // Files kept no matter what links to them.
    public static bool IsSynced(string path)
    {
        if (!IsVisible(path))
        {
            return false;
        }

        var segments = path.Split('/');
        for (var i = 0; i < segments.Length - 1; i++)
        {
            if (segments[i].EndsWith(".assets", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return IsText(path) || Has(path, ImageExtensions);
    }

    // A type that syncs once a sheet links to it.
    public static bool IsDocument(string path) => IsVisible(path) && !IsSynced(path) && Has(path, DocumentExtensions);

    // Neither hidden nor empty: every file the folder providers list, for the engine to sort.
    public static bool IsVisible(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        foreach (var segment in path.Split('/'))
        {
            if (segment.Length == 0 || segment[0] == '.')
            {
                return false;
            }
        }

        return true;
    }

    public static long MaxBytes(string path) => IsDocument(path) ? MaxDocumentBytes : MaxFileBytes;

    // Text files are merged line by line; anything else is kept whole.
    public static bool IsText(string path) => Has(path, TextExtensions);

    // The library paths a sheet links to: [[target]], [[target|shown]], [[target#part]], relative to the sheet's own
    // folder. Links that leave the library or point to the web are left out.
    public static IEnumerable<string> Links(string sheetPath, string text)
    {
        var slash = sheetPath.LastIndexOf('/');
        var folder = slash < 0 ? "" : sheetPath[..(slash + 1)];
        foreach (Match match in LinkPattern().Matches(text))
        {
            var target = match.Groups[1].Value.Trim().Replace('\\', '/');
            // The short [[plans^r4k]] form: the id is not part of the file name.
            if (ShortId().Match(target) is { Success: true } shortId)
            {
                target = shortId.Groups[1].Value;
            }

            if (target.Length == 0 || target.Contains("://", StringComparison.Ordinal) || target.StartsWith('/') || (target.Length > 1 && target[1] == ':'))
            {
                continue;
            }

            if (Normalize(folder + Uri.UnescapeDataString(target)) is { } path)
            {
                yield return path;
            }
        }
    }

    public static string Hash(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));

    private static string? Normalize(string path)
    {
        var parts = new List<string>();
        foreach (var part in path.Split('/'))
        {
            if (part.Length == 0 || part == ".")
            {
                continue;
            }

            if (part == "..")
            {
                if (parts.Count == 0)
                {
                    return null;
                }

                parts.RemoveAt(parts.Count - 1);
                continue;
            }

            parts.Add(part);
        }

        return parts.Count == 0 ? null : string.Join('/', parts);
    }

    private static bool Has(string path, string[] extensions)
    {
        var extension = Path.GetExtension(path);
        foreach (var known in extensions)
        {
            if (string.Equals(extension, known, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    [GeneratedRegex(@"^(.+?)\^[A-Za-z0-9][A-Za-z0-9_-]{1,31}$")]
    private static partial Regex ShortId();

    [GeneratedRegex(@"\[\[([^\]\|#\r\n]+)")]
    private static partial Regex LinkPattern();

    // "work.todomark" -> "work (conflict Laptop).todomark", for a binary file changed on two devices.
    public static string ConflictCopy(string path, string device)
    {
        var slash = path.LastIndexOf('/');
        var folder = slash < 0 ? "" : path[..(slash + 1)];
        var name = path[(slash + 1)..];
        var dot = name.LastIndexOf('.');
        var stem = dot <= 0 ? name : name[..dot];
        var extension = dot <= 0 ? "" : name[dot..];
        return $"{folder}{stem} (conflict {device}){extension}";
    }
}
