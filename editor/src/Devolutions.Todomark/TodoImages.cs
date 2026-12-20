namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

// Images in a sheet: a [[path.png]] link points to an image file beside the sheet, and a pasted image is saved in the
// folder "set images" names (default: the sheet's name with .assets) and linked that way.
public static class TodoImages
{
    private static readonly string[] Extensions = [".png", ".jpg", ".jpeg", ".gif", ".webp"];

    public static bool IsImage(string? target) =>
        target != null && Extensions.Any(e => target.EndsWith(e, StringComparison.OrdinalIgnoreCase));

    // The image a link points to: its file part when that names an image, else null.
    public static string? ImageTarget(TodoSheetLink link) =>
        link.File != null && link.Heading == null && link.Id == null && IsImage(link.File) ? link.File : null;

    // The first image linked on the task's own line, else in its notes and description lines: what a card shows.
    public static string? FirstImage(TodoTask task)
    {
        IEnumerable<TodoMarker> markers = task.Markers
            .Concat(task.Notes.SelectMany(static n => TodoParser.ParseMarkers(n.Text)))
            .Concat(task.Description.SelectMany(static d => TodoParser.ParseMarkers(d.Text)));
        return markers.Where(static m => m.Type == TodoMarkerType.SheetLink && m.Value != null)
            .Select(static m => ImageTarget(TodoLinks.Parse(m.Value!)))
            .FirstOrDefault(static t => t != null);
    }

    // "work.todo.txt" gives "work": every known sheet extension comes off, so the folder reads like the sheet's name.
    public static string SheetStem(string sheetPath)
    {
        string name = Path.GetFileName(sheetPath);
        foreach (string extension in new[] { ".todo.txt", ".todomark", ".todo", ".txt", ".md" })
        {
            if (name.Length > extension.Length && name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                return name[..^extension.Length];
            }
        }

        return Path.GetFileNameWithoutExtension(name);
    }

    // The folder written into links, relative to the sheet, with forward slashes: "." stays the sheet's own folder. A
    // value that leaves the sheet's folder (a full path, a drive, "..") falls back to the default: a shared sheet must not
    // send pastes elsewhere on the disk, and such a link would break on the next computer anyway.
    public static string FolderSetting(TodoDocument doc, string sheetPath)
    {
        string value = TodoSettings.Get(doc, TodoSettings.Images).Trim().Replace('\\', '/').TrimEnd('/');
        bool leaves = value.StartsWith('/') || value.Contains(':') || value.Split('/').Contains("..");
        return value.Length == 0 || leaves ? SheetStem(sheetPath) + ".assets" : value;
    }

    // Where a pasted image goes and the link to it: a new name built from the time, never an existing file. A photo taken
    // on a phone comes as "photo", ".jpg".
    public static (string FullPath, string Link) PastePath(TodoDocument doc, string sheetPath, DateTime now, Func<string, bool> exists, string prefix = "paste", string extension = ".png")
    {
        string folder = FolderSetting(doc, sheetPath);
        string sheetFolder = Path.GetDirectoryName(Path.GetFullPath(sheetPath))!;
        string directory = folder == "." ? sheetFolder : Path.GetFullPath(Path.Combine(sheetFolder, folder));
        string stamp = prefix + "-" + now.ToString("yyyy-MM-dd-HHmm", CultureInfo.InvariantCulture);
        string name = stamp + extension;
        for (int n = 2; exists(Path.Combine(directory, name)); n++)
        {
            name = stamp + "-" + n + extension;
        }

        string target = folder == "." ? name : folder + "/" + name;
        return (Path.Combine(directory, name), "[[" + target + "]]");
    }
}
