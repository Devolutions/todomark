namespace Devolutions.Todomark;

using System.Collections.Generic;

// One entry of a sheet's outline: a # heading, or a plain title line that groups the tasks under it, with how many of its
// tasks are open and how many closed (a Done section has only closed ones). The totals add its subsections; Color is its
// own colour or its parent's (Inherited), and Path names its parents ("Q1 launch › Design").
public sealed record TodoOutlineEntry(int Line, string Name, int Level, int Open, int Closed = 0)
{
    public int TotalOpen { get; init; } = Open;

    public int TotalClosed { get; init; } = Closed;

    public bool HasChildren { get; init; }

    public string? Color { get; init; }

    public bool Inherited { get; init; }

    public string Path { get; init; } = Name;
}

public static class TodoOutline
{
    // The headings and titles in line order, each with the open tasks up to the next entry: one pass over the lines,
    // so it stays cheap on a sheet of thousands of lines.
    public static List<TodoOutlineEntry> Build(TodoDocument doc)
    {
        List<TodoOutlineEntry> entries = [];
        int open = 0;
        int closed = 0;
        int headingLevel = 0;
        for (int i = 0; i < doc.LineInfo.Count; i++)
        {
            TodoLineInfo info = doc.LineInfo[i];
            if (info.Kind == TodoLineKind.Heading && info.Heading is { } heading)
            {
                Close(entries, open, closed);
                open = 0;
                closed = 0;
                headingLevel = heading.Level;
                entries.Add(new TodoOutlineEntry(i, heading.Name, heading.Level, 0));
            }
            else if (info.Kind == TodoLineKind.Title && IsSectionTitle(doc, i))
            {
                Close(entries, open, closed);
                open = 0;
                closed = 0;
                entries.Add(new TodoOutlineEntry(i, doc.Lines[i].Trim(), headingLevel + 1, 0));
            }
            else if (info.Kind == TodoLineKind.Task && info.Task is { } task && task.Line == i)
            {
                if (task.IsClosed)
                {
                    closed++;
                }
                else
                {
                    open++;
                }
            }
        }

        Close(entries, open, closed);
        return Roll(doc, entries);
    }

    // Adds each entry's subsections (the entries after it at a deeper level) to its totals, and its colour and path.
    private static List<TodoOutlineEntry> Roll(TodoDocument doc, List<TodoOutlineEntry> entries)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            TodoOutlineEntry entry = entries[i];
            int open = entry.Open;
            int closed = entry.Closed;
            bool subsections = false;
            TodoHeading? heading = doc.LineInfo[entry.Line].Heading;
            for (int j = i + 1; heading != null && j < entries.Count && entries[j].Level > entry.Level; j++)
            {
                open += entries[j].Open;
                closed += entries[j].Closed;

                // A plain title line groups the heading's own tasks: only a deeper heading makes it a parent.
                subsections |= doc.LineInfo[entries[j].Line].Heading != null;
            }

            (string? color, bool inherited) = heading != null ? TodoSections.ColorOf(doc.Header, heading) : (null, false);
            entries[i] = entry with
            {
                TotalOpen = open,
                TotalClosed = closed,
                HasChildren = subsections,
                Color = color,
                Inherited = inherited,
                Path = heading != null ? TodoSections.PathText(heading) : entry.Name,
            };
        }

        return entries;
    }

    // The section a line goes to when none is picked, as the phone's capture line names it: the sheet's inbox when one of
    // its sections has that name, or when the sheet or the app sets one (adding then makes it, as quick add does); else
    // its first section other than the one finished tasks move to. Null for a sheet without sections: lines go at its top.
    public static string? DefaultAddSection(TodoDocument doc, IReadOnlyList<TodoOutlineEntry> outline)
    {
        string inbox = TodoSettings.Get(doc, TodoSettings.Inbox).Trim();
        foreach (TodoOutlineEntry entry in outline)
        {
            if (string.Equals(entry.Name.Trim(), inbox, System.StringComparison.OrdinalIgnoreCase))
            {
                return entry.Name;
            }
        }

        bool set = (TodoSettings.Read(doc.Header).TryGetValue(TodoSettings.Inbox, out string? value) && IsChosen(value))
            || (TodoSettings.AppDefaults.TryGetValue(TodoSettings.Inbox, out string? app) && IsChosen(app));
        if (set)
        {
            return inbox;
        }

        string done = TodoActions.DoneSectionName(doc);
        foreach (TodoOutlineEntry entry in outline)
        {
            if (!string.Equals(entry.Name.Trim(), done, System.StringComparison.OrdinalIgnoreCase))
            {
                return entry.Name;
            }
        }

        return null;

        static bool IsChosen(string? value) => value != null && value.Trim().Length > 0 && !value.Trim().Equals("default", System.StringComparison.OrdinalIgnoreCase);
    }

    // A title names a section when it stands apart: first in the file, or after a blank line or a heading. A line wedged
    // between tasks, or one that starts like a box ("[j] …", "[X]--"), is a mistyped task, not a section.
    private static bool IsSectionTitle(TodoDocument doc, int line)
    {
        string text = doc.Lines[line].TrimStart();
        if (text.Length >= 3 && text[0] == '[' && text[2] == ']')
        {
            return false;
        }

        return line == 0 || doc.LineInfo[line - 1].Kind is TodoLineKind.Blank or TodoLineKind.Heading or TodoLineKind.Header;
    }

    private static void Close(List<TodoOutlineEntry> entries, int open, int closed)
    {
        if (entries.Count > 0)
        {
            entries[^1] = entries[^1] with { Open = open, Closed = closed };
        }
    }
}
