namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Linq;

public enum TodoSortKey
{
    Status,
    Priority,
    Due,
    Category,
    Title,
}

// Sorts one run of sibling tasks: blocks that follow each other with nothing between them. Headings, titles, text and
// blank lines never move, so a sort can not carry a task into another section or group.
public static class TodoSort
{
    public static (int Start, int End, int Count)? RunAt(TodoDocument doc, int lineIndex)
    {
        List<TodoTask> run = Run(doc, lineIndex);
        return run.Count < 2 ? null : (run[0].Line, run[^1].End, run.Count);
    }

    // The lines unchanged when the line is not in a run of two or more siblings. The sort is stable: ties keep their order.
    public static List<string> Sort(TodoDocument doc, int lineIndex, TodoSortKey key)
    {
        List<string> lines = [.. doc.Lines];
        List<TodoTask> run = Run(doc, lineIndex);
        if (run.Count < 2)
        {
            return lines;
        }

        List<TodoTask> sorted = key switch
        {
            TodoSortKey.Status => [.. run.OrderBy(static t => t.Status.Kind switch { TodoStatusKind.Active => 0, TodoStatusKind.Open => 1, _ => 2 })],
            TodoSortKey.Priority => [.. run.OrderByDescending(static t => t.Priority).ThenBy(static t => t.IsClosed)],
            TodoSortKey.Due => [.. run.OrderBy(static t => t.Due == null || t.IsClosed).ThenBy(t => DueKey(t), StringComparer.Ordinal)],
            TodoSortKey.Category => [.. run.OrderBy(static t => t.Category == null).ThenBy(static t => t.Category, StringComparer.OrdinalIgnoreCase)],
            _ => [.. run.OrderBy(static t => t.Title, StringComparer.CurrentCultureIgnoreCase)],
        };

        List<string> body = sorted.SelectMany(t => lines.GetRange(t.Line, t.End - t.Line)).ToList();
        int start = run[0].Line;
        lines.RemoveRange(start, run[^1].End - start);
        lines.InsertRange(start, body);
        return lines;
    }

    // A week, month or year due date sorts by its last day, like the planning rules compare it.
    private static string DueKey(TodoTask task) => task.Due == null ? string.Empty : TodoPlanning.DueEnd(task.Due)?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? task.Due;

    private static List<TodoTask> Run(TodoDocument doc, int lineIndex)
    {
        TodoTask? at = TodoEdits.AllTasks(doc).Where(t => t.Line <= lineIndex && lineIndex < Math.Max(t.End, t.Line + 1)).OrderByDescending(static t => t.Line).FirstOrDefault();
        if (at == null)
        {
            return [];
        }

        // The run is the siblings of the task under the line: for a child note, the task it belongs to.
        if (at.Line != lineIndex && at.Children.FirstOrDefault(c => c.Line <= lineIndex && lineIndex < c.End) is { } child)
        {
            at = child;
        }

        List<TodoTask> siblings = TodoEdits.AllTasks(doc).Where(t => t.Parent == at.Parent && t.Indent == at.Indent).OrderBy(static t => t.Line).ToList();
        int index = siblings.IndexOf(at);
        int first = index;
        while (first > 0 && siblings[first - 1].End == siblings[first].Line)
        {
            first--;
        }

        int last = index;
        while (last < siblings.Count - 1 && siblings[last].End == siblings[last + 1].Line)
        {
            last++;
        }

        return siblings.GetRange(first, last - first + 1);
    }
}
