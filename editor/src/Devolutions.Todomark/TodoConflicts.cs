namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

// What the file holds but no rule reads, because another line or marker wins (SPEC "Repeats and conflicts"): a second
// due date, a setting written again further down, a section line that names no heading. An editor shows these as
// ignored, so a person sees why the second date never counts instead of guessing.
public static class TodoConflicts
{
    // The markers of a task that lose: a second shorthand of a single-value kind, and a long form ("@due=...") where a
    // shorthand or an earlier long form of the same kind already counts. Each with its kind: due, start, priority,
    // category or id.
    public static List<(TodoMarker Marker, string Kind)> IgnoredMarkers(TodoTask task)
    {
        List<(TodoMarker, string)> ignored = [];
        HashSet<string> taken = new(StringComparer.Ordinal);
        foreach (TodoMarker marker in task.Markers.OrderBy(static m => m.Start))
        {
            if (KindOf(marker.Type) is { } kind && !taken.Add(kind))
            {
                ignored.Add((marker, kind));
            }
        }

        // The shorthand wins over the long form wherever it is on the line, so the long forms come second.
        HashSet<TodoMarker> plain = [.. task.NonTwinTags];
        foreach (TodoMarker tag in task.Tags.Where(t => !plain.Contains(t)).OrderBy(static t => t.Start))
        {
            string? kind = tag.Name?.ToLowerInvariant();
            if (kind is "due" or "start" or "priority" or "category" && !taken.Add(kind))
            {
                ignored.Add((tag, kind));
            }
        }

        return ignored;
    }

    // The header lines no rule reads, by line, with their kind: "setting" (written again further down, where the last
    // line counts), "section" (the same section written again further down) or "nosection" (no heading of that name
    // or path).
    public static Dictionary<int, string> IgnoredHeaderLines(TodoDocument doc)
    {
        Dictionary<int, string> ignored = [];
        if (doc.Header.End < 2)
        {
            return ignored;
        }

        HashSet<string> later = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> sections = new(StringComparer.OrdinalIgnoreCase);
        foreach (TodoHeading heading in doc.Sections)
        {
            sections.Add(heading.Name.Trim());
            sections.Add(TodoSections.PathText(heading));
        }

        // Read from the bottom: the last line of a key is the one that counts.
        for (int i = doc.Header.End - 2; i >= 1; i--)
        {
            string line = doc.Lines[i].Trim();
            if (Setting(line) is { } name)
            {
                if (!later.Add("set:" + name))
                {
                    ignored[i] = "setting";
                }
            }
            else if (TodoParser.SectionLineRegex().Match(line) is { Success: true } m)
            {
                string key = m.Groups[1].Value.Trim();
                if (!later.Add("section:" + key))
                {
                    ignored[i] = "section";
                }
                else if (!sections.Contains(key))
                {
                    ignored[i] = "nosection";
                }
            }
        }

        return ignored;
    }

    // The name of the section a "nosection" line points at, for the message that says so.
    public static string? SectionName(string line) =>
        TodoParser.SectionLineRegex().Match(line.Trim()) is { Success: true } m ? m.Groups[1].Value.Trim() : null;

    private static string? Setting(string line)
    {
        Match m = TodoParser.SetLineRegex().Match(line);
        if (!m.Success)
        {
            m = TodoParser.OldSettingLineRegex().Match(line);
        }

        return m.Success ? m.Groups[1].Value.ToLowerInvariant() : null;
    }

    private static string? KindOf(TodoMarkerType type) => type switch
    {
        TodoMarkerType.Due => "due",
        TodoMarkerType.Start => "start",
        TodoMarkerType.Priority => "priority",
        TodoMarkerType.Category => "category",
        TodoMarkerType.Id => "id",
        _ => null,
    };
}
