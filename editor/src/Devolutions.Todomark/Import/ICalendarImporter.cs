namespace Devolutions.Todomark.Import;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

// iCalendar VTODO (RFC 5545), as written by Apple Reminders export tools, Thunderbird, Nextcloud Tasks and Outlook.
public sealed class ICalendarImporter : ITodoImporter
{
    private const string Ns = "ical";

    private const string App = "iCalendar";

    // Properties that only serve calendar sync; they mean nothing once the task is in a file.
    private static readonly string[] SyncProperties = ["UID", "DTSTAMP", "LAST-MODIFIED", "SEQUENCE", "X-MOZ-GENERATION", "X-APPLE-SORT-ORDER"];

    public string Id => "ical";

    public string Name => "iCalendar tasks (.ics: Apple Reminders, Thunderbird, Nextcloud, Outlook)";

    public IReadOnlyList<string> Extensions { get; } = [".ics", ".ical", ".ifb", ".vcs"];

    public bool LooksLike(string text) => text.Contains("BEGIN:VTODO", StringComparison.OrdinalIgnoreCase);

    private sealed record Prop(int Line, string Name, Dictionary<string, string> Params, string Value);

    private sealed class Component
    {
        public string Kind { get; init; } = string.Empty;

        public int Line { get; init; }

        public List<Prop> Props { get; } = [];

        public List<Component> Children { get; } = [];

        public Prop? First(string name) => this.Props.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    public TodoImportResult Import(string text, DateTime now)
    {
        ImportNotes notes = new();
        List<string> lines = [];
        List<Component> calendars = Parse(text);
        foreach (Component calendar in calendars)
        {
            List<Component> todos = calendar.Children.Where(static c => c.Kind == "VTODO").ToList();
            foreach (Component other in calendar.Children.Where(static c => c.Kind is not "VTODO" and not "VTIMEZONE"))
            {
                notes.Add(other.Line, "not-a-task", TodoImportFidelity.Lost, "BEGIN:" + other.Kind, "(removed)", "Only tasks (VTODO) are imported; events, journal entries and other calendar items are left out.");
            }

            if (calendar.Children.Any(static c => c.Kind == "VTIMEZONE"))
            {
                notes.AddOnce(calendar.Line, "timezone-definition", TodoImportFidelity.Lost, "VTIMEZONE", "(removed)", "The time zone definitions only explain the times in the file; Todomark times have no zone.");
            }

            if (todos.Count == 0)
            {
                continue;
            }

            if (lines.Count > 0)
            {
                lines.Add(string.Empty);
            }

            if (calendar.First("X-WR-CALNAME") is { } calName)
            {
                string name = Unescape(calName.Value);
                TaskAppsKit.Heading(lines, 1, name);
                notes.Add(calName.Line, "list", TodoImportFidelity.Exact, name, "# " + name, "The calendar or reminder list name is a heading in Todomark.");
            }

            List<AppTask> tasks = todos.Select((t, i) => this.ReadTodo(t, i, notes)).ToList();
            foreach (AppTask task in TaskAppsKit.Nest(tasks, App, notes))
            {
                TaskAppsKit.Write(task, 0, lines);
            }
        }

        return new TodoImportResult(lines, notes.All);
    }

    private AppTask ReadTodo(Component todo, int index, ImportNotes notes)
    {
        AppTask task = new() { Line = todo.Line, Order = index, Key = todo.First("UID")?.Value };
        Prop? related = todo.Props.FirstOrDefault(static p => p.Name.Equals("RELATED-TO", StringComparison.OrdinalIgnoreCase) && p.Params.GetValueOrDefault("RELTYPE", "PARENT").Equals("PARENT", StringComparison.OrdinalIgnoreCase));
        task.ParentKey = related?.Value;
        task.Title = TaskAppsKit.Title(Unescape(todo.First("SUMMARY")?.Value ?? string.Empty), task.Line, App, notes);
        string status = (todo.First("STATUS")?.Value ?? "NEEDS-ACTION").ToUpperInvariant();
        (char box, string feature, string why) = status switch
        {
            "COMPLETED" => ('x', "status-done", "COMPLETED is the done box."),
            "IN-PROCESS" => ('-', "status-doing", "IN-PROCESS is the doing box."),
            "CANCELLED" => ('~', "status-cancelled", "CANCELLED is the dropped box: closed, but not done."),
            _ => (' ', "status-open", "NEEDS-ACTION (or no status) is an open task."),
        };

        // Some apps mark a finished task with COMPLETED or PERCENT-COMPLETE:100 and leave the status out.
        if (box == ' ' && (todo.First("COMPLETED") != null || todo.First("PERCENT-COMPLETE")?.Value == "100"))
        {
            (box, feature, why) = ('x', "status-done", "The task has a completion time but no status, so it is done.");
        }

        task.Box = box;
        notes.Add(task.Line, feature, TodoImportFidelity.Exact, "STATUS:" + status, "[" + box + "]", why);
        foreach (Prop p in todo.Props)
        {
            this.ReadProp(task, p, notes);
        }

        foreach (Component alarm in todo.Children.Where(static c => c.Kind == "VALARM"))
        {
            string trigger = alarm.First("TRIGGER")?.Value ?? string.Empty;
            if (TaskAppsKit.ParseDate(trigger) is { Time: not null } at && alarm.First("TRIGGER")!.Params.GetValueOrDefault("VALUE", string.Empty) != "DURATION")
            {
                task.Rest.Add("@remind=" + at.Iso + "T" + at.Clock);
                notes.Add(alarm.Line, "reminder", at.Offset == null ? TodoImportFidelity.Exact : TodoImportFidelity.Approximated, trigger, "@remind=" + at.Iso + "T" + at.Clock, at.Offset == null ? "An alarm at a set time is @remind." : "An alarm at a set time is @remind; the time is kept as written in UTC.");
            }
            else
            {
                TaskAppsKit.Keep(task, Ns, "alarm", trigger, "reminder", "An alarm relative to the due time (TRIGGER:-PT15M) has no Todomark form, so the trigger is kept in a tag.", notes);
            }
        }

        return task;
    }

    private void ReadProp(AppTask task, Prop p, ImportNotes notes)
    {
        string name = p.Name.ToUpperInvariant();
        switch (name)
        {
            case "SUMMARY" or "STATUS" or "BEGIN" or "END":
                return;
            case "RELATED-TO":
                if (!p.Params.GetValueOrDefault("RELTYPE", "PARENT").Equals("PARENT", StringComparison.OrdinalIgnoreCase))
                {
                    TaskAppsKit.Keep(task, Ns, "related-" + p.Params["RELTYPE"].ToLowerInvariant(), p.Value, "relation", "Only a parent link becomes nesting; another relation is kept in a tag.", notes);
                }

                return;
            case "DESCRIPTION":
                TaskAppsKit.Describe(task, Unescape(p.Value), App, notes);
                return;
            case "DUE":
                this.AddDate(task, p, "-> ", "due", notes);
                return;
            case "DTSTART":
                this.AddDate(task, p, "<- ", "start", notes);
                return;
            case "COMPLETED" or "CREATED":
                if (TaskAppsKit.ParseDate(p.Value) is { } stamp)
                {
                    string tag = (name == "COMPLETED" ? "@done=" : "@created=") + stamp.Iso;
                    task.Rest.Add(tag);
                    notes.Add(p.Line, name == "COMPLETED" ? "completed-date" : "created-date", TodoImportFidelity.Exact, p.Value, tag, name == "COMPLETED" ? "The completion day is the reserved @done tag." : "The creation day is the reserved @created tag.");
                }

                return;
            case "PRIORITY":
                int.TryParse(p.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int pr);
                task.Priority = pr switch { >= 1 and <= 4 => 3, 5 => 2, >= 6 and <= 9 => 1, _ => 0 };
                if (task.Priority > 0)
                {
                    notes.Add(p.Line, "priority", TodoImportFidelity.Approximated, "PRIORITY:" + p.Value, new string('!', task.Priority), "iCalendar priority runs from 1 (highest) to 9; 1 to 4 is !!!, 5 is !!, 6 to 9 is !.");
                }

                return;
            case "CATEGORIES":
                foreach (string category in SplitList(p.Value))
                {
                    TaskAppsKit.AddTag(task, category, Ns, App, notes);
                }

                return;
            case "RRULE":
                TaskAppsKit.AddRecurrence(task, p.Value, Ns, App, notes);
                return;
            case "URL":
                task.Description.Add(PlanningFormatsKit.SafeBody(p.Value, false, out _));
                notes.Add(p.Line, "link", TodoImportFidelity.Exact, p.Value, p.Value, "The address of the task is kept as a link in its description.");
                return;
        }

        if (SyncProperties.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            notes.AddOnce(p.Line, "sync-data", TodoImportFidelity.Lost, name, "(removed)", "UID, DTSTAMP, SEQUENCE and LAST-MODIFIED only serve calendar sync; a subtask still finds its parent by UID while importing.");
            return;
        }

        TaskAppsKit.KeepProperty(task, Ns, name, Unescape(p.Value), "property", "This iCalendar property has no Todomark counterpart, so it is kept in a property line.", notes);
    }

    private void AddDate(AppTask task, Prop p, string arrow, string feature, ImportNotes notes)
    {
        if (TaskAppsKit.ParseDate(p.Value) is not { } date)
        {
            TaskAppsKit.Keep(task, Ns, feature, p.Value, feature, "Todomark could not read this iCalendar date, so the text is kept in a tag.", notes);
            return;
        }

        task.Rest.Add(arrow + date.Iso);
        if (date.Time == null || p.Params.GetValueOrDefault("VALUE", string.Empty).Equals("DATE", StringComparison.OrdinalIgnoreCase))
        {
            notes.Add(p.Line, feature, TodoImportFidelity.Exact, p.Value, arrow + date.Iso, "A date is the " + feature + " date in both formats.");
            return;
        }

        if (feature != "due")
        {
            notes.Add(p.Line, "start-time", TodoImportFidelity.Lost, p.Value, arrow + date.Iso, "A Todomark start is a day; the time of the start is dropped.");
            return;
        }

        task.Rest.Add("@at=" + date.Clock);
        string? zone = date.Offset != null ? "UTC" : p.Params.GetValueOrDefault("TZID");
        if (zone != null)
        {
            task.Rest.Add(PlanningFormatsKit.FormatTag("ical.timezone", zone));
            notes.Add(p.Line, "due-time", TodoImportFidelity.KeptAsText, p.Value, "@at=" + date.Clock + " @ical.timezone=" + zone, "The time is @at; Todomark times have no zone, so the zone is kept in a tag beside it.");
        }
        else
        {
            notes.Add(p.Line, "due-time", TodoImportFidelity.Exact, p.Value, "@at=" + date.Clock, "A floating due time is @at, the time on the due date.");
        }
    }

    private static List<Component> Parse(string text)
    {
        // Unfold first: a line that starts with a space or a tab continues the line before it.
        List<(int Line, string Text)> unfolded = [];
        List<string> raw = PlanningFormatsKit.SplitLines(text.TrimStart('﻿'));
        for (int i = 0; i < raw.Count; i++)
        {
            if (raw[i].Length > 0 && (raw[i][0] == ' ' || raw[i][0] == '\t') && unfolded.Count > 0)
            {
                unfolded[^1] = (unfolded[^1].Line, unfolded[^1].Text + raw[i][1..]);
            }
            else if (raw[i].Length > 0)
            {
                unfolded.Add((i + 1, raw[i]));
            }
        }

        List<Component> calendars = [];
        Stack<Component> stack = new();
        foreach ((int line, string l) in unfolded)
        {
            Prop? p = ParseLine(line, l);
            if (p == null)
            {
                continue;
            }

            if (p.Name.Equals("BEGIN", StringComparison.OrdinalIgnoreCase))
            {
                Component c = new() { Kind = p.Value.Trim().ToUpperInvariant(), Line = line };
                if (stack.Count > 0)
                {
                    stack.Peek().Children.Add(c);
                }
                else
                {
                    calendars.Add(c);
                }

                stack.Push(c);
            }
            else if (p.Name.Equals("END", StringComparison.OrdinalIgnoreCase))
            {
                if (stack.Count > 0)
                {
                    stack.Pop();
                }
            }
            else if (stack.Count > 0)
            {
                stack.Peek().Props.Add(p);
            }
        }

        return calendars;
    }

    private static Prop? ParseLine(int line, string l)
    {
        // The value starts at the first colon outside a quoted parameter value.
        bool quoted = false;
        int colon = -1;
        for (int i = 0; i < l.Length; i++)
        {
            if (l[i] == '"')
            {
                quoted = !quoted;
            }
            else if (l[i] == ':' && !quoted)
            {
                colon = i;
                break;
            }
        }

        if (colon <= 0)
        {
            return null;
        }

        string[] head = l[..colon].Split(';');
        Dictionary<string, string> parameters = new(StringComparer.OrdinalIgnoreCase);
        foreach (string param in head.Skip(1))
        {
            int eq = param.IndexOf('=', StringComparison.Ordinal);
            if (eq > 0)
            {
                parameters[param[..eq]] = param[(eq + 1)..].Trim('"');
            }
        }

        return new Prop(line, head[0].Trim(), parameters, l[(colon + 1)..]);
    }

    public static string Unescape(string value)
    {
        StringBuilder sb = new();
        for (int i = 0; i < value.Length; i++)
        {
            if (value[i] == '\\' && i + 1 < value.Length)
            {
                char next = value[++i];
                sb.Append(next is 'n' or 'N' ? '\n' : next);
            }
            else
            {
                sb.Append(value[i]);
            }
        }

        return sb.ToString();
    }

    // CATEGORIES is a list separated by commas that are not escaped.
    private static List<string> SplitList(string value)
    {
        List<string> items = [];
        StringBuilder sb = new();
        for (int i = 0; i < value.Length; i++)
        {
            if (value[i] == '\\' && i + 1 < value.Length)
            {
                char next = value[++i];
                sb.Append(next is 'n' or 'N' ? ' ' : next);
            }
            else if (value[i] == ',')
            {
                items.Add(sb.ToString().Trim());
                sb.Clear();
            }
            else
            {
                sb.Append(value[i]);
            }
        }

        items.Add(sb.ToString().Trim());
        return items.Where(static s => s.Length > 0).ToList();
    }
}
