namespace Devolutions.Todomark.Sync;

using System;
using System.Collections.Generic;
using System.Linq;

// Which files must leave the device encrypted. The sheet decides, in its header, so every device decides the same:
//   set sync-encrypt = on       this sheet is encrypted
//   set sync-encrypt = off      this sheet stays readable (for an agent working on the repository, say)
//   (left out, or "default")    the library's choice, from the sync settings
// A sensitive sheet takes along its .assets folder and every file it links to: a file linked from both a readable and
// an encrypted sheet is encrypted.
public static partial class SyncSensitivity
{
    public static HashSet<string> Compute(IReadOnlyDictionary<string, string> sheets, IEnumerable<string> paths, bool encryptByDefault)
    {
        var listed = paths as IReadOnlyCollection<string> ?? paths.ToList();
        paths = listed;
        // A link names its file as the editor reads it: without the extension ([[plans]] for plans.todomark) and in any case.
        var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var known in listed)
        {
            byName.TryAdd(known, known);
        }

        string Resolve(string link) =>
            new[] { link }.Concat(TodoLinks.Extensions.Select(e => link + e)).Select(c => byName.GetValueOrDefault(c)).FirstOrDefault(c => c is not null) ?? link;

        var sensitive = new HashSet<string>(StringComparer.Ordinal);
        var assetFolders = new List<string>();
        var imageFolders = new List<string>();
        foreach (var (path, text) in sheets)
        {
            var doc = TodoParser.Parse(text);
            if (!Decide(doc.Header.Settings.TryGetValue(TodoSettings.SyncEncrypt, out var set) ? set : null, encryptByDefault))
            {
                continue;
            }

            sensitive.Add(path);
            sensitive.UnionWith(SyncPaths.Links(path, text).Select(Resolve));
            var slash = path.LastIndexOf('/');
            var folder = slash < 0 ? "" : path[..(slash + 1)];
            assetFolders.Add(folder + TodoImages.SheetStem(path[(slash + 1)..]) + ".assets/");

            // Where its pasted images go ("set images"): a folder of its own, or "." for the sheet's folder, whose images
            // (not its sheets) go encrypted.
            var images = TodoImages.FolderSetting(doc, path);
            if (images == ".")
            {
                imageFolders.Add(folder);
            }
            else
            {
                assetFolders.Add(folder + images + "/");
            }
        }

        foreach (var path in paths)
        {
            if (assetFolders.Any(f => path.StartsWith(f, StringComparison.OrdinalIgnoreCase))
                || (!SyncPaths.IsText(path) && imageFolders.Any(f => path.StartsWith(f, StringComparison.OrdinalIgnoreCase) && !path[f.Length..].Contains('/'))))
            {
                sensitive.Add(path);
            }
        }

        // A conflict copy keeps the encryption of the file it was copied from.
        foreach (var path in paths)
        {
            if (ConflictCopyRegex().Match(path) is { Success: true } copy && sensitive.Contains(copy.Groups[1].Value + copy.Groups[2].Value))
            {
                sensitive.Add(path);
            }
        }

        return sensitive;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^(.*) \(conflict [^)/]*\)(\.[^./]*)?$")]
    private static partial System.Text.RegularExpressions.Regex ConflictCopyRegex();

    public static bool IsSensitive(string sheetText, bool encryptByDefault) =>
        Decide(TodoParser.Parse(sheetText).Header.Settings.TryGetValue(TodoSettings.SyncEncrypt, out var set) ? set : null, encryptByDefault);

    // What a sheet's sync-encrypt value means, given the library's default.
    public static bool Decide(string? value, bool encryptByDefault)
    {
        return (value ?? "").Trim().ToLowerInvariant() switch
        {
            "on" => true,
            "off" => false,
            "" or "default" => encryptByDefault,
            // Anything else (a typo, a merge leftover) fails closed: encrypted, never sent readable by mistake.
            _ => true,
        };
    }
}
