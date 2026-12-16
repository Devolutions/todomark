namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Linq;

// Each edit returns a new lines list and rewrites only the lines it touches, so the file round-trips byte for byte.
public static class TodoEdits
{
    public static List<string> SetStatus(IReadOnlyList<string> lines, int index, char c)
    {
        List<string> output = [.. lines];
        string line = output[index];
        (int _, int length) = TodoParser.IndentOf(line);
        output[index] = line[..length] + "[" + c + "]" + line[(length + 3)..];
        return output;
    }

    public static List<string> SetText(IReadOnlyList<string> lines, int index, string text)
    {
        List<string> output = [.. lines];
        output[index] = WithText(output[index], text);
        return output;
    }

    // One task line with new text after its box.
    public static string WithText(string line, string text)
    {
        (int _, int length) = TodoParser.IndentOf(line);
        return line[..(length + 3)] + (text.Length > 0 ? " " + text : string.Empty);
    }

    public static List<string> Insert(IReadOnlyList<string> lines, int index, params string[] newLines)
    {
        List<string> output = [.. lines];
        output.InsertRange(index, newLines);
        return output;
    }

    public static List<string> RemoveBlock(IReadOnlyList<string> lines, int start, int end)
    {
        List<string> output = [.. lines];
        output.RemoveRange(start, end - start);

        // Avoid leaving two blank lines where the block was.
        if (start > 0 && start < output.Count && TodoParser.IsBlank(output[start - 1]) && TodoParser.IsBlank(output[start]))
        {
            output.RemoveAt(start);
        }

        return output;
    }

    // Moves lines [start, end) before line `target`, in the original numbering.
    public static List<string> MoveBlock(IReadOnlyList<string> lines, int start, int end, int target)
    {
        List<string> output = [.. lines];
        if (target >= start && target <= end)
        {
            return output;
        }

        List<string> block = output.GetRange(start, end - start);
        output.RemoveRange(start, end - start);
        output.InsertRange(target > start ? target - block.Count : target, block);
        return output;
    }

    public static List<string> AddNote(IReadOnlyList<string> lines, TodoTask task, string who, string text, string today)
    {
        return Insert(lines, task.End, new string(' ', task.Indent + 4) + "> " + today + " " + who + ": " + text);
    }

    // Index after the last line of a section (or of the part before the first heading), before trailing blank lines.
    public static int SectionInsertPoint(TodoDocument doc, TodoHeading? section)
    {
        int start = section != null ? section.Line + 1 : doc.Header.End;
        int stop = doc.Lines.Count;
        if (section != null)
        {
            TodoHeading? following = doc.Sections.FirstOrDefault(s => s.Line > section.Line && s.Level <= section.Level);
            if (following != null)
            {
                stop = following.Line;
            }
        }
        else if (doc.Sections.Count > 0)
        {
            stop = doc.Sections[0].Line;
        }

        int point = start;
        for (int i = start; i < stop; i++)
        {
            if (!TodoParser.IsBlank(doc.Lines[i]))
            {
                point = i + 1;
            }
        }

        return point;
    }

    public static List<string> AddTask(TodoDocument doc, TodoHeading? section, string text)
    {
        return Insert(doc.Lines, SectionInsertPoint(doc, section), "[ ] " + text);
    }

    // Removes every marker of a type the predicate selects, then tidies the spaces.
    public static string RemoveMarkers(string text, System.Func<TodoMarker, bool> predicate)
    {
        string output = text;
        foreach (TodoMarker marker in TodoParser.ParseMarkers(text).Where(predicate).Reverse())
        {
            output = output[..marker.Start] + output[marker.End..];
        }

        return TodoParser.MultiSpaceRegex().Replace(output, " ").Trim();
    }

    // Takes one marker out with the one space that set it apart, and touches nothing else on the line: spaces inside
    // literal text or a quoted value stay as written.
    public static string CutMarker(string text, TodoMarker marker)
    {
        int start = marker.Start;
        int end = marker.End;
        if (start > 0 && text[start - 1] == ' ')
        {
            start--;
        }
        else if (end < text.Length && text[end] == ' ')
        {
            end++;
        }

        return text[..start] + text[end..];
    }

    public static string SetTag(string text, string name, string? value)
    {
        string output = RemoveMarkers(text, m => m.Type == TodoMarkerType.Tag && string.Equals(m.Name, name, System.StringComparison.OrdinalIgnoreCase));
        if (value != null)
        {
            // A value with spaces is quoted: @from="Next week".
            string written = value.Any(char.IsWhiteSpace) ? "\"" + value + "\"" : value;
            output = (output.Length > 0 ? output + " " : string.Empty) + "@" + name + "=" + written;
        }

        return output;
    }

    // Writes -> yyyy-mm-dd; a due that only exists as an @due tag is updated there, in its own form.
    public static string SetDue(string text, string due)
    {
        string date = due.Replace('/', '-');
        List<TodoMarker> markers = TodoParser.ParseMarkers(text);
        TodoMarker? existing = markers.FirstOrDefault(static m => m.Type == TodoMarkerType.Due);
        if (existing != null)
        {
            return text[..existing.Start] + "-> " + date + text[existing.End..];
        }

        TodoMarker? twin = markers.FirstOrDefault(static m => m.Type == TodoMarkerType.Tag && string.Equals(m.Name, "due", System.StringComparison.OrdinalIgnoreCase) && TodoParser.IsDueValue(m.Value));
        if (twin != null)
        {
            return text[..twin.Start] + "@due=" + date + text[twin.End..];
        }

        return (text.Length > 0 ? text + " " : string.Empty) + "-> " + date;
    }

    // Level 0 removes it. The ! form is kept and changed in place; a lone ! appended at the end would read as
    // punctuation, so a new level 1 is written @priority=1.
    public static string SetPriority(string text, int level)
    {
        List<TodoMarker> markers = TodoParser.ParseMarkers(text);
        TodoMarker? existing = markers.FirstOrDefault(static m => m.Type == TodoMarkerType.Priority)
            ?? markers.FirstOrDefault(static m => m.Type == TodoMarkerType.Tag && string.Equals(m.Name, "priority", System.StringComparison.OrdinalIgnoreCase) && m.Value is "1" or "2" or "3");
        if (existing != null)
        {
            string written = level == 0 ? string.Empty : existing.Type == TodoMarkerType.Priority ? new string('!', level) : "@priority=" + level;
            string output = text[..existing.Start] + written + text[existing.End..];
            if (level == 0 || (written == "!" && output.TrimEnd().EndsWith(" !", System.StringComparison.Ordinal)))
            {
                output = TodoParser.MultiSpaceRegex().Replace(text[..existing.Start] + text[existing.End..], " ").Trim();
                return level == 0 ? output : SetPriority(output, level);
            }

            return output;
        }

        if (level == 0)
        {
            return text;
        }

        string marker = level == 1 ? "@priority=1" : new string('!', level);
        return (text.Length > 0 ? text + " " : string.Empty) + marker;
    }

    public static string SetCategory(string text, string? name)
    {
        string output = RemoveMarkers(text, static m => m.Type == TodoMarkerType.Category);
        return name == null ? output : (output.Length > 0 ? output + " " : string.Empty) + "@@" + name;
    }

    // Drag and drop: the task's whole block lands before the task under the pointer (or after its block with after =
    // true), taking that task's indent; dropped on a heading it goes first in that section. Returns the new first line.
    public static (List<string> Lines, int Line) DropBlock(TodoDocument doc, TodoTask task, int targetLine, bool after)
    {
        List<string> lines = [.. doc.Lines];
        if (targetLine >= task.Line && targetLine < task.End)
        {
            return (lines, task.Line);
        }

        int insert;
        int indent;
        TodoTask? target = AllTasks(doc).Where(t => t.Line <= targetLine && targetLine < Math.Max(t.End, t.Line + 1)).OrderByDescending(static t => t.Line).FirstOrDefault();
        if (target != null && targetLine == target.Line)
        {
            insert = after ? target.End : target.Line;
            indent = target.Indent;
        }
        else if (target != null)
        {
            // On a note or description line: after that task's block, beside it.
            insert = target.End;
            indent = target.Indent;
        }
        else if (targetLine < doc.LineInfo.Count && doc.LineInfo[targetLine].Kind == TodoLineKind.Heading)
        {
            insert = targetLine + 1;
            indent = 0;
        }
        else
        {
            insert = Math.Min(targetLine + (after ? 1 : 0), lines.Count);
            indent = 0;
        }

        // Dropped where it already is: nothing to do, unless the indent changes (beside a subtask, for example).
        int delta = indent - task.Indent;
        if ((insert > task.Line && insert < task.End) || ((insert == task.Line || insert == task.End) && delta == 0))
        {
            return (lines, task.Line);
        }

        List<string> block = lines.GetRange(task.Line, task.End - task.Line)
            .Select(l => delta >= 0 ? new string(' ', delta) + l : l[Math.Min(-delta, l.Length - l.TrimStart().Length)..])
            .ToList();
        lines.RemoveRange(task.Line, block.Count);
        int at = insert > task.Line ? insert - block.Count : insert;
        lines.InsertRange(at, block);
        return (lines, at);
    }

    // Moves whole lines (a heading, or a selection of lines) before or after a target line, as they are. A drop inside a
    // task's block lands after that task, so a task never loses its notes or subtasks to the lines dropped between them.
    // Lines taken from inside a task can still be reordered within it.
    public static (List<string> Lines, int Line) DropLines(TodoDocument doc, int from, int to, int targetLine, bool after)
    {
        List<string> lines = [.. doc.Lines];
        to = Math.Min(to, lines.Count);
        if (from < 0 || from >= to)
        {
            return (lines, from);
        }

        int insert = Math.Min(targetLine + (after ? 1 : 0), lines.Count);
        if (AllTasks(doc).Where(t => t.Line < insert && insert < t.End && (t.Line < from || t.Line >= to) && !(t.Line < from && to <= t.End))
            .OrderBy(static t => t.Line).FirstOrDefault() is { } owner)
        {
            insert = owner.End;
        }

        if (insert >= from && insert <= to)
        {
            return (lines, from);
        }

        List<string> block = lines.GetRange(from, to - from);
        lines.RemoveRange(from, block.Count);
        int at = insert > from ? insert - block.Count : insert;
        lines.InsertRange(at, block);
        return (lines, at);
    }

    // The tasks a selection of lines [from, to) touches, each with its subtasks and notes: a task whose subtasks are
    // also picked carries them, and a selection inside a task's notes picks that task.
    public static List<TodoTask> TasksIn(TodoDocument doc, int from, int to)
    {
        List<TodoTask> all = AllTasks(doc).ToList();
        List<TodoTask> picked = all.Where(t => t.Line >= from && t.Line < Math.Max(to, from + 1)).ToList();
        if (picked.Count == 0 && all.Where(t => t.Line < from && from < t.End).OrderByDescending(static t => t.Line).FirstOrDefault() is { } owner)
        {
            picked.Add(owner);
        }

        return picked.Where(t => !picked.Any(o => o != t && o.Line < t.Line && t.End <= o.End)).ToList();
    }

    // Moves the tasks a selection touches to the top of a section, just under its heading (after the blank line that
    // may follow it), or to a new "# name" section added at the end, before the Done section. Each task keeps its
    // subtasks and notes; a subtask moved alone becomes a task of that section. Returns the line of the first moved task.
    public static (List<string> Lines, int Line) MoveToSection(TodoDocument doc, int from, int to, int? sectionLine, string? newSection)
    {
        List<string> lines = [.. doc.Lines];
        List<TodoTask> picked = TasksIn(doc, from, to);
        List<TodoOutlineEntry> outline = TodoOutline.Build(doc);
        TodoOutlineEntry? target = sectionLine is int s ? outline.FirstOrDefault(e => e.Line == s) : null;
        string name = newSection?.Trim() ?? string.Empty;
        if (picked.Count == 0 || (target == null && name.Length == 0))
        {
            return (lines, from);
        }

        // The block to insert, each task shifted left by its own indent so it lands at the section's top level.
        List<string> block = [];
        foreach (TodoTask task in picked)
        {
            int cut = TodoParser.IndentOf(lines[task.Line]).Length;
            for (int i = task.Line; i < task.End; i++)
            {
                string line = lines[i];
                int strip = Math.Min(cut, line.Length - line.TrimStart().Length);
                block.Add(line[strip..]);
            }
        }

        int RemovedBefore(int line) => picked.Where(t => t.End <= line).Sum(static t => t.End - t.Line);
        foreach (TodoTask task in picked.OrderByDescending(static t => t.Line))
        {
            lines.RemoveRange(task.Line, task.End - task.Line);
        }

        int at;
        if (target != null)
        {
            int nextEntry = outline.SkipWhile(e => e != target).Skip(1).FirstOrDefault(e => e.Level <= target.Level)?.Line ?? doc.Lines.Count;
            int heading = target.Line - RemovedBefore(target.Line);
            int end = nextEntry - RemovedBefore(nextEntry);
            at = heading + 1;
            while (at < end && TodoParser.IsBlank(lines[at]))
            {
                at++;
            }

            // An empty section: right under the heading.
            if (at == end)
            {
                at = heading + 1;
            }

            lines.InsertRange(at, block);
            return (lines, at);
        }

        string doneName = TodoActions.DoneSectionName(doc);
        TodoHeading? done = doc.Sections.LastOrDefault(h => string.Equals(h.Name.Trim(), doneName, StringComparison.OrdinalIgnoreCase));
        if (done != null)
        {
            at = done.Line - RemovedBefore(done.Line);
            lines.InsertRange(at, ["# " + name, .. block, string.Empty]);
            return (lines, at + 1);
        }

        while (lines.Count > 0 && TodoParser.IsBlank(lines[^1]))
        {
            lines.RemoveAt(lines.Count - 1);
        }

        if (lines.Count > 0)
        {
            lines.Add(string.Empty);
        }

        at = lines.Count + 1;
        lines.AddRange(["# " + name, .. block]);
        return (lines, at);
    }

    // The lines [start, end) of the outline entry at a line: its heading or title down to the next entry of the same or a
    // higher level, so sub-sections travel with it. The trailing blank lines stay out.
    public static (int Start, int End)? SectionSpan(TodoDocument doc, List<TodoOutlineEntry> outline, int line)
    {
        int at = outline.FindIndex(e => e.Line == line);
        if (at < 0)
        {
            return null;
        }

        int end = outline.Skip(at + 1).FirstOrDefault(e => e.Level <= outline[at].Level)?.Line ?? doc.Lines.Count;
        while (end > line + 1 && TodoParser.IsBlank(doc.Lines[end - 1]))
        {
            end--;
        }

        return (line, end);
    }

    // Moves a whole section, sub-sections included, before another outline entry, or to the end of the file when
    // beforeLine is null. Every other line stays, in order; the seams on both sides get exactly one blank line, and
    // what sits above the first section (the header, loose tasks) never moves. Returns the moved heading's new line.
    public static (List<string> Lines, int Line) MoveSection(TodoDocument doc, int sectionLine, int? beforeLine)
    {
        List<string> lines = [.. doc.Lines];
        List<TodoOutlineEntry> outline = TodoOutline.Build(doc);
        if (SectionSpan(doc, outline, sectionLine) is not (int start, int end)
            || (beforeLine is int b && (b == sectionLine || outline.All(e => e.Line != b) || (b > start && b < end))))
        {
            return (lines, sectionLine);
        }

        // Already there: dropped right before the entry that follows it, or at the end while being last.
        int nextEntry = outline.FirstOrDefault(e => e.Line >= end)?.Line ?? -1;
        if (beforeLine == (nextEntry < 0 ? null : nextEntry))
        {
            return (lines, sectionLine);
        }

        bool endedWithBlank = lines.Count > 0 && TodoParser.IsBlank(lines[^1]);
        List<string> block = lines.GetRange(start, end - start);

        // Each kept line remembers where it came from, so the drop target is found by identity, not by arithmetic.
        List<(string Text, int From)> rest = lines.Select(static (t, i) => (t, i)).Where(l => l.i < start || l.i >= end).ToList();
        int seam = rest.FindIndex(l => l.From >= end);
        seam = seam < 0 ? rest.Count : seam;
        TrimBlanksAround(rest, ref seam);

        // A section that sat right under the line before it (often the header) leaves the next one there the same way.
        bool glued = start > 0 && !TodoParser.IsBlank(doc.Lines[start - 1]);
        if (!glued && seam > 0 && seam < rest.Count)
        {
            rest.Insert(seam, (string.Empty, -1));
        }

        int at = beforeLine is int before ? rest.FindIndex(l => l.From == before) : rest.Count;
        TrimBlanksAround(rest, ref at);
        List<(string, int)> insert = [.. block.Select(static t => (t, -1))];
        int heading = at;

        // Dropped where the target sat right under the line before it (often the header): it lands there the same way.
        bool targetGlued = beforeLine is int t && t > 0 && !TodoParser.IsBlank(doc.Lines[t - 1]);
        if (at > 0 && !targetGlued)
        {
            insert.Insert(0, (string.Empty, -1));
            heading++;
        }

        if (at < rest.Count)
        {
            insert.Add((string.Empty, -1));
        }

        rest.InsertRange(at, insert);
        return (EndLikeBefore([.. rest.Select(static l => l.Text)], endedWithBlank), heading);
    }

    // Drops the blank lines on both sides of a position, keeping it on the same neighbours.
    private static void TrimBlanksAround(List<(string Text, int From)> lines, ref int at)
    {
        while (at < lines.Count && TodoParser.IsBlank(lines[at].Text))
        {
            lines.RemoveAt(at);
        }

        while (at > 0 && TodoParser.IsBlank(lines[at - 1].Text))
        {
            lines.RemoveAt(--at);
        }
    }

    // The file keeps its final newline, or the lack of one.
    private static List<string> EndLikeBefore(List<string> lines, bool endedWithBlank)
    {
        while (lines.Count > 1 && TodoParser.IsBlank(lines[^1]) && TodoParser.IsBlank(lines[^2]))
        {
            lines.RemoveAt(lines.Count - 1);
        }

        if (endedWithBlank && (lines.Count == 0 || !TodoParser.IsBlank(lines[^1])))
        {
            lines.Add(string.Empty);
        }
        else if (!endedWithBlank && lines.Count > 0 && TodoParser.IsBlank(lines[^1]))
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }

    // Every task, subtasks included, in line order: doc.Tasks holds the top-level ones only.
    public static IEnumerable<TodoTask> AllTasks(TodoDocument doc)
    {
        Stack<TodoTask> pending = new(doc.Tasks.Reverse());
        while (pending.Count > 0)
        {
            TodoTask task = pending.Pop();
            yield return task;
            for (int i = task.Children.Count - 1; i >= 0; i--)
            {
                pending.Push(task.Children[i]);
            }
        }
    }
}