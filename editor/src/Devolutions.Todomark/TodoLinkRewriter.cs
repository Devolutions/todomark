namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

// Keeps [[...]] links right when files move: a sheet or a folder renamed or moved, or the sheet holding the links moved
// itself. Paths are compared as text, since the old files are gone by then; the heading, id and shown text of a link
// stay as written, and so does the way its file was named (with or without the extension).
public static partial class TodoLinkRewriter
{
    [GeneratedRegex(@"\[\[([^\]\r\n]+?)\]\]")]
    private static partial Regex LinkRegex();

    // text is a sheet that was at oldSheetPath and is now at newSheetPath (the same path when it did not move). moves are
    // (old, new) full paths of files or folders that moved. Returns the text with its links rewritten, or the same string.
    public static string Rewrite(string text, string oldSheetPath, string newSheetPath, IReadOnlyList<(string Old, string New)> moves)
    {
        string oldFolder = Path.GetDirectoryName(Path.GetFullPath(oldSheetPath))!;
        string newFolder = Path.GetDirectoryName(Path.GetFullPath(newSheetPath))!;
        bool sheetMoved = !SamePath(oldFolder, newFolder);
        return LinkRegex().Replace(text, match =>
        {
            string inner = match.Groups[1].Value;
            TodoSheetLink link = TodoLinks.Parse(inner);
            if (link.File is not { } file || file.Contains("://", StringComparison.Ordinal))
            {
                return match.Value;
            }

            int start = inner.IndexOf(file, StringComparison.Ordinal);
            string target = Path.GetFullPath(Path.Combine(oldFolder, file));
            string? moved = Map(target, moves);
            if (moved is null && !sheetMoved)
            {
                return match.Value;
            }

            string reference = Path.GetRelativePath(newFolder, moved ?? target).Replace('\\', '/');
            return "[[" + inner[..start] + reference + inner[(start + file.Length)..] + "]]";
        });
    }

    // Where a link's target went: itself when it moved, inside a moved folder, or with the extension the link left out.
    private static string? Map(string target, IReadOnlyList<(string Old, string New)> moves)
    {
        foreach ((string oldPath, string newPath) in moves)
        {
            string from = Path.TrimEndingDirectorySeparator(Path.GetFullPath(oldPath));
            string to = Path.TrimEndingDirectorySeparator(Path.GetFullPath(newPath));
            if (SamePath(target, from))
            {
                return to;
            }

            // [[work]] for work.todomark: the moved file without the same extension.
            foreach (string extension in TodoLinks.Extensions)
            {
                if (SamePath(target + extension, from) && to.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                {
                    return to[..^extension.Length];
                }
            }

            if (target.StartsWith(from + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return to + target[from.Length..];
            }
        }

        return null;
    }

    private static bool SamePath(string a, string b) => string.Equals(a, b, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
}
