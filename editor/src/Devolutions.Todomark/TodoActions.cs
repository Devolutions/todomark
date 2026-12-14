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
        return upper > lower ? 'X' : 'x';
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

        string text = TodoEdits.SetTag(task.Text, "done", now.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture));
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

    private static bool IsDoneSection(TodoHeading? section, string name) =>
        section != null && string.Equals(section.Name.Trim(), name, StringComparison.OrdinalIgnoreCase);

    public static List<string> CycleStatus(TodoDocument doc, TodoTask task, string who, DateTime now)
    {
        return SetStatus(doc, task, NextStatusChar(doc, task), who, now);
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

    // Adds a task to the inbox section ("set inbox", default Inbox; created at the end when missing), or to the top.
    public static List<string> QuickAdd(TodoDocument doc, string text, DateTime now)
    {
        string body = (TodoSettings.IsOn(doc, TodoSettings.TypedDates) ? TodoPlanning.WithTypedDate(text.Trim(), now) : null) ?? text.Trim();
        return AddToSection(doc, null, body).Lines;
    }

    // A null name is the inbox heading; a file with no heading at all takes it at the top. Line is the new task's index.
    public static (List<string> Lines, int Line) AddToSection(TodoDocument doc, string? sectionName, string body)
    {
        bool inbox = sectionName == null;
        string name = (sectionName ?? TodoSettings.Get(doc, TodoSettings.Inbox)).Trim();
        TodoHeading? section = doc.Sections.FirstOrDefault(s => string.Equals(s.Name.Trim(), name, StringComparison.OrdinalIgnoreCase));
        if (section != null || (inbox && doc.Sections.Count == 0))
        {
            int point = TodoEdits.SectionInsertPoint(doc, section);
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
