namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

// A task on a day of the calendar: At is null in the "any time" lane; Minutes is its estimate, an hour when it has none.
public sealed record TodoCalendarItem(TodoTask Task, DateOnly Day, TimeOnly? At, int Minutes);

// The calendar view's reading of a sheet and its three edits: the day (-> date), the time (@at) and the estimate (~2h).
public static class TodoCalendar
{
    public const int DefaultMinutes = 60;

    // The day an open task sits on: its due date (the last day of a week, month or year), else its scheduled day.
    public static DateOnly? DayOf(TodoTask task, bool weekStartsSunday = false) =>
        TodoPlanning.DueEnd(task.Due, weekStartsSunday) ?? TodoPlanning.ScheduledDate(task);

    // Only a task with an exact day holds a time: "-> 2027-W02 @at=09:00" has no day to put it on.
    public static TimeOnly? TimeOf(TodoTask task) => TodoPlanning.AtDateTime(task) is { } at ? TimeOnly.FromDateTime(at) : null;

    public static DateOnly WeekStart(DateOnly day, bool weekStartsSunday = false)
    {
        int back = weekStartsSunday ? (int)day.DayOfWeek : ((int)day.DayOfWeek + 6) % 7;
        return day.AddDays(-back);
    }

    // The first day of the six-week grid that shows a month.
    public static DateOnly MonthGridStart(DateOnly anyDayOfMonth, bool weekStartsSunday = false) =>
        WeekStart(new DateOnly(anyDayOfMonth.Year, anyDayOfMonth.Month, 1), weekStartsSunday);

    // Open tasks with a day in [from, to], any-time ones first, then by time, then in file order.
    public static List<TodoCalendarItem> Between(TodoDocument doc, DateOnly from, DateOnly to)
    {
        bool sunday = TodoPlanning.WeekStartsSunday(doc);
        List<TodoCalendarItem> items = [];
        foreach (TodoTask task in TodoEdits.AllTasks(doc))
        {
            if (!task.IsClosed && DayOf(task, sunday) is { } day && day >= from && day <= to)
            {
                items.Add(new TodoCalendarItem(task, day, TimeOf(task), task.Estimate > 0 ? task.Estimate : DefaultMinutes));
            }
        }

        return [.. items.OrderBy(static i => i.Day).ThenBy(static i => i.At == null ? 0 : 1).ThenBy(static i => i.At).ThenBy(static i => i.Task.Line)];
    }

    // Open tasks with no day, under their section in file order ("" before the first heading). The query is the
    // search box's own syntax (words, #me, @@work, !!).
    public static List<(string Section, List<TodoTask> Tasks)> Undated(TodoDocument doc, string query, DateTime now)
    {
        bool sunday = TodoPlanning.WeekStartsSunday(doc);
        Func<TodoTask, bool>? matches = query.Trim().Length > 0 ? TodoViews.CompileQuery(query, now, sunday) : null;
        List<(string Section, List<TodoTask> Tasks)> groups = [];
        foreach (TodoTask task in TodoEdits.AllTasks(doc))
        {
            if (task.IsClosed || DayOf(task, sunday) != null || (matches != null && !matches(task)))
            {
                continue;
            }

            string section = task.Section?.Name ?? string.Empty;
            int at = groups.FindIndex(g => g.Section == section);
            if (at < 0)
            {
                groups.Add((section, []));
                at = groups.Count - 1;
            }

            groups[at].Tasks.Add(task);
        }

        return groups;
    }

    // Sets or clears the day and the time. The day goes in the due date and replaces @scheduled, so Planned and the
    // calendar agree; no day clears the time too.
    public static List<string> Schedule(TodoDocument doc, TodoTask task, DateOnly? day, TimeOnly? at)
    {
        string text = task.Text;
        if (day is { } d)
        {
            text = TodoEdits.SetDue(text, TodoPlanning.Iso(d));
            text = TodoEdits.SetTag(text, "scheduled", null);
            text = TodoEdits.SetTag(text, "at", at?.ToString("HH:mm", CultureInfo.InvariantCulture));
        }
        else
        {
            text = TodoUpdate.ApplyText(task, new TodoUpdateRequest { Due = TodoUpdate.None });
            text = TodoEdits.SetTag(text, "scheduled", null);
            text = TodoEdits.SetTag(text, "at", null);
        }

        return text == task.Text ? [.. doc.Lines] : TodoEdits.SetText(doc.Lines, task.Line, text);
    }

    // Null or zero removes the estimate.
    public static List<string> SetEstimate(TodoDocument doc, TodoTask task, int? minutes) =>
        TodoUpdate.Apply(doc, task, new TodoUpdateRequest { Estimate = minutes is > 0 ? EstimateText(minutes.Value) : string.Empty }).Lines;

    // 30 -> 30m, 60 -> 1h, 90 -> 1.5h, 100 -> 100m.
    public static string EstimateText(int minutes) =>
        minutes % 30 == 0 && minutes >= 60 ? (minutes / 60.0).ToString("0.#", CultureInfo.InvariantCulture) + "h" : minutes.ToString(CultureInfo.InvariantCulture) + "m";

    // A drop at some hour of the day, to the half hour, kept inside the hours shown.
    public static TimeOnly Snap(double hours, int firstHour, int lastHour)
    {
        double snapped = Math.Floor(hours * 2) / 2;
        snapped = Math.Min(lastHour - 0.5, Math.Max(firstHour, snapped));
        return new TimeOnly((int)snapped, snapped % 1 > 0 ? 30 : 0);
    }

    // Tasks whose times overlap share the day's width: each gets a lane, and Lanes is how many its cluster needs.
    public static List<(TodoCalendarItem Item, int Lane, int Lanes)> Layout(IEnumerable<TodoCalendarItem> timed)
    {
        List<TodoCalendarItem> items = [.. timed.Where(static i => i.At != null).OrderBy(static i => i.At).ThenBy(static i => i.Task.Line)];
        List<(TodoCalendarItem Item, int Lane, int Lanes)> placed = [];
        List<int> ends = [];
        int clusterStart = 0;
        int clusterEnd = 0;
        void Close(int upTo)
        {
            for (int i = clusterStart; i < upTo; i++)
            {
                placed[i] = (placed[i].Item, placed[i].Lane, ends.Count);
            }
        }

        foreach (TodoCalendarItem item in items)
        {
            int start = (item.At!.Value.Hour * 60) + item.At.Value.Minute;
            if (placed.Count > clusterStart && start >= clusterEnd)
            {
                Close(placed.Count);
                clusterStart = placed.Count;
                ends.Clear();
            }

            int lane = ends.FindIndex(end => end <= start);
            if (lane < 0)
            {
                ends.Add(0);
                lane = ends.Count - 1;
            }

            ends[lane] = start + item.Minutes;
            clusterEnd = Math.Max(clusterEnd, start + item.Minutes);
            placed.Add((item, lane, 1));
        }

        Close(placed.Count);
        return placed;
    }
}
