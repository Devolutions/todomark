namespace Devolutions.Todomark.Sync;

using System;
using System.Collections.Generic;

// Which files must leave the device encrypted. The sheet decides, in its header, so every device decides the same:
//   set sync-encrypt = on       this sheet is encrypted
//   set sync-encrypt = off      this sheet stays readable (for an agent working on the repository, say)
//   (left out, or "default")    the library's choice, from the sync settings
// A sensitive sheet takes along its .assets folder and every file it links to: a file linked from both a readable and
// an encrypted sheet is encrypted.
public static class SyncSensitivity
{
    public static HashSet<string> Compute(IReadOnlyDictionary<string, string> sheets, IEnumerable<string> paths, bool encryptByDefault)
    {
        var sensitive = new HashSet<string>(StringComparer.Ordinal);
        var assetFolders = new List<string>();
        foreach (var (path, text) in sheets)
        {
            if (!IsSensitive(text, encryptByDefault))
            {
                continue;
            }

            sensitive.Add(path);
            sensitive.UnionWith(SyncPaths.Links(path, text));
            var slash = path.LastIndexOf('/');
            var folder = slash < 0 ? "" : path[..(slash + 1)];
            assetFolders.Add(folder + TodoImages.SheetStem(path[(slash + 1)..]) + ".assets/");
        }

        foreach (var path in paths)
        {
            foreach (var folder in assetFolders)
            {
                if (path.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
                {
                    sensitive.Add(path);
                    break;
                }
            }
        }

        return sensitive;
    }

    public static bool IsSensitive(string sheetText, bool encryptByDefault) =>
        Decide(TodoParser.Parse(sheetText).Header.Settings.TryGetValue(TodoSettings.SyncEncrypt, out var set) ? set : null, encryptByDefault);

    // What a sheet's sync-encrypt value means, given the library's default.
    public static bool Decide(string? value, bool encryptByDefault)
    {
        return (value ?? "").Trim().ToLowerInvariant() switch
        {
            "on" or "yes" or "true" => true,
            "off" or "no" or "false" => false,
            "" or "default" => encryptByDefault,
            // Anything else (a typo, a merge leftover) fails closed: encrypted, never sent readable by mistake.
            _ => true,
        };
    }
}
