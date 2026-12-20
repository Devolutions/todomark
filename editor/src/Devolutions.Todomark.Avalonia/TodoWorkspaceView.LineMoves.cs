namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.Linq;

// Alt+Up/Down beyond tasks (a heading carries its section past the next one, any other line moves by one), and Ctrl+D,
// which copies the task under the caret, its subtasks and notes, below it, open again.
public partial class TodoWorkspaceView
{
    // A heading with everything under it, past the previous or next section of the same level; never out of its parent.
    private bool MoveSection(TodoDocument doc, int index, bool up)
    {
        List<TodoOutlineEntry> outline = TodoOutline.Build(doc);
        if (outline.FirstOrDefault(e => e.Line == index) is not { } heading)
        {
            return false;
        }

        int End(TodoOutlineEntry entry) => outline.FirstOrDefault(e => e.Line > entry.Line && e.Level <= entry.Level)?.Line ?? doc.Lines.Count;
        int end = End(heading);
        int column = this.ColumnInLine();
        if (up)
        {
            if (outline.LastOrDefault(e => e.Line < index && e.Level <= heading.Level) is { } previous && previous.Level == heading.Level)
            {
                this.ApplyLines(TodoEdits.MoveBlock(doc.Lines, index, end, previous.Line), previous.Line, column);
            }
        }
        else if (outline.FirstOrDefault(e => e.Line == end) is { } next && next.Level == heading.Level)
        {
            int nextEnd = End(next);
            this.ApplyLines(TodoEdits.MoveBlock(doc.Lines, index, end, nextEnd), nextEnd - (end - index), column);
        }

        return true;
    }

    // A line that is neither a task nor a heading (a note, a description, plain text) moves by one line.
    private void MoveLine(TodoDocument doc, int index, bool up)
    {
        int target = up ? index - 1 : index + 2;
        int neighbour = up ? index - 1 : index + 1;

        // The header holds the sheet's settings: no line moves into it or out of it.
        if (doc.LineInfo[index].Kind == TodoLineKind.Header || (neighbour >= 0 && neighbour < doc.LineInfo.Count && doc.LineInfo[neighbour].Kind == TodoLineKind.Header))
        {
            return;
        }

        if (target < 0 || target > doc.Lines.Count || (!up && index + 1 >= doc.Lines.Count))
        {
            return;
        }

        this.ApplyLines(TodoEdits.MoveBlock(doc.Lines, index, index + 1, target), up ? index - 1 : index + 1, this.ColumnInLine());
    }

    // The copy goes right below, caret on it. Closed tasks in it are opened again (their done stamps go), and ids are
    // dropped, since two tasks can not share one.
    private void DuplicateAt(TodoDocument doc, int index, TodoTask? task)
    {
        if (this.viewModel == null)
        {
            return;
        }

        if (task == null && doc.LineInfo[index].Kind == TodoLineKind.Header)
        {
            return;
        }

        int start = task?.Line ?? index;
        int end = task?.End ?? index + 1;
        List<string> copy = [.. doc.Lines.Skip(start).Take(end - start)];
        for (int i = 0; i < copy.Count; i++)
        {
            if (TodoParser.ParseMarkers(copy[i]).Where(static m => m.Type == TodoMarkerType.Id).OrderByDescending(static m => m.Start).ToList() is { Count: > 0 } ids)
            {
                foreach (TodoMarker id in ids)
                {
                    copy[i] = copy[i][..id.Start].TrimEnd() + (id.End < copy[i].Length ? " " + copy[i][id.End..].TrimStart() : string.Empty);
                }
            }
        }

        List<string> lines = [.. doc.Lines];
        lines.InsertRange(end, copy);

        // Opened again from the bottom up, so each edit leaves the line numbers above it as they were.
        for (int i = end + copy.Count - 1; i >= end; i--)
        {
            TodoDocument current = TodoParser.Parse(lines, doc.Eol);
            if (TodoEdits.AllTasks(current).FirstOrDefault(t => t.Line == i) is { IsClosed: true } closed)
            {
                lines = TodoActions.SetStatus(current, closed, ' ', this.viewModel.Me, this.viewModel.Now);
            }
        }

        this.ApplyLines(lines, end, this.ColumnInLine());
    }
}
