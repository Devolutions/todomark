namespace Devolutions.Todomark;

using System.Collections.Generic;

// One entry of a sheet's outline: a # heading, or a plain title line that groups the tasks under it, with how many of its
// tasks are open and how many closed (a Done section has only closed ones).
public sealed record TodoOutlineEntry(int Line, string Name, int Level, int Open, int Closed = 0);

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
        return entries;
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
