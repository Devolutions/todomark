namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

// What a section carries besides its tasks: a colour kept on a header line ("section Q1 launch = @color=blue"), so the
// heading keeps its exact text for links, the inbox and older readers; and its level, which Tab and Shift+Tab change.
public static class TodoSections
{
    public const string PathSeparator = " › ";

    // "Q1 launch › Design" for a subsection, the name alone for a top section.
    public static string PathText(TodoHeading heading) => heading.Path.Count > 1 ? string.Join(PathSeparator, heading.Path) : heading.Name;

    // The colour the section's own header line gives it: the line for its path ("Q1 launch › Design", written when two
    // sections share the name) first, then the line for its name. Null when neither gives one.
    public static string? OwnColor(TodoHeader header, TodoHeading heading) => Cleared(RawColor(header, heading));

    // As OwnColor, but "none" when a path line clears the colour its name line or its parent would give.
    private static string? RawColor(TodoHeader header, TodoHeading heading) =>
        (heading.Path.Count > 1 ? RawColor(header, PathText(heading)) : null) ?? RawColor(header, heading.Name);

    private static string? Cleared(string? raw) => raw == None ? null : raw;

    // "@color=none": no colour, neither the name line's nor a parent's. Written when one of two same-named sections
    // loses a colour the other keeps.
    public const string None = "none";

    // The header line under the name the app writes for this section: its name, or its path when another section has
    // the same name, so colouring one "Design" leaves the other alone.
    // A path line already written stays its key, even once the name no longer repeats.
    public static string KeyOf(TodoDocument doc, TodoHeading heading) =>
        heading.Path.Count > 1 && (doc.Header.SectionProps.ContainsKey(PathText(heading))
            || doc.Sections.Count(s => string.Equals(s.Name.Trim(), heading.Name.Trim(), StringComparison.OrdinalIgnoreCase)) > 1)
            ? PathText(heading)
            : heading.Name;

    // The colour the line written under this key gives, or null.
    public static string? OwnColor(TodoHeader header, string name) => Cleared(RawColor(header, name));

    private static string? RawColor(TodoHeader header, string name)
    {
        if (!header.SectionProps.TryGetValue(name.Trim(), out string? props))
        {
            return null;
        }

        return TodoParser.ParseMarkers(props)
            .Where(static m => m.Type == TodoMarkerType.Tag && string.Equals(m.Name, "color", StringComparison.OrdinalIgnoreCase)
                && (TodoTaskStyle.IsColor(m.Value) || string.Equals(m.Value, None, StringComparison.OrdinalIgnoreCase)))
            .Select(static m => m.Value!.ToLowerInvariant())
            .FirstOrDefault();
    }

    // The section's colour, or the nearest parent's when it has none of its own (Inherited is then true).
    public static (string? Color, bool Inherited) ColorOf(TodoHeader header, TodoHeading? heading)
    {
        for (TodoHeading? h = heading; h != null; h = h.Parent)
        {
            if (RawColor(header, h) is { } color)
            {
                return color == None ? (null, false) : (color, !ReferenceEquals(h, heading));
            }
        }

        return (null, false);
    }

    // Writes or removes the section's colour line, under its name or its path (KeyOf).
    // Clearing a subsection whose colour comes from a line for its name, which another section of that name shares,
    // writes "@color=none" under its path, so the other section keeps its colour.
    public static List<string> SetColor(TodoDocument doc, TodoHeading heading, string? color)
    {
        List<string> lines = SetColor(doc, KeyOf(doc, heading), color);
        if (color == null && heading.Path.Count > 1)
        {
            TodoDocument after = TodoParser.Parse(lines, doc.Eol);
            if (OwnColor(after.Header, heading) != null)
            {
                lines = WriteColor(after, PathText(heading), None);
            }
        }

        return lines;
    }

    // Writes or removes the colour line of that key, keeping its other markers. A sheet without a header gets one.
    public static List<string> SetColor(TodoDocument doc, string name, string? color) =>
        WriteColor(doc, name, color != null && TodoTaskStyle.IsColor(color) ? color.ToLowerInvariant() : null);

    private static List<string> WriteColor(TodoDocument doc, string name, string? color)
    {
        name = name.Trim();
        string props = doc.Header.SectionProps.TryGetValue(name, out string? old) ? old : string.Empty;
        string rest = TodoTaskStyle.RemoveColor(props, null).Trim();
        string value = color == null ? rest : (rest + " @color=" + color).Trim();
        string? line = value.Length > 0 ? "section " + name + " = " + value : null;
        return WriteLine(doc, name, line);
    }

    // What still points at a heading's old name after it was edited in place: links "[[#Old]]" in this sheet's tasks,
    // and header lines keyed by its name or path, or by a path through it ("Old › Repairs"). Applied, they follow the
    // new name. The counts say what an editor offers to update; both zero when nothing points at the old name, or when
    // only the case changed (links and header lines ignore case).
    public static (List<string> Lines, int Links, bool Colour) FollowRename(TodoDocument doc, int line, string oldName)
    {
        List<string> lines = [.. doc.Lines];
        if (doc.Sections.FirstOrDefault(s => s.Line == line) is not { } heading || oldName.Trim().Length == 0
            || string.Equals(oldName.Trim(), heading.Name.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return (lines, 0, false);
        }

        string from = oldName.Trim();
        string to = heading.Name.Trim();

        // A link reaches the first heading of a name; another heading still called the old name keeps its links.
        bool othersKeep = doc.Sections.Any(s => s.Line != line && string.Equals(s.Name.Trim(), from, StringComparison.OrdinalIgnoreCase));
        int links = 0;
        if (!othersKeep
            && !to.Contains('#') && !to.Contains('|') && !to.Contains("]]", StringComparison.Ordinal))
        {
            // Only the links the parser reads: "[[#Old]]" quoted in backticks is text and stays as written.
            for (int i = 0; i < lines.Count; i++)
            {
                if (doc.LineInfo[i] is not { Kind: TodoLineKind.Task, Task: { } task } || task.Line != i)
                {
                    continue;
                }

                int textStart = TodoLabels.TextStart(lines[i]) is >= 0 and var at ? at : TodoParser.IndentOf(lines[i]).Length + 4;
                foreach (TodoMarker marker in task.Markers.Where(m => m.Type == TodoMarkerType.SheetLink).OrderByDescending(static m => m.Start))
                {
                    TodoSheetLink target = TodoLinks.Parse(marker.Value ?? string.Empty);
                    int pos = textStart + marker.Start;
                    string head = "[[#" + from;
                    if (target.File == null && target.Id == null && string.Equals(target.Heading?.Trim(), from, StringComparison.OrdinalIgnoreCase)
                        && pos + head.Length <= lines[i].Length && string.Equals(lines[i].Substring(pos, head.Length), head, StringComparison.OrdinalIgnoreCase))
                    {
                        lines[i] = lines[i][..pos] + "[[#" + to + lines[i][(pos + head.Length)..];
                        links++;
                    }
                }
            }
        }

        // The header keys: its name, its path, and the paths of its subsections, which run through it.
        string oldPath = string.Join(PathSeparator, heading.Path.Take(heading.Path.Count - 1).Append(from));
        string newPath = PathText(heading);
        bool colour = false;
        for (int i = 1; i < doc.Header.End - 1; i++)
        {
            Match m = TodoParser.SectionLineRegex().Match(lines[i].Trim());
            if (!m.Success)
            {
                continue;
            }

            string key = m.Groups[1].Value.Trim();
            // A line for the bare name moves only when no other heading still has that name: it is theirs too.
            string? renamed = string.Equals(key, from, StringComparison.OrdinalIgnoreCase) ? (othersKeep ? null : to)
                : string.Equals(key, oldPath, StringComparison.OrdinalIgnoreCase) ? newPath
                : key.StartsWith(oldPath + PathSeparator, StringComparison.OrdinalIgnoreCase) ? newPath + key[oldPath.Length..]
                : null;
            if (renamed != null)
            {
                lines[i] = "section " + renamed + " = " + m.Groups[2].Value;
                colour = true;
            }
        }

        return (lines, links, colour);
    }

    // After a heading is renamed, its header line follows it.
    public static List<string> Rename(TodoDocument doc, string oldName, string newName)
    {
        if (!doc.Header.SectionProps.TryGetValue(oldName.Trim(), out string? props) || string.Equals(oldName.Trim(), newName.Trim(), StringComparison.Ordinal))
        {
            return [.. doc.Lines];
        }

        return WriteLine(doc, oldName.Trim(), newName.Trim().Length > 0 ? "section " + newName.Trim() + " = " + props : null);
    }

    // Whether Tab (+1) or Shift+Tab (-1) can change the heading's level: a subsection needs a section above it to go
    // under, and no heading goes past # or ######.
    public static bool CanChangeLevel(TodoDocument doc, int line, int step)
    {
        if (doc.Sections.FirstOrDefault(s => s.Line == line) is not { } heading)
        {
            return false;
        }

        if (step < 0)
        {
            return heading.Level > 1;
        }

        int deepest = Subtree(doc, heading).Max(static h => h.Level);
        return deepest < 6 && doc.Sections.Any(s => s.Line < line && s.Level <= heading.Level);
    }

    // The heading and every subsection under it one level deeper (+1) or higher (-1), tasks untouched. Null when it can't.
    public static List<string>? ChangeLevel(TodoDocument doc, int line, int step)
    {
        if (!CanChangeLevel(doc, line, step) || doc.Sections.FirstOrDefault(s => s.Line == line) is not { } heading)
        {
            return null;
        }

        List<string> lines = [.. doc.Lines];
        List<TodoHeading> moved = Subtree(doc, heading);
        foreach (TodoHeading h in moved)
        {
            string text = lines[h.Line];
            lines[h.Line] = step > 0 ? "#" + text : text[1..];
        }

        // Path lines follow their sections to their new paths: every heading whose path changed (moving one can also
        // move the sections after it), each header line rewritten once from its original text.
        TodoDocument after = TodoParser.Parse(lines, doc.Eol);
        Dictionary<string, string> renames = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> stale = new(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < doc.Sections.Count && i < after.Sections.Count; i++)
        {
            string from = PathText(doc.Sections[i]);
            string to = PathText(after.Sections[i]);
            bool ambiguous = after.Sections[i].Path.Count == 1 && after.Sections.Count(s => string.Equals(s.Name.Trim(), after.Sections[i].Name.Trim(), StringComparison.OrdinalIgnoreCase)) > 1;
            if (doc.Sections[i].Path.Count > 1 && !string.Equals(from, to, StringComparison.OrdinalIgnoreCase) && !ambiguous
                && doc.Header.SectionProps.ContainsKey(from) && !doc.Header.SectionProps.ContainsKey(to))
            {
                renames.TryAdd(from, to);
            }
            else if (doc.Sections[i].Path.Count > 1 && !string.Equals(from, to, StringComparison.OrdinalIgnoreCase) && doc.Header.SectionProps.ContainsKey(from))
            {
                // Its new key is taken or ambiguous: the colour is written again below, and the old line goes.
                stale.Add(from);
            }
        }

        for (int i = 1; i < doc.Header.End - 1; i++)
        {
            Match m = TodoParser.SectionLineRegex().Match(doc.Lines[i].Trim());
            if (m.Success && renames.TryGetValue(m.Groups[1].Value.Trim(), out string? to))
            {
                lines[i] = "section " + to + " = " + m.Groups[2].Value;
            }
            else if (m.Success && stale.Contains(m.Groups[1].Value.Trim()) && TodoTaskStyle.RemoveColor(m.Groups[2].Value, null).Trim().Length == 0
                && !after.Sections.Any(s => string.Equals(PathText(s), m.Groups[1].Value.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                lines[i] = null!;
            }
        }

        lines.RemoveAll(static l => l == null);

        // Then every section keeps the colour of its own it had: a name shared after the move gets lines that keep
        // each section's colour apart. Parents first, so their subsections' lines win.
        foreach (int i in Enumerable.Range(0, after.Sections.Count).OrderBy(i => after.Sections[i].Path.Count))
        {
            TodoDocument now = TodoParser.Parse(lines, doc.Eol);
            if (i < doc.Sections.Count && i < now.Sections.Count && OwnColor(doc.Header, doc.Sections[i]) is var want && want != OwnColor(now.Header, now.Sections[i]))
            {
                lines = SetColor(now, now.Sections[i], want);
            }
        }

        return lines;
    }

    // The section that a heading would go under with Tab: the nearest heading above it at its level or higher.
    public static TodoHeading? NewParent(TodoDocument doc, int line)
    {
        TodoHeading? heading = doc.Sections.FirstOrDefault(s => s.Line == line);
        return heading == null ? null : doc.Sections.LastOrDefault(s => s.Line < line && s.Level <= heading.Level);
    }

    // The heading and the headings under it, up to the next one at its level or higher.
    public static List<TodoHeading> Subtree(TodoDocument doc, TodoHeading heading)
    {
        List<TodoHeading> result = [heading];
        foreach (TodoHeading h in doc.Sections.Where(s => s.Line > heading.Line))
        {
            if (h.Level <= heading.Level)
            {
                break;
            }

            result.Add(h);
        }

        return result;
    }

    private static List<string> WriteLine(TodoDocument doc, string name, string? line)
    {
        List<string> lines = [.. doc.Lines];
        if (doc.Header.Start < 0)
        {
            return line == null ? lines : TodoEdits.Insert(lines, 0, "---", line, "---");
        }

        int close = doc.Header.End - 1;
        List<int> found = [.. Enumerable.Range(1, Math.Max(0, close - 1))
            .Where(i => TodoParser.SectionLineRegex().Match(lines[i].Trim()) is { Success: true } m && string.Equals(m.Groups[1].Value.Trim(), name, StringComparison.OrdinalIgnoreCase))];
        for (int i = found.Count - 1; i >= 0; i--)
        {
            if (i == 0 && line != null)
            {
                lines[found[i]] = line;
            }
            else
            {
                lines.RemoveAt(found[i]);
            }
        }

        if (found.Count == 0 && line != null)
        {
            // After the other section lines, else at the end of the header.
            int last = Enumerable.Range(1, Math.Max(0, close - 1)).LastOrDefault(i => TodoParser.SectionLineRegex().IsMatch(lines[i].Trim()), -1);
            lines.Insert(last >= 0 ? last + 1 : close, line);
        }

        return lines;
    }
}
