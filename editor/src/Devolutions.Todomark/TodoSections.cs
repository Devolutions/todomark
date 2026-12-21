namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Linq;

// What a section carries besides its tasks: a colour kept on a header line ("section Q1 launch = @color=blue"), so the
// heading keeps its exact text for links, the inbox and older readers; and its level, which Tab and Shift+Tab change.
public static class TodoSections
{
    public const string PathSeparator = " › ";

    // "Q1 launch › Design" for a subsection, the name alone for a top section.
    public static string PathText(TodoHeading heading) => heading.Path.Count > 1 ? string.Join(PathSeparator, heading.Path) : heading.Name;

    // The colour the section's own header line gives it: the line for its path ("Q1 launch › Design", written when two
    // sections share the name) first, then the line for its name. Null when neither gives one.
    public static string? OwnColor(TodoHeader header, TodoHeading heading) =>
        (heading.Path.Count > 1 ? OwnColor(header, PathText(heading)) : null) ?? OwnColor(header, heading.Name);

    // The header line under the name the app writes for this section: its name, or its path when another section has
    // the same name, so colouring one "Design" leaves the other alone.
    // A path line already written stays its key, even once the name no longer repeats.
    public static string KeyOf(TodoDocument doc, TodoHeading heading) =>
        heading.Path.Count > 1 && (doc.Header.SectionProps.ContainsKey(PathText(heading))
            || doc.Sections.Count(s => string.Equals(s.Name.Trim(), heading.Name.Trim(), StringComparison.OrdinalIgnoreCase)) > 1)
            ? PathText(heading)
            : heading.Name;

    // The colour the line written under this key gives, or null.
    public static string? OwnColor(TodoHeader header, string name)
    {
        if (!header.SectionProps.TryGetValue(name.Trim(), out string? props))
        {
            return null;
        }

        return TodoParser.ParseMarkers(props)
            .Where(static m => m.Type == TodoMarkerType.Tag && string.Equals(m.Name, "color", StringComparison.OrdinalIgnoreCase) && TodoTaskStyle.IsColor(m.Value))
            .Select(static m => m.Value!.ToLowerInvariant())
            .FirstOrDefault();
    }

    // The section's colour, or the nearest parent's when it has none of its own (Inherited is then true).
    public static (string? Color, bool Inherited) ColorOf(TodoHeader header, TodoHeading? heading)
    {
        for (TodoHeading? h = heading; h != null; h = h.Parent)
        {
            if (OwnColor(header, h) is { } color)
            {
                return (color, !ReferenceEquals(h, heading));
            }
        }

        return (null, false);
    }

    // Writes or removes the section's colour line, under its name or its path (KeyOf).
    public static List<string> SetColor(TodoDocument doc, TodoHeading heading, string? color) => SetColor(doc, KeyOf(doc, heading), color);

    // Writes or removes the colour line of that key, keeping its other markers. A sheet without a header gets one.
    public static List<string> SetColor(TodoDocument doc, string name, string? color)
    {
        name = name.Trim();
        string props = doc.Header.SectionProps.TryGetValue(name, out string? old) ? old : string.Empty;
        string rest = TodoTaskStyle.RemoveColor(props, null).Trim();
        string value = color != null && TodoTaskStyle.IsColor(color) ? TodoTaskStyle.AddColor(rest, color.ToLowerInvariant()) : rest;
        string? line = value.Length > 0 ? "section " + name + " = " + value : null;
        return WriteLine(doc, name, line);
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

        // A line written under a section's path follows it to its new path, so nesting keeps the colour. Header lines
        // are replaced in place: the heading lines don't move.
        TodoDocument after = TodoParser.Parse(lines, doc.Eol);
        foreach (TodoHeading h in moved)
        {
            string oldKey = PathText(h);
            if (h.Path.Count < 2 || !doc.Header.SectionProps.TryGetValue(oldKey, out string? props)
                || after.Sections.FirstOrDefault(s => s.Line == h.Line) is not { } now)
            {
                continue;
            }

            for (int i = 1; i < doc.Header.End - 1; i++)
            {
                if (TodoParser.SectionLineRegex().Match(lines[i].Trim()) is { Success: true } m && string.Equals(m.Groups[1].Value.Trim(), oldKey, StringComparison.OrdinalIgnoreCase))
                {
                    lines[i] = "section " + PathText(now) + " = " + props;
                }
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
