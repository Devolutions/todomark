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

        // TodoEdits.MoveSection keeps the blank line that separates sections, so a moved title stays a section.
        int End(TodoOutlineEntry entry) => outline.FirstOrDefault(e => e.Line > entry.Line && e.Level <= entry.Level)?.Line ?? doc.Lines.Count;
        int? before = null;
        if (up)
        {
            if (outline.LastOrDefault(e => e.Line < index && e.Level <= heading.Level) is not { } previous || previous.Level != heading.Level)
            {
                return true;
            }

            before = previous.Line;
        }
        else
        {
            if (outline.FirstOrDefault(e => e.Line == End(heading)) is not { } next || next.Level != heading.Level)
            {
                return true;
            }

            int after = End(next);
            before = after < doc.Lines.Count && outline.Any(e => e.Line == after) ? after : null;
        }

        (List<string> lines, int line) = TodoEdits.MoveSection(doc, index, before);
        this.ApplyLines(lines, line, this.ColumnInLine());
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
        List<string> lines = [.. doc.Lines];
        lines.InsertRange(end, doc.Lines.Skip(start).Take(end - start));

        // One parse: every edit below stays on its own line, so the line numbers hold. Only task lines change: a ^id
        // written in a note is text, not an id. A closed copy is opened in place, without moving to or from Done.
        TodoDocument parsed = TodoParser.Parse(lines, doc.Eol);
        foreach (TodoTask copied in TodoEdits.AllTasks(parsed).Where(t => t.Line >= end && t.Line < end + (end - start)))
        {
            string body = copied.Text;
            foreach (TodoMarker id in TodoParser.ParseMarkers(body).Where(static m => m.Type == TodoMarkerType.Id).OrderByDescending(static m => m.Start))
            {
                body = (body[..id.Start].TrimEnd() + " " + body[id.End..].TrimStart()).Trim();
            }

            if (copied.IsClosed)
            {
                lines = TodoEdits.SetStatus(lines, copied.Line, ' ');
                body = TodoEdits.SetTag(TodoEdits.SetTag(body, "done", null), "from", null);
            }

            if (body != copied.Text)
            {
                lines = TodoEdits.SetText(lines, copied.Line, body);
            }
        }

        this.ApplyLines(lines, end, this.ColumnInLine());
    }
}
