namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

// One [[...]] link: File is null for this sheet; at most one of Heading and Id is set. Label is the shown text, null when
// the link gives none; DisplayLabel is what a viewer draws in that case.
public sealed record TodoSheetLink(string? File, string? Heading, string? Id, string? Label)
{
    public string DisplayLabel => this.Label
        ?? (this.Heading != null ? (this.File != null ? this.File + " › " + this.Heading : this.Heading) : this.File ?? "^" + this.Id);
}

public static partial class TodoLinks
{
    public static readonly string[] Extensions = [".todomark", ".todo", ".todo.txt", ".txt", ".md"];

    // An id is 2 to 32 letters, digits, - or _, starting with a letter or a digit.
    [GeneratedRegex(@"\s\^([A-Za-z0-9][A-Za-z0-9_-]{1,31})\s*$")]
    private static partial Regex TrailingIdRegex();

    [GeneratedRegex(@"^(.*?)\^([A-Za-z0-9][A-Za-z0-9_-]{1,31})$")]
    private static partial Regex ShortIdRegex();

    // [[file#Heading]], [[file#^id]], and the short [[file^id]]; the first | starts the shown text, "#^" starts an id,
    // otherwise the first # starts a heading.
    public static TodoSheetLink Parse(string inner)
    {
        int bar = inner.IndexOf('|');
        string target = (bar >= 0 ? inner[..bar] : inner).Trim();
        string? shown = bar >= 0 ? inner[(bar + 1)..].Trim() : null;
        string? heading = null;
        string? id = null;
        string file = target;
        int idMark = target.IndexOf("#^", StringComparison.Ordinal);
        int hash = target.IndexOf('#');
        if (idMark >= 0)
        {
            id = target[(idMark + 2)..].Trim();
            file = target[..idMark];
        }
        else if (hash >= 0)
        {
            heading = target[(hash + 1)..].Trim();
            file = target[..hash];
        }
        else if (ShortIdRegex().Match(target) is { Success: true } shortId)
        {
            id = shortId.Groups[2].Value;
            file = shortId.Groups[1].Value;
        }

        file = file.Trim();
        return new TodoSheetLink(file.Length > 0 ? file : null, heading is { Length: > 0 } ? heading : null, id is { Length: > 0 } ? id : null, shown is { Length: > 0 } ? shown : null);
    }

    // What a link reads as inside a title: its shown text, else the target as written between the brackets.
    public static string ShownText(string inner)
    {
        int bar = inner.IndexOf('|');
        return Parse(inner).Label ?? (bar >= 0 ? inner[..bar] : inner).Trim();
    }

    public static string WithoutId(string text, out string? id)
    {
        Match m = TrailingIdRegex().Match(text);
        id = m.Success ? m.Groups[1].Value : null;
        return m.Success ? text[..m.Index].TrimEnd() : text;
    }

    // The 0-based line a link points to in doc, -1 when it is missing; a link to the whole sheet is its first line.
    public static int FindLine(TodoDocument doc, TodoSheetLink link)
    {
        if (link.Heading != null)
        {
            return doc.Sections.FirstOrDefault(h => string.Equals(h.Name, link.Heading, StringComparison.OrdinalIgnoreCase))?.Line ?? -1;
        }

        if (link.Id == null)
        {
            return doc.Header.End;
        }

        for (int i = doc.Header.End; i < doc.Lines.Count; i++)
        {
            if (IdsOn(doc, i).Contains(link.Id, StringComparer.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    // The ids used on more than one line, without case, in file order; the first line owns the id.
    public static List<TodoDuplicateId> DuplicateIds(TodoDocument doc)
    {
        Dictionary<string, (string Id, List<int> Lines)> found = new(StringComparer.OrdinalIgnoreCase);
        List<string> order = [];
        for (int i = doc.Header.End; i < doc.Lines.Count; i++)
        {
            foreach (string id in IdsOn(doc, i))
            {
                if (!found.TryGetValue(id, out (string Id, List<int> Lines) entry))
                {
                    entry = (id, []);
                    found[id] = entry;
                    order.Add(id);
                }

                entry.Lines.Add(i);
            }
        }

        return order.Select(id => found[id]).Where(static e => e.Lines.Count > 1).Select(static e => new TodoDuplicateId(e.Id, e.Lines)).ToList();
    }

    private static IEnumerable<string> IdsOn(TodoDocument doc, int index)
    {
        TodoLineInfo info = doc.LineInfo[index];
        if (info is { Kind: TodoLineKind.Task, Task: { } task } && task.Line == index && task.Id != null)
        {
            yield return task.Id;
        }
        else if (info.Heading?.Id is { } headingId)
        {
            yield return headingId;
        }
        else if (info.Kind is TodoLineKind.Text or TodoLineKind.Title && TrailingIdRegex().Match(doc.Lines[index]) is { Success: true } m)
        {
            yield return m.Groups[1].Value;
        }
    }

    // The link to line index, from a sheet at fromPath (null: the same sheet), written as [[file#^id]]. A heading is linked
    // by its name unless the name has # | or ]] in it, and a whole-sheet link needs nothing, so only a task or text line
    // (or such a heading) without an id gets one: the only line changed.
    public static (string Link, List<string> Lines) LinkTo(TodoDocument doc, int index, string? targetPath, string? fromPath, Func<int>? random = null)
    {
        List<string> lines = [.. doc.Lines];
        string file = FileReference(targetPath, fromPath);
        if (index < doc.Header.End || index >= doc.Lines.Count || doc.LineInfo[index].Kind == TodoLineKind.Blank)
        {
            return ("[[" + (file.Length > 0 ? file : "#") + "]]", lines);
        }

        TodoLineInfo info = doc.LineInfo[index];
        if (info.Heading is { } heading && heading.Id == null && !heading.Name.Contains('#') && !heading.Name.Contains('|') && !heading.Name.Contains("]]", StringComparison.Ordinal))
        {
            return ("[[" + file + "#" + heading.Name + "]]", lines);
        }

        string? id = IdsOn(doc, index).FirstOrDefault();
        if (id == null)
        {
            id = NewId(doc, random ?? (() => Random.Shared.Next()));
            lines[index] = lines[index].TrimEnd() + " ^" + id;
        }

        return ("[[" + file + "#^" + id + "]]", lines);
    }

    private static string NewId(TodoDocument doc, Func<int> random)
    {
        HashSet<string> used = new(StringComparer.OrdinalIgnoreCase);
        for (int i = doc.Header.End; i < doc.Lines.Count; i++)
        {
            used.UnionWith(IdsOn(doc, i));
        }

        const string chars = "abcdefghijkmnpqrstuvwxyz23456789";
        while (true)
        {
            int n = random();
            string id = new([chars[n % 32], chars[n / 32 % 32], chars[n / 1024 % 32]]);
            if (!used.Contains(id))
            {
                return id;
            }
        }
    }

    // How a link from fromPath names targetPath: empty for the same sheet, else relative, without a .todomark extension.
    public static string FileReference(string? targetPath, string? fromPath)
    {
        if (targetPath == null || (fromPath != null && string.Equals(Path.GetFullPath(targetPath), Path.GetFullPath(fromPath), StringComparison.OrdinalIgnoreCase)))
        {
            return string.Empty;
        }

        string reference = fromPath != null ? Path.GetRelativePath(Path.GetDirectoryName(Path.GetFullPath(fromPath))!, targetPath) : targetPath;
        reference = reference.Replace('\\', '/');
        return reference.EndsWith(".todomark", StringComparison.OrdinalIgnoreCase) ? reference[..^9] : reference;
    }

    // The name as written wins over the same name with a known extension added; null when no such file exists.
    public static string? ResolveFile(string file, string? fromPath)
    {
        string folder = fromPath != null ? Path.GetDirectoryName(Path.GetFullPath(fromPath))! : Environment.CurrentDirectory;
        string baseName = Path.GetFullPath(Path.Combine(folder, file));
        List<string> candidates = [baseName, .. Extensions.Select(e => baseName + e)];
        string? exact = candidates.FirstOrDefault(File.Exists);
        if (exact != null)
        {
            return exact;
        }

        // A file name matches without case: scan the folder when the name as written is missing.
        string? directory = Path.GetDirectoryName(baseName);
        if (directory == null || !Directory.Exists(directory))
        {
            return null;
        }

        string[] names = Directory.EnumerateFiles(directory).Select(static p => Path.GetFileName(p)).ToArray();
        foreach (string candidate in candidates)
        {
            string? found = names.FirstOrDefault(n => string.Equals(n, Path.GetFileName(candidate), StringComparison.OrdinalIgnoreCase));
            if (found != null)
            {
                return Path.Combine(directory, found);
            }
        }

        return null;
    }
}
