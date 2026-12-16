namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

// Dates, typed dates, recurrence, reserved tags (@day, @every, @start, @remind, @at, @scheduled, @until) and planning views.
// A full date is a yyyy-mm-dd string, so ordinal comparison orders those; a due value that is a week, a month or a year
// is compared by its last day, through DueEnd.
public static partial class TodoPlanning
{
    // Every tag name the spec reserves, including the ones held for a later draft.
    private static readonly HashSet<string> ReservedTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "due", "start", "priority", "estimate", "after", "who", "category", "day", "every", "remind", "done", "from", "at", "until", "spent", "scheduled", "created", "color", "progress",
    };

    [GeneratedRegex(@"^(?:\d{4}-\d{2}-\d{2}[T ])?(\d{1,2}):(\d{2})$")]
    private static partial Regex RemindValueRegex();

    [GeneratedRegex(@"^(\d{4}-\d{2}-\d{2})(?:T([01][0-9]|2[0-3]):([0-5][0-9]))?$")]
    private static partial Regex DateOrDateTimeRegex();

    [GeneratedRegex(@"^([01][0-9]|2[0-3]):([0-5][0-9])$")]
    private static partial Regex AtValueRegex();

    [GeneratedRegex(@"^(\d{4})(?:[-/][Ww](\d{2})|[-/](\d{2}))?$")]
    private static partial Regex DueEndRegex();

    public static bool IsReservedTag(string name) => ReservedTags.Contains(name);

    // A reserved tag counts only with a value of its form; otherwise it is an ordinary tag and nothing reads it.
    public static bool IsValidReservedValue(string name, string? value)
    {
        string v = value ?? string.Empty;
        switch (name.ToLowerInvariant())
        {
            case "due":
                return TodoParser.IsDueValue(v);
            case "start":
                return TodoParser.IsStartValue(v);
            case "priority":
                return v is "1" or "2" or "3";
            case "estimate":
                return TodoParser.IsEstimateValue(v);
            case "after":
                return TodoParser.IsIdValue(v);
            case "who":
                return TodoParser.IsPersonValue(v);
            case "category":
                return TodoParser.IsNameValue(v);
            case "day" or "done" or "created":
                return DayOf(v) != null;
            case "scheduled" or "until":
                return ParseIso(v) != null;
            case "every":
                return ParseRule(v) != null;
            case "remind":
                return RemindValueRegex().Match(v) is { Success: true } m && int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) <= 23 && int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) <= 59 && (v.Length <= 5 || ParseIso(v[..10]) != null);
            case "from":
                return v.Length > 0;
            case "at":
                return AtValueRegex().IsMatch(v);
            case "color":
                return TodoTaskStyle.IsColor(v);
            case "progress":
                return TodoTaskStyle.ProgressOf(v) >= 0;
            default:
                return true;
        }
    }

    // The yyyy-mm-dd of a date or a yyyy-mm-ddTHH:mm value (@day, @done, @created); null when it is neither.
    public static string? DayOf(string? value)
    {
        Match m = DateOrDateTimeRegex().Match(value ?? string.Empty);
        return m.Success && ParseIso(m.Groups[1].Value) != null ? m.Groups[1].Value : null;
    }

    // The last day a due value covers: a day is itself, a month ends on its last day, a year on 31 December and an ISO
    // week on the day before the next week starts (Sunday, or Saturday when the week starts on Sunday).
    public static DateOnly? DueEnd(string? value, bool weekStartsSunday = false)
    {
        if (ParseIso(value) is { } day)
        {
            return day;
        }

        Match m = DueEndRegex().Match(value ?? string.Empty);
        if (!m.Success)
        {
            return null;
        }

        int year = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        if (year < 1 || year > 9998)
        {
            return null;
        }

        if (m.Groups[2].Success)
        {
            int week = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            if (week is < 1 or > 53)
            {
                return null;
            }

            DateOnly jan4 = new(year, 1, 4);
            int isoDay = ((int)jan4.DayOfWeek + 6) % 7;
            return jan4.AddDays(-isoDay + ((week - 1) * 7) + (weekStartsSunday ? 5 : 6));
        }

        if (m.Groups[3].Success)
        {
            int month = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
            return month is < 1 or > 12 ? null : new DateOnly(year, month, DateTime.DaysInMonth(year, month));
        }

        return new DateOnly(year, 12, 31);
    }

    public static bool WeekStartsSunday(TodoDocument doc) => string.Equals(TodoSettings.Get(doc, TodoSettings.WeekStart).Trim(), "sunday", StringComparison.OrdinalIgnoreCase);

    // The day a task is "do on" (@scheduled), or null.
    public static DateOnly? ScheduledDate(TodoTask task) => ParseIso(Tag(task, "scheduled"));

    // @at: a time of day on the due date; with no due, on the scheduled day, and with neither, on the start date.
    public static TimeOnly? AtTime(TodoTask task)
    {
        return AtValueRegex().Match(Tag(task, "at") ?? string.Empty) is { Success: true } m
            ? new TimeOnly(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture))
            : null;
    }

    // Null when there is no @at, or no day to put it on (a due that is only a week, month or year holds no time).
    public static DateTime? AtDateTime(TodoTask task)
    {
        TimeOnly? time = AtTime(task);
        DateOnly? day = task.Due != null ? ParseIso(task.Due) : ScheduledDate(task) ?? ParseIso(task.Start);
        return time == null || day == null ? null : day.Value.ToDateTime(time.Value);
    }

    private static readonly string[] DayNames = ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"];

    private static readonly string[] Months = ["jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"];

    public static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static DateOnly? ParseIso(string? value)
    {
        return DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly d) ? d : null;
    }

    public static string Today(DateTime now) => Iso(DateOnly.FromDateTime(now));

    public static string AddDays(string date, int n) => Iso(ParseIso(date)!.Value.AddDays(n));

    public static string AddMonths(string date, int n) => Iso(ParseIso(date)!.Value.AddMonths(n));

    private static int Weekday(string date) => (int)ParseIso(date)!.Value.DayOfWeek;

    // Next date strictly after `from` that falls on one of `days` (0 = Sunday).
    public static string NextWeekdayAfter(string from, IReadOnlyCollection<int> days)
    {
        string d = AddDays(from, 1);
        for (int i = 0; i < 8; i++)
        {
            if (days.Contains(Weekday(d)))
            {
                return d;
            }

            d = AddDays(d, 1);
        }

        return d;
    }

    private static int DayIndex(string word)
    {
        string w = word.ToLowerInvariant();
        return Array.FindIndex(DayNames, n => n == w || n[..3] == w);
    }

    private static int MonthIndex(string word) => Array.IndexOf(Months, word.ToLowerInvariant()[..3]);

    private static string? MonthDay(string baseDate, int month, int day)
    {
        if (month < 0 || day < 1 || day > 31)
        {
            return null;
        }

        int year = ParseIso(baseDate)!.Value.Year;
        if (day > DateTime.DaysInMonth(year, month + 1) && day > DateTime.DaysInMonth(year + 1, month + 1))
        {
            return null;
        }

        string candidate = day <= DateTime.DaysInMonth(year, month + 1) ? Iso(new DateOnly(year, month + 1, day)) : string.Empty;
        if (candidate.Length == 0 || string.CompareOrdinal(candidate, baseDate) < 0)
        {
            candidate = Iso(new DateOnly(year + 1, month + 1, day));
        }

        return candidate;
    }

    // When the end of the text is a date phrase ("call Bob friday"), returns it rewritten with a due marker.
    public static (string Text, string Due)? TypedDate(string text, DateTime now, bool weekStartsSunday = false)
    {
        string b = Today(now);
        int ws = weekStartsSunday ? 0 : 1;
        (Regex Pattern, Func<Match, string?> Resolve)[] patterns =
        [
            (new Regex(@"\s(today|tod)$", RegexOptions.IgnoreCase), _ => b),
            (new Regex(@"\s(tomorrow|tmr|tmrw)$", RegexOptions.IgnoreCase), _ => AddDays(b, 1)),
            (new Regex(@"\snext week$", RegexOptions.IgnoreCase), _ => NextWeekdayAfter(b, [ws])),
            (new Regex(@"\snext month$", RegexOptions.IgnoreCase), _ => AddMonths(b, 1)),
            (new Regex(@"\sin (\d{1,3}) (day|days|week|weeks|month|months)$", RegexOptions.IgnoreCase), m =>
            {
                int n = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                string unit = m.Groups[2].Value.ToLowerInvariant();
                return unit.StartsWith("month", StringComparison.Ordinal) ? AddMonths(b, n) : AddDays(b, unit.StartsWith("week", StringComparison.Ordinal) ? n * 7 : n);
            }),
            (new Regex(@"\s(?:next |on )?(monday|tuesday|wednesday|thursday|friday|saturday|sunday|mon|tue|wed|thu|fri|sat|sun)$", RegexOptions.IgnoreCase),
                m => NextWeekdayAfter(b, [DayIndex(m.Groups[1].Value)])),
            (new Regex(@"\s(\d{1,2}) (jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*$", RegexOptions.IgnoreCase),
                m => MonthDay(b, MonthIndex(m.Groups[2].Value), int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))),
            (new Regex(@"\s(jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]* (\d{1,2})$", RegexOptions.IgnoreCase),
                m => MonthDay(b, MonthIndex(m.Groups[1].Value), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture))),
            (new Regex(@"\s(\d{4}-\d{2}-\d{2})$"), m => ParseIso(m.Groups[1].Value) != null ? m.Groups[1].Value : null),
        ];

        string padded = " " + text;
        foreach ((Regex pattern, Func<Match, string?> resolve) in patterns)
        {
            Match m = pattern.Match(padded);
            if (!m.Success)
            {
                continue;
            }

            string? due = resolve(m);
            string kept = padded[..m.Index].Trim();
            if (due == null || kept.Length == 0)
            {
                return null;
            }

            return (kept + " -> " + due, due);
        }

        return null;
    }

    // Converts a trailing date phrase that sits before any trailing markers: "call Bob friday @@ops".
    public static string? WithTypedDate(string text, DateTime now)
    {
        List<TodoMarker> markers = TodoParser.ParseMarkers(text);
        if (markers.Any(static m => m.Type == TodoMarkerType.Due))
        {
            return null;
        }

        int cut = text.TrimEnd().Length;
        while (true)
        {
            TodoMarker? trailing = markers.FirstOrDefault(m => m.End == cut);
            if (trailing != null)
            {
                cut = text[..trailing.Start].TrimEnd().Length;
            }
            else if (cut > 1 && text[cut - 1] == '!' && char.IsWhiteSpace(text[cut - 2]))
            {
                // A lone ! ending the line is punctuation, not a marker, but it still trails the date phrase.
                cut = text[..(cut - 1)].TrimEnd().Length;
            }
            else
            {
                break;
            }
        }

        string head = text[..cut].TrimEnd();
        string tail = text[cut..].Trim();
        (string Text, string Due)? typed = TypedDate(head, now);
        if (typed == null)
        {
            return null;
        }

        // "-> friday" and "<- friday": the phrase already has its arrow, so it is not added twice.
        string converted = typed.Value.Text.Replace("-> -> ", "-> ", StringComparison.Ordinal).Replace("<- -> ", "<- ", StringComparison.Ordinal);
        return tail.Length > 0 ? converted + " " + tail : converted;
    }

    // The marker of a tag that counts: a reserved name only with a value of its form, the first such one in line order.
    public static TodoMarker? TagMarker(TodoTask task, string name)
    {
        bool reserved = IsReservedTag(name);
        return task.Tags.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase) && (!reserved || IsValidReservedValue(name, t.Value)));
    }

    public static string? Tag(TodoTask task, string name)
    {
        TodoMarker? tag = TagMarker(task, name);
        return tag == null ? null : tag.Value ?? string.Empty;
    }

    // After: the next date is the day the task is closed plus the interval, not a place in a schedule.
    // MonthDay (month:15), Nth and NthWeekday (3rd:friday, Nth -1 is the last) and LastDay (last:day) place a monthly occurrence.
    public sealed record Rule(string? Unit, int N, int[]? Days, bool After = false, int MonthDay = 0, int Nth = 0, int NthWeekday = -1, bool LastDay = false);

    [GeneratedRegex(@"^month:(\d{1,2})$")]
    private static partial Regex MonthDayRuleRegex();

    [GeneratedRegex(@"^(1st|2nd|3rd|4th|last):([a-z]+)$")]
    private static partial Regex NthRuleRegex();

    [GeneratedRegex(@"^(\d+)(day|days|d|week|weeks|w|month|months|m|year|years|y)$")]
    private static partial Regex RuleRegex();

    public static Rule? ParseRule(string? rule)
    {
        string r = Regex.Replace((rule ?? string.Empty).ToLowerInvariant(), @"\s+", string.Empty);
        if (r.StartsWith("after:", StringComparison.Ordinal))
        {
            Rule? interval = RuleRegex().IsMatch(r[6..]) ? ParseRule(r[6..]) : null;
            return interval == null ? null : interval with { After = true };
        }

        switch (r)
        {
            case "":
                return null;
            case "day" or "daily":
                return new Rule("day", 1, null);
            case "weekday" or "weekdays":
                return new Rule(null, 0, [1, 2, 3, 4, 5]);
            case "week" or "weekly":
                return new Rule("day", 7, null);
            case "month" or "monthly":
                return new Rule("month", 1, null);
            case "year" or "yearly":
                return new Rule("month", 12, null);
        }

        if (r == "last:day")
        {
            return new Rule("month", 1, null, LastDay: true);
        }

        if (MonthDayRuleRegex().Match(r) is { Success: true } monthDay)
        {
            int day = int.Parse(monthDay.Groups[1].Value, CultureInfo.InvariantCulture);
            return day is >= 1 and <= 31 ? new Rule("month", 1, null, MonthDay: day) : null;
        }

        if (NthRuleRegex().Match(r) is { Success: true } nth)
        {
            int weekday = DayIndex(nth.Groups[2].Value);
            int place = nth.Groups[1].Value == "last" ? -1 : nth.Groups[1].Value[0] - '0';
            return weekday < 0 ? null : new Rule("month", 1, null, Nth: place, NthWeekday: weekday);
        }

        Match m = RuleRegex().Match(r);
        if (m.Success)
        {
            int n = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            return m.Groups[2].Value[0] switch
            {
                'd' => new Rule("day", n, null),
                'w' => new Rule("day", n * 7, null),
                'm' => new Rule("month", n, null),
                _ => new Rule("month", n * 12, null),
            };
        }

        int[] days = r.Split(',').Select(DayIndex).ToArray();
        return days.Length > 0 && days.All(static d => d >= 0) ? new Rule(null, 0, days) : null;
    }

    // Next due date for a recurring task closed today; null when the rule does not read, or the date falls after until.
    // Missed occurrences are always skipped: the next date is the first one after today and after the old due date.
    public static string? NextOccurrence(string rule, string? due, DateTime now, string? until = null)
    {
        string? next = NextOccurrenceUnbounded(rule, due, now);
        return next != null && ParseIso(until) != null && string.CompareOrdinal(next, until) > 0 ? null : next;
    }

    private static string? NextOccurrenceUnbounded(string rule, string? due, DateTime now)
    {
        Rule? parsed = ParseRule(rule);
        if (parsed == null)
        {
            return null;
        }

        string b = Today(now);
        if (parsed.After)
        {
            return parsed.Unit == "month" ? AddMonths(b, parsed.N) : AddDays(b, parsed.N);
        }

        bool dueIsDay = ParseIso(due) != null;
        string from = dueIsDay && string.CompareOrdinal(due, b) > 0 ? due! : b;
        if (parsed.Days != null)
        {
            return NextWeekdayAfter(from, parsed.Days);
        }

        if (parsed.MonthDay > 0 || parsed.LastDay || parsed.Nth != 0)
        {
            return NextInMonth(parsed, ParseIso(from)!.Value);
        }

        // Each occurrence counts from the old due date, so a month that is too short clamps without moving later ones.
        string origin = dueIsDay ? due! : b;
        int step = 1;
        string d;
        do
        {
            d = parsed.Unit == "month" ? AddMonths(origin, parsed.N * step) : AddDays(origin, parsed.N * step);
            step++;
        }
        while (string.CompareOrdinal(d, from) <= 0);

        return d;
    }

    // The first date after `from` that the monthly rule names, looking at this month and the next two.
    private static string? NextInMonth(Rule rule, DateOnly from)
    {
        for (int offset = 0; offset < 3; offset++)
        {
            DateOnly month = new(from.Year, from.Month, 1);
            month = month.AddMonths(offset);
            int days = DateTime.DaysInMonth(month.Year, month.Month);
            int day;
            if (rule.LastDay)
            {
                day = days;
            }
            else if (rule.MonthDay > 0)
            {
                day = Math.Min(rule.MonthDay, days);
            }
            else if (rule.Nth > 0)
            {
                day = 1 + ((rule.NthWeekday - (int)month.DayOfWeek + 7) % 7) + ((rule.Nth - 1) * 7);
            }
            else
            {
                day = days;
                while ((int)new DateOnly(month.Year, month.Month, day).DayOfWeek != rule.NthWeekday)
                {
                    day--;
                }
            }

            DateOnly candidate = new(month.Year, month.Month, day);
            if (candidate > from)
            {
                return Iso(candidate);
            }
        }

        return null;
    }

    // Closes a task honouring @every: a recurring task reopens with its next due date and a note, unless the next date
    // is past @until, which closes it for good.
    public static List<string> CloseTask(IReadOnlyList<string> lines, TodoTask task, char closeChar, string who, DateTime now)
    {
        string? rule = Tag(task, "every");
        TodoMarker? scheduledTag = TagMarker(task, "scheduled");
        DateOnly? scheduled = ScheduledDate(task);

        // With no due at all, the scheduled day is what recurs: it moves and the task does not get a due date.
        bool scheduledOnly = task.Due == null && scheduled != null;
        string? next = rule == null ? null : NextOccurrence(rule, scheduledOnly ? Iso(scheduled!.Value) : task.Due, now, Tag(task, "until"));
        if (next == null)
        {
            return TodoEdits.SetStatus(lines, task.Line, closeChar);
        }

        List<string> output = TodoEdits.SetStatus(lines, task.Line, ' ');

        // A scheduled day moves with the due date (the same number of days); a due that is not a day leaves it alone.
        string text = task.Text;
        if (scheduledTag != null && scheduled != null)
        {
            DateOnly nextDay = ParseIso(next)!.Value;
            DateOnly? oldDue = ParseIso(task.Due);
            DateOnly moved = scheduledOnly ? nextDay : oldDue == null ? scheduled.Value : scheduled.Value.AddDays(nextDay.DayNumber - oldDue.Value.DayNumber);
            text = text[..scheduledTag.Start] + "@scheduled=" + Iso(moved) + text[scheduledTag.End..];
        }

        // Done for today: it leaves Today until it is planned again.
        text = TodoEdits.SetTag(text, "day", null);

        // The next occurrence starts from nothing.
        text = TodoEdits.SetTag(text, "progress", null);
        output = TodoEdits.SetText(output, task.Line, scheduledOnly ? text : TodoEdits.SetDue(text, next));
        Reopen(task.Children);
        output = TodoEdits.Insert(output, task.End, new string(' ', task.Indent + 4) + "> " + Today(now) + " " + who + ": done, next " + next);
        return output;

        void Reopen(List<TodoTask> children)
        {
            foreach (TodoTask child in children)
            {
                if (child.IsClosed)
                {
                    output = TodoEdits.SetStatus(output, child.Line, ' ');
                }

                Reopen(child.Children);
            }
        }
    }

    public static bool NotStarted(TodoTask task, DateTime now)
    {
        string? start = task.Start ?? Tag(task, "start");
        return !string.IsNullOrEmpty(start) && string.CompareOrdinal(start, Today(now)) > 0;
    }

    // The open tasks this one waits for (<< ^id).
    public static List<TodoTask> BlockedBy(TodoTask task, IReadOnlyDictionary<string, TodoTask> byId)
    {
        return task.After.Select(id => byId.GetValueOrDefault(id)).Where(static t => t is { IsClosed: false }).Select(static t => t!).ToList();
    }

    public static string FormatMinutes(int minutes)
    {
        if (minutes <= 0)
        {
            return string.Empty;
        }

        int h = minutes / 60;
        int m = minutes % 60;
        string hours = h > 0 ? h.ToString(CultureInfo.InvariantCulture) + "h" : string.Empty;
        string rest = m == 0 ? string.Empty : h > 0 ? m.ToString("00", CultureInfo.InvariantCulture) : m.ToString(CultureInfo.InvariantCulture) + "m";
        return hours + rest;
    }

    // In Today: planned for today (@day), scheduled today or earlier, or due (by its last day) today or earlier.
    public static bool IsToday(TodoTask task, DateTime now, bool weekStartsSunday = false)
    {
        if (task.IsClosed || NotStarted(task, now))
        {
            return false;
        }

        DateOnly today = DateOnly.FromDateTime(now);
        return DayOf(Tag(task, "day")) == Iso(today)
            || (ScheduledDate(task) is { } scheduled && scheduled <= today)
            || (DueEnd(task.Due, weekStartsSunday) is { } end && end <= today);
    }

    // The day a task is placed in Planned: its due value's last day, or its scheduled day when that comes first.
    // A scheduled day in the past counts as today: scheduled is never overdue.
    public static DateOnly? PlannedDate(TodoTask task, DateTime now, bool weekStartsSunday = false)
    {
        DateOnly today = DateOnly.FromDateTime(now);
        DateOnly? due = DueEnd(task.Due, weekStartsSunday);
        DateOnly? scheduled = ScheduledDate(task);
        if (scheduled != null && scheduled.Value < today)
        {
            scheduled = today;
        }

        if (due == null || (scheduled != null && scheduled.Value < due.Value))
        {
            return scheduled;
        }

        return due;
    }

    public static string? PlannedBucket(TodoTask task, DateTime now, bool weekStartsSunday = false)
    {
        if (task.IsClosed || NotStarted(task, now) || PlannedDate(task, now, weekStartsSunday) is not { } planned)
        {
            return null;
        }

        DateOnly today = DateOnly.FromDateTime(now);
        if (planned < today)
        {
            return "Overdue";
        }

        if (planned == today)
        {
            return "Today";
        }

        if (planned == today.AddDays(1))
        {
            return "Tomorrow";
        }

        return planned <= today.AddDays(7) ? "Next 7 days" : "Later";
    }

    // Why a task is worth adding to today ("Plan my day"), or null.
    public static string? Suggestion(TodoTask task, DateTime now, IReadOnlyDictionary<string, TodoTask>? byId, bool weekStartsSunday = false)
    {
        if (task.IsClosed || IsToday(task, now, weekStartsSunday) || NotStarted(task, now))
        {
            return null;
        }

        if (byId != null && BlockedBy(task, byId).Count > 0)
        {
            return null;
        }

        string t = Today(now);
        string? day = DayOf(Tag(task, "day"));
        if (day != null && string.CompareOrdinal(day, t) < 0)
        {
            return "Planned on " + day + ", not done";
        }

        if (task.Due != null && DueEnd(task.Due, weekStartsSunday) is { } end && end <= DateOnly.FromDateTime(now).AddDays(3))
        {
            return "Due " + task.Due;
        }

        return task.Priority > 0 ? "Important" : null;
    }
}
