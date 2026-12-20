namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

// The user actions both hosts offer, as pure line edits.
public static partial class TodoActions
{
    // The done character the file already uses most, so a list written with [X] keeps [X].
    public static char DoneChar(TodoDocument doc)
    {
        int upper = doc.AllTasks().Count(static t => t.Char == 'X');
        int lower = doc.AllTasks().Count(static t => t.Char == 'x');
        char done = upper > lower ? 'X' : 'x';

        // A header may give x another kind (status x reviewing active): then the first closed status closes.
        return TodoParser.StatusFor(doc.Statuses, done).Kind == TodoStatusKind.Closed
            ? done
            : doc.Statuses.FirstOrDefault(static s => s.Kind == TodoStatusKind.Closed)?.Char ?? done;
    }

    public static char NextStatusChar(TodoDocument doc, TodoTask task)
    {
        return task.Status.Kind switch
        {
            TodoStatusKind.Closed => ' ',
            TodoStatusKind.Open => '-',
            _ => DoneChar(doc),
        };
    }

    public const string DoneSection = "Done";

    // The section "set done = bottom" uses ("set done-section", default Done).
    public static string DoneSectionName(TodoDocument doc) => TodoSettings.Get(doc, TodoSettings.DoneSection).Trim();

    // The @done value for a task closed now, or null when the sheet does not stamp.
    public static string? DoneStamp(TodoDocument doc, DateTime now) => TodoSettings.MarkFor(doc) switch
    {
        "date" => now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        "datetime" => now.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture),
        _ => null,
    };

    public static List<string> SetStatus(TodoDocument doc, TodoTask task, char c, string who, DateTime now)
    {
        // [@] is read as doing for [x]it! files; a tool that changes a status writes [-].
        if (c == '@' && doc.Statuses.All(static s => s.Char != '@'))
        {
            c = '-';
        }

        TodoStatus target = TodoParser.StatusFor(doc.Statuses, c);
        bool closing = target.Kind == TodoStatusKind.Closed && !task.IsClosed;
        bool reopening = target.Kind != TodoStatusKind.Closed && task.IsClosed;
        List<string> lines = closing ? TodoPlanning.CloseTask(doc.Lines, task, c, who, now) : TodoEdits.SetStatus(doc.Lines, task.Line, c);

        // Closing stamps @done as the sheet or the app asks, and reopening takes it off again, so a tick and its undo leave
        // the line as it was. A recurring task is not done: it comes back with its next date.
        if (closing && DoneStamp(doc, now) is { } stamp && TodoPlanning.Tag(task, "every") == null)
        {
            lines = TodoEdits.SetText(lines, task.Line, TodoEdits.SetTag(task.Text, "done", stamp));
        }
        else if (reopening && TodoPlanning.Tag(task, "done") != null)
        {
            lines = TodoEdits.SetText(lines, task.Line, TodoEdits.SetTag(task.Text, "done", null));
        }

        // "set done = bottom": top-level tasks move to the Done section and back. A recurring task is reopened by
        // CloseTask with its next date, so it stays where it is.
        if (TodoSettings.Get(doc, TodoSettings.Done) == "bottom" && task.Parent == null && TodoPlanning.Tag(task, "every") == null)
        {
            if (closing)
            {
                return MoveToDone(lines, task.Line, now);
            }

            if (reopening)
            {
                return MoveBack(lines, task.Line);
            }
        }

        // A task moved to Done by hand ("Move N completed tasks to Done") goes back where it came from whatever done is set
        // to: its @from says where.
        if (reopening && task.Parent == null && TodoPlanning.Tag(task, "from") != null && IsDoneSection(task.Section, DoneSectionName(doc)))
        {
            return MoveBack(lines, task.Line);
        }

        return lines;
    }

    // Moves a closed task, with its subtasks and notes, to the top of a final "# Done" section, stamped with when it
    // was closed and the section it came from, so reopening can put it back.
    public static List<string> MoveToDone(IReadOnlyList<string> lines, int taskLine, DateTime now)
    {
        TodoDocument doc = TodoParser.Parse(string.Join("\n", lines));
        string doneName = DoneSectionName(doc);
        if (doc.LineInfo[taskLine].Task is not { } task || IsDoneSection(task.Section, doneName))
        {
            return [.. lines];
        }

        // The Done section and the archive count days from @done, so it is always written here: the time, unless the sheet wants the date.
        string text = TodoEdits.SetTag(task.Text, "done", now.ToString(TodoSettings.MarkFor(doc) == "date" ? "yyyy-MM-dd" : "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture));
        if (task.Section != null)
        {
            text = TodoEdits.SetTag(text, "from", task.Section.Name.Trim());
        }

        List<string> block = TodoEdits.SetText(lines, taskLine, text).GetRange(task.Line, task.End - task.Line);
        List<string> output = TodoEdits.RemoveBlock(lines, task.Line, task.End);

        TodoDocument after = TodoParser.Parse(string.Join("\n", output));
        TodoHeading? done = after.Sections.LastOrDefault(s => IsDoneSection(s, doneName));
        if (done != null)
        {
            output.InsertRange(done.Line + 1, block);
            return output;
        }

        while (output.Count > 0 && TodoParser.IsBlank(output[^1]))
        {
            output.RemoveAt(output.Count - 1);
        }

        output.AddRange([string.Empty, "# " + doneName, .. block, string.Empty]);
        return output;
    }

    // Takes a reopened task out of the Done section, back to the end of the section named by @from (recreated before
    // Done when it no longer exists), and drops the @done and @from stamps.
    public static List<string> MoveBack(IReadOnlyList<string> lines, int taskLine)
    {
        TodoDocument doc = TodoParser.Parse(string.Join("\n", lines));
        if (doc.LineInfo[taskLine].Task is not { } task)
        {
            return [.. lines];
        }

        string doneName = DoneSectionName(doc);
        string? from = TodoPlanning.Tag(task, "from");
        string text = TodoEdits.SetTag(TodoEdits.SetTag(task.Text, "done", null), "from", null);
        List<string> stripped = TodoEdits.SetText(lines, taskLine, text);
        if (!IsDoneSection(task.Section, doneName))
        {
            return stripped;
        }

        List<string> block = stripped.GetRange(task.Line, task.End - task.Line);
        List<string> output = TodoEdits.RemoveBlock(stripped, task.Line, task.End);
        TodoDocument after = TodoParser.Parse(string.Join("\n", output));
        TodoHeading? target = from == null ? null : after.Sections.FirstOrDefault(s => !IsDoneSection(s, doneName) && string.Equals(s.Name.Trim(), from, StringComparison.OrdinalIgnoreCase));
        if (target != null || from == null)
        {
            output.InsertRange(TodoEdits.SectionInsertPoint(after, target), block);
            return DropEmptyDoneSection(output);
        }

        TodoHeading? done = after.Sections.LastOrDefault(s => IsDoneSection(s, doneName));
        int at = done?.Line ?? output.Count;
        List<string> section = ["# " + from, .. block, string.Empty];
        output.InsertRange(at, section);
        return DropEmptyDoneSection(output);
    }

    // The closed top-level tasks outside the Done section, in file order; only those on the given lines when there are any.
    public static List<TodoTask> ClosedOutsideDone(TodoDocument doc, IReadOnlyCollection<int>? only = null)
    {
        // Anywhere under a Done heading counts as done, its subheadings ("## November") included.
        string doneName = DoneSectionName(doc);
        List<(int From, int To)> done = [];
        foreach (TodoHeading heading in doc.Sections.Where(s => IsDoneSection(s, doneName)))
        {
            TodoHeading? next = doc.Sections.FirstOrDefault(s => s.Line > heading.Line && s.Level <= heading.Level);
            done.Add((heading.Line, next?.Line ?? doc.Lines.Count));
        }

        return [.. doc.Tasks.Where(t => t.IsClosed && !done.Exists(d => t.Line > d.From && t.Line < d.To) && (only == null || only.Contains(t.Line)))];
    }

    // Moves those tasks, with their subtasks and notes, to the top of the Done section (created at the end when missing),
    // keeping their order. Each keeps the @done it has, or gets now, and @from names the section it left, as a single
    // close with "set done = bottom" writes them, so reopening puts it back.
    public static (List<string> Lines, int Count) MoveClosedToDone(TodoDocument doc, DateTime now, IReadOnlyCollection<int>? only = null)
    {
        List<TodoTask> closed = ClosedOutsideDone(doc, only);
        if (closed.Count == 0)
        {
            return ([.. doc.Lines], 0);
        }

        string stamp = now.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);
        List<string> moved = [];
        foreach (TodoTask task in closed)
        {
            string text = TodoPlanning.Tag(task, "done") == null ? TodoEdits.SetTag(task.Text, "done", stamp) : task.Text;
            if (task.Section != null && TodoPlanning.Tag(task, "from") == null)
            {
                text = TodoEdits.SetTag(text, "from", task.Section.Name.Trim());
            }

            moved.Add(text == task.Text ? doc.Lines[task.Line] : TodoEdits.WithText(doc.Lines[task.Line], text));
            for (int i = task.Line + 1; i < task.End; i++)
            {
                moved.Add(doc.Lines[i]);
            }
        }

        // In one list, bottom up, so the lines of the tasks still to remove do not move; as RemoveBlock, no two blank lines
        // are left where a block was.
        List<string> output = [.. doc.Lines];
        for (int i = closed.Count - 1; i >= 0; i--)
        {
            int start = closed[i].Line;
            output.RemoveRange(start, closed[i].End - start);
            if (start > 0 && start < output.Count && TodoParser.IsBlank(output[start - 1]) && TodoParser.IsBlank(output[start]))
            {
                output.RemoveAt(start);
            }
        }

        string doneName = DoneSectionName(doc);
        TodoDocument after = TodoParser.Parse(string.Join("\n", output));
        if (after.Sections.LastOrDefault(s => IsDoneSection(s, doneName)) is { } done)
        {
            output.InsertRange(done.Line + 1, moved);
            return (output, closed.Count);
        }

        while (output.Count > 0 && TodoParser.IsBlank(output[^1]))
        {
            output.RemoveAt(output.Count - 1);
        }

        if (output.Count > 0)
        {
            output.Add(string.Empty);
        }

        output.AddRange(["# " + doneName, .. moved, string.Empty]);
        return (output, closed.Count);
    }

    private static bool IsDoneSection(TodoHeading? section, string name) =>
        section != null && string.Equals(section.Name.Trim(), name, StringComparison.OrdinalIgnoreCase);

    public static List<string> CycleStatus(TodoDocument doc, TodoTask task, string who, DateTime now)
    {
        return SetStatus(doc, task, NextStatusChar(doc, task), who, now);
    }

    // Takes tasks off the sheet for good, each with its subtasks, notes and description; dropping keeps the line instead.
    // A task inside another one being deleted goes with it.
    public static List<string> DeleteTasks(TodoDocument doc, IEnumerable<int> lines)
    {
        HashSet<int> wanted = [.. lines];
        List<TodoTask> tasks = [.. TodoEdits.AllTasks(doc).Where(t => wanted.Contains(t.Line))];
        List<string> output = [.. doc.Lines];
        foreach (TodoTask task in tasks.Where(t => !tasks.Any(o => o.Line < t.Line && t.Line < o.End)).OrderByDescending(static t => t.Line))
        {
            output = TodoEdits.RemoveBlock(output, task.Line, task.End);
        }

        return output;
    }

    // A new, empty section at the end of the sheet. Null when the name is empty or a section of that name exists.
    public static List<string>? AddSection(TodoDocument doc, string name)
    {
        string title = name.Trim().TrimStart('#').Trim();
        if (title.Length == 0 || doc.Sections.Any(s => string.Equals(s.Name.Trim(), title, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        List<string> lines = [.. doc.Lines];
        while (lines.Count > 0 && TodoParser.IsBlank(lines[^1]))
        {
            lines.RemoveAt(lines.Count - 1);
        }

        if (lines.Count > 0)
        {
            lines.Add(string.Empty);
        }

        lines.AddRange(["# " + title, string.Empty]);
        return lines;
    }

    public static List<string> ToggleDone(TodoDocument doc, TodoTask task, string who, DateTime now)
    {
        return SetStatus(doc, task, task.IsClosed ? ' ' : DoneChar(doc), who, now);
    }

    public static List<string> ToggleDay(TodoDocument doc, TodoTask task, DateTime now)
    {
        string today = TodoPlanning.Today(now);
        string text = TodoEdits.SetTag(task.Text, "day", TodoPlanning.DayOf(TodoPlanning.Tag(task, "day")) == today ? null : today);
        return TodoEdits.SetText(doc.Lines, task.Line, text);
    }

    [GeneratedRegex(@"^(\d{4}-\d{2}-\d{2})[T ](\d{1,2}):(\d{2})$")]
    private static partial Regex RemindAtRegex();

    [GeneratedRegex(@"^(\d{1,2}):(\d{2})$")]
    private static partial Regex RemindTimeRegex();

    // @remind=2026-12-14T09:30, or @remind=09:30 on the due day (today when there is none).
    public static DateTime? ReminderTime(TodoTask task, DateTime now)
    {
        string? value = TodoPlanning.Tag(task, "remind");
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        Match m = RemindAtRegex().Match(value);
        string? day = m.Success ? m.Groups[1].Value : null;
        if (!m.Success)
        {
            m = RemindTimeRegex().Match(value);
            if (!m.Success)
            {
                return null;
            }

            day = TodoPlanning.ParseIso(task.Due) != null ? task.Due : TodoPlanning.Today(now);
        }

        int hour = int.Parse(m.Groups[m.Groups.Count - 2].Value, CultureInfo.InvariantCulture);
        int minute = int.Parse(m.Groups[m.Groups.Count - 1].Value, CultureInfo.InvariantCulture);
        DateOnly? date = TodoPlanning.ParseIso(day);
        return date == null || hour > 23 || minute > 59 ? null : date.Value.ToDateTime(new TimeOnly(hour, minute));
    }

    // Adds a task at the end of the section whose heading is on sectionLine (the one being looked at), or, with no such
    // heading, to the default section (TodoOutline.DefaultAddSection: the inbox when the sheet has or sets one, else its
    // first section other than Done), or to the top of a sheet without sections. The CLI keeps to the spec's inbox.
    public static List<string> QuickAdd(TodoDocument doc, string text, DateTime now, int? sectionLine = null)
    {
        string body = (TodoSettings.IsOn(doc, TodoSettings.TypedDates) ? TodoPlanning.WithTypedDate(text.Trim(), now) : null) ?? text.Trim();
        if (sectionLine is int line && doc.Sections.FirstOrDefault(s => s.Line == line) is { } section)
        {
            return TodoEdits.Insert(doc.Lines, OwnInsertPoint(doc, section, TodoOutline.Build(doc)), "[ ] " + body);
        }

        if (sectionLine is int titleLine && TodoOutline.Build(doc) is var outline && outline.Exists(e => e.Line == titleLine))
        {
            return TodoEdits.Insert(doc.Lines, TitleInsertPoint(doc, outline, titleLine), "[ ] " + body);
        }

        // No section picked: where the phone's capture line adds too, so a sheet gets no inbox heading by surprise.
        return AddToSection(doc, TodoOutline.DefaultAddSection(doc, TodoOutline.Build(doc)), body, titles: true).Lines;
    }

    // A line typed on the phone's capture line, to a section by name: a heading or a plain title line, the inbox when
    // null. A name the sheet does not have becomes a new heading at its end. Line is the new task's index.
    public static (List<string> Lines, int Line) AddTo(TodoDocument doc, string? sectionName, string text, DateTime now)
    {
        string body = (TodoSettings.IsOn(doc, TodoSettings.TypedDates) ? TodoPlanning.WithTypedDate(text.Trim(), now) : null) ?? text.Trim();
        return AddToSection(doc, sectionName, body, titles: true);
    }

    // A heading's own tasks, as the outline shows them: before the next entry, a subheading or a plain title line under it,
    // so the line lands in the section picked and not in the one that follows it.
    private static int OwnInsertPoint(TodoDocument doc, TodoHeading section, List<TodoOutlineEntry> outline) =>
        outline.Exists(e => e.Line == section.Line) ? TitleInsertPoint(doc, outline, section.Line) : TodoEdits.SectionInsertPoint(doc, section);

    // A plain title line ("Groceries" over its tasks, no #): after its last line, before the blank that ends it.
    private static int TitleInsertPoint(TodoDocument doc, List<TodoOutlineEntry> outline, int titleLine)
    {
        int index = outline.FindIndex(e => e.Line == titleLine);
        int end = index >= 0 && index + 1 < outline.Count ? outline[index + 1].Line : doc.Lines.Count;
        while (end > titleLine + 1 && TodoParser.IsBlank(doc.Lines[end - 1]))
        {
            end--;
        }

        return end;
    }

    // A null name is the inbox heading; a file with no heading at all takes it at the top. Line is the new task's index.
    // Titles: the editor's own quick add also counts plain title lines as sections, as its side panel shows them; the
    // CLI and agents keep to headings, as the spec says.
    public static (List<string> Lines, int Line) AddToSection(TodoDocument doc, string? sectionName, string body, bool titles = false)
    {
        bool inbox = sectionName == null;
        string name = (sectionName ?? TodoSettings.Get(doc, TodoSettings.Inbox)).Trim();
        TodoHeading? section = doc.Sections.FirstOrDefault(s => string.Equals(s.Name.Trim(), name, StringComparison.OrdinalIgnoreCase));
        List<TodoOutlineEntry> outline = titles ? TodoOutline.Build(doc) : [];

        // With titles, the first section of that name in the sheet's order, heading or plain title line, as the side panel,
        // the tray box and the phone's default all pick it.
        if (titles && outline.Find(e => string.Equals(e.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)) is { } first)
        {
            int point = doc.Sections.FirstOrDefault(s => s.Line == first.Line) is { } heading ? OwnInsertPoint(doc, heading, outline) : TitleInsertPoint(doc, outline, first.Line);
            return (TodoEdits.Insert(doc.Lines, point, "[ ] " + body), point);
        }

        if (section != null || (inbox && (titles ? outline.Count == 0 : doc.Sections.Count == 0)))
        {
            int point = titles && section != null ? OwnInsertPoint(doc, section, outline) : TodoEdits.SectionInsertPoint(doc, section);
            return (TodoEdits.Insert(doc.Lines, point, "[ ] " + body), point);
        }

        List<string> lines = [.. doc.Lines];
        while (lines.Count > 0 && TodoParser.IsBlank(lines[^1]))
        {
            lines.RemoveAt(lines.Count - 1);
        }

        if (lines.Count > 0)
        {
            lines.Add(string.Empty);
        }

        lines.Add("# " + name);
        int line = lines.Count;
        lines.AddRange(["[ ] " + body, string.Empty]);
        return (lines, line);
    }

    // Lines moved in from another sheet (a task with its subtasks, or whole lines): to the inbox, as quick add puts a task
    // there, their common indent taken off so the block lands at the top level. Line is the block's first line.
    // Nothing but blank lines moves nothing: no inbox heading is made for them.
    public static (List<string> Lines, int Line) ReceiveBlock(TodoDocument doc, IReadOnlyList<string> block)
    {
        if (block.All(TodoParser.IsBlank))
        {
            return ([.. doc.Lines], -1);
        }

        (List<string> lines, int line) = AddToSection(doc, null, string.Empty, titles: true);
        lines.RemoveAt(line);

        // By width, as nesting is read: a tab is 4 columns, so "  [ ] Parent" over "\t[ ] Child" keeps the child inside.
        int common = block.Where(static l => !TodoParser.IsBlank(l)).Min(static l => TodoParser.IndentOf(l).Width);
        lines.InsertRange(line, block.Select(l => TodoParser.IsBlank(l) ? string.Empty : Outdent(l, common)));
        return (lines, line);
    }

    // Takes a width of leading indent off a line; a tab that reaches past it leaves the rest as spaces.
    private static string Outdent(string line, int width)
    {
        int removed = 0;
        int i = 0;
        while (i < line.Length && removed < width && line[i] is ' ' or '\t')
        {
            removed += line[i] == '\t' ? 4 : 1;
            i++;
        }

        return new string(' ', Math.Max(0, removed - width)) + line[i..];
    }

    // With done = bottom, an emptied Done section loses its heading and the blank line directly before it.
    public static List<string> DropEmptyDoneSection(IReadOnlyList<string> lines)
    {
        TodoDocument doc = TodoParser.Parse(string.Join("\n", lines));
        List<string> output = [.. lines];
        if (TodoSettings.Get(doc, TodoSettings.Done) != "bottom")
        {
            return output;
        }

        string doneName = DoneSectionName(doc);
        TodoHeading? done = doc.Sections.LastOrDefault(s => IsDoneSection(s, doneName));
        if (done == null)
        {
            return output;
        }

        TodoHeading? following = doc.Sections.FirstOrDefault(s => s.Line > done.Line && s.Level <= done.Level);
        int stop = following?.Line ?? lines.Count;
        for (int i = done.Line + 1; i < stop; i++)
        {
            if (!TodoParser.IsBlank(lines[i]))
            {
                return output;
            }
        }

        output.RemoveAt(done.Line);
        if (done.Line > 0 && TodoParser.IsBlank(output[done.Line - 1]))
        {
            output.RemoveAt(done.Line - 1);
        }

        return output;
    }
}
