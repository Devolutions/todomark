namespace Devolutions.Todomark.Import;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

// A task read from an app export made of records (JSON, CSV, iCalendar) rather than lines.
internal sealed class AppTask
{
    public int Line { get; set; } = 1;

    public char Box { get; set; } = ' ';

    public string Title { get; set; } = string.Empty;

    // Tags and people, written before the priority.
    public List<string> Tags { get; } = [];

    public int Priority { get; set; }

    // Dates, planning tags and kept dotted tags, written after the priority.
    public List<string> Rest { get; } = [];

    public List<string> Description { get; } = [];

    public List<string> Notes { get; } = [];

    public List<string> Props { get; } = [];

    public List<AppTask> Children { get; } = [];

    public string? Key { get; set; }

    public string? ParentKey { get; set; }

    public double Order { get; set; }
}

// A date as an export wrote it: the day, the time of day when there is one, and the UTC offset when the value gave one.
internal sealed record AppDate(DateOnly Day, TimeOnly? Time, TimeSpan? Offset)
{
    public string Iso => this.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public string? Clock => this.Time?.ToString("HH:mm", CultureInfo.InvariantCulture);
}

// What the Google Tasks, Trello, TickTick, Asana and iCalendar importers share.
internal static partial class TaskAppsKit
{
    private static readonly Dictionary<string, string> DayCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MO"] = "monday", ["TU"] = "tuesday", ["WE"] = "wednesday", ["TH"] = "thursday", ["FR"] = "friday", ["SA"] = "saturday", ["SU"] = "sunday",
    };

    [GeneratedRegex(@"^(\d{4})-?(\d{2})-?(\d{2})(?:[T ](\d{2}):?(\d{2})(?::?(\d{2})(?:\.\d+)?)?)?\s*(Z|[+-]\d{2}:?\d{2})?$", RegexOptions.IgnoreCase)]
    private static partial Regex DateRegex();

    [GeneratedRegex(@"^([+-]?\d)?(MO|TU|WE|TH|FR|SA|SU)$", RegexOptions.IgnoreCase)]
    private static partial Regex ByDayRegex();

    public static void Write(AppTask task, int indent, List<string> output)
    {
        string pad = new(' ', indent);
        string childPad = new(' ', indent + 4);
        output.Add(pad + PlanningFormatsKit.BuildTaskLine(task.Box, task.Title, task.Tags, task.Priority, task.Rest));
        output.AddRange(task.Description.Select(d => childPad + d));
        output.AddRange(task.Notes.Select(n => childPad + "> " + n));
        output.AddRange(task.Props.Select(p => childPad + p));
        foreach (AppTask child in task.Children.OrderBy(static c => c.Order))
        {
            Write(child, indent + 4, output);
        }
    }

    // Puts each task under its parent. A parent that is missing, or that would make a loop, leaves the task at the top.
    public static List<AppTask> Nest(List<AppTask> tasks, string app, ImportNotes notes)
    {
        Dictionary<string, AppTask> byKey = new(StringComparer.Ordinal);
        foreach (AppTask t in tasks.Where(static t => t.Key != null))
        {
            byKey.TryAdd(t.Key!, t);
        }

        List<AppTask> roots = [];
        foreach (AppTask t in tasks)
        {
            if (string.IsNullOrEmpty(t.ParentKey))
            {
                roots.Add(t);
            }
            else if (byKey.TryGetValue(t.ParentKey, out AppTask? parent) && !Loops(parent, t, byKey))
            {
                parent.Children.Add(t);
                notes.Add(t.Line, "nesting", TodoImportFidelity.Exact, "parent " + t.ParentKey, "subtask of its parent", "A " + app + " subtask is an indented subtask.");
            }
            else
            {
                roots.Add(t);
                notes.Add(t.Line, "nesting", TodoImportFidelity.Approximated, "parent " + t.ParentKey, "(top level)", "The parent task is not in the export, so the subtask stays at the top level.");
            }
        }

        return roots;
    }

    private static bool Loops(AppTask parent, AppTask child, Dictionary<string, AppTask> byKey)
    {
        AppTask? p = parent;
        for (int guard = 0; p != null && guard < 10000; guard++)
        {
            if (ReferenceEquals(p, child))
            {
                return true;
            }

            p = p.ParentKey != null && byKey.TryGetValue(p.ParentKey, out AppTask? next) ? next : null;
        }

        return false;
    }

    public static string Title(string raw, int line, string app, ImportNotes notes)
    {
        string title = PlanningFormatsKit.Collapse(raw.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' '));
        List<string> escaped = [];
        string safe = PlanningFormatsKit.EscapeStray(title, escaped, out bool failed);
        foreach (string r in escaped)
        {
            notes.Add(line, "marker-collision", failed ? TodoImportFidelity.KeptAsText : TodoImportFidelity.Approximated, r, failed ? r : "`" + r + "`", failed ? "Todomark reads this word as a marker but " + app + " does not, and a backtick in the text prevents quoting it." : "Todomark reads this word as a marker but " + app + " does not, so it is quoted in backticks to stay plain text.");
        }

        return safe;
    }

    public static void Describe(AppTask task, string? text, string app, ImportNotes notes)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        bool blank = false;
        foreach (string l in PlanningFormatsKit.SplitLines(text))
        {
            if (string.IsNullOrWhiteSpace(l))
            {
                blank |= task.Description.Count > 0;
                continue;
            }

            string safe = PlanningFormatsKit.SafeBody(l, false, out bool changed);
            task.Description.Add(safe);
            if (changed)
            {
                notes.Add(task.Line, "text-escape", TodoImportFidelity.Approximated, l.Trim(), safe, "A " + app + " description line that starts like a note, a subtask or a property is quoted so Todomark keeps it as description text.");
            }
        }

        notes.Add(task.Line, "description", TodoImportFidelity.Exact, "notes", "description lines", "The " + app + " notes of a task are its description: indented lines under it.");
        if (blank)
        {
            notes.Add(task.Line, "description-blank-lines", TodoImportFidelity.Approximated, "(blank line in the description)", "(removed)", "A blank line would end the task block in Todomark, so blank lines between paragraphs are removed.");
        }
    }

    public static void AddTag(AppTask task, string raw, string ns, string app, ImportNotes notes)
    {
        string trimmed = raw.Trim().TrimStart('#', '@');
        if (trimmed.Length == 0)
        {
            return;
        }

        string? name = PlanningFormatsKit.TagName(trimmed, ns, out bool changed);
        if (name == null)
        {
            Keep(task, ns, "tag", trimmed, "tag", "This " + app + " tag has no letter or digit Todomark can use in a tag name, so its text is kept in a tag value.", notes);
            return;
        }

        string token = "@" + name;
        if (task.Tags.Contains(token, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        task.Tags.Add(token);
        if (changed)
        {
            notes.Add(task.Line, "tag-renamed", TodoImportFidelity.Approximated, raw.Trim(), token, "A tag name holds only letters, digits and _ - . /, so the other signs (spaces too) are written as _.");
        }
        else
        {
            notes.Add(task.Line, "tag", TodoImportFidelity.Exact, raw.Trim(), token, "A " + app + " tag or label is a tag.");
        }
    }

    public static void AddPerson(AppTask task, string displayName, string app, ImportNotes notes)
    {
        string? slug = PlanningFormatsKit.Slug(displayName);
        if (slug == null || task.Tags.Contains("#" + slug, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        task.Tags.Add("#" + slug);
        notes.Add(task.Line, "assignee", TodoImportFidelity.Approximated, displayName, "#" + slug, "The " + app + " assignee becomes a person made from the display name, in lowercase with - for spaces.");
    }

    // Data Todomark has no place for, kept on the task line as a dotted tag so nothing is dropped.
    public static void Keep(AppTask task, string ns, string key, string value, string feature, string why, ImportNotes notes)
    {
        string token = PlanningFormatsKit.FormatTag(ns + "." + key, PlanningFormatsKit.Collapse(value.Replace('\n', ' ').Replace('\r', ' ')));
        task.Rest.Add(token);
        notes.Add(task.Line, feature, TodoImportFidelity.KeptAsText, value, token, why);
    }

    // Longer data Todomark has no place for, kept as a property line under the task.
    public static void KeepProperty(AppTask task, string ns, string key, string value, string feature, string why, ImportNotes notes)
    {
        string name = ns + "." + (PlanningFormatsKit.Slug(key) ?? "field");
        string prop = name + ":: " + PlanningFormatsKit.Collapse(value.Replace('\n', ' ').Replace('\r', ' '));
        task.Props.Add(prop);
        notes.Add(task.Line, feature, TodoImportFidelity.KeptAsText, key + ": " + value, prop, why);
    }

    public static AppDate? ParseDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        Match m = DateRegex().Match(raw.Trim());
        if (!m.Success)
        {
            return null;
        }

        string iso = m.Groups[1].Value + "-" + m.Groups[2].Value + "-" + m.Groups[3].Value;
        if (!DateOnly.TryParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly day))
        {
            return null;
        }

        TimeOnly? time = null;
        if (m.Groups[4].Success)
        {
            int h = int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture);
            int min = int.Parse(m.Groups[5].Value, CultureInfo.InvariantCulture);
            if (h > 23 || min > 59)
            {
                return null;
            }

            time = new TimeOnly(h, min);
        }

        TimeSpan? offset = null;
        if (m.Groups[7].Success)
        {
            string z = m.Groups[7].Value.Replace(":", string.Empty, StringComparison.Ordinal);
            offset = z.Equals("Z", StringComparison.OrdinalIgnoreCase)
                ? TimeSpan.Zero
                : new TimeSpan(int.Parse(z[1..3], CultureInfo.InvariantCulture), int.Parse(z[3..5], CultureInfo.InvariantCulture), 0) * (z[0] == '-' ? -1 : 1);
        }

        return new AppDate(day, time, offset);
    }

    // Moves an instant with an offset to the wall time of a zone; null when the zone is unknown on this machine.
    public static AppDate? InZone(AppDate date, string? zone)
    {
        if (date.Time == null || date.Offset == null || string.IsNullOrWhiteSpace(zone) || !TimeZoneInfo.TryFindSystemTimeZoneById(zone.Trim(), out TimeZoneInfo? tz))
        {
            return null;
        }

        DateTimeOffset instant = new(date.Day.ToDateTime(date.Time.Value), date.Offset.Value);
        DateTime local = TimeZoneInfo.ConvertTime(instant, tz).DateTime;
        return new AppDate(DateOnly.FromDateTime(local), TimeOnly.FromDateTime(local), null);
    }

    // An iCalendar RRULE (Google, TickTick, Apple Reminders, Outlook) as an @every rule; null when Todomark has none.
    // Approximated is set when the rule maps but loses a detail, which the caller keeps beside it.
    public static string? EveryFromRRule(string rrule, out bool approximated, out string? until)
    {
        approximated = false;
        until = null;
        Dictionary<string, string> parts = new(StringComparer.OrdinalIgnoreCase);
        string body = rrule.Trim();
        if (body.StartsWith("RRULE:", StringComparison.OrdinalIgnoreCase))
        {
            body = body[6..];
        }

        foreach (string part in body.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int eq = part.IndexOf('=', StringComparison.Ordinal);
            if (eq > 0)
            {
                parts[part[..eq]] = part[(eq + 1)..];
            }
        }

        if (!parts.TryGetValue("FREQ", out string? freq))
        {
            return null;
        }

        int interval = 1;
        if (parts.TryGetValue("INTERVAL", out string? iv) && (!int.TryParse(iv, NumberStyles.None, CultureInfo.InvariantCulture, out interval) || interval < 1))
        {
            return null;
        }

        if (parts.TryGetValue("UNTIL", out string? u))
        {
            until = ParseDate(u)?.Iso;
        }

        string[] known = ["FREQ", "INTERVAL", "UNTIL", "BYDAY", "BYMONTHDAY", "BYMONTH", "BYSETPOS", "WKST"];
        if (parts.Keys.Any(k => !known.Contains(k, StringComparer.OrdinalIgnoreCase)) || (parts.ContainsKey("UNTIL") && until == null))
        {
            approximated = true;
        }

        string[] byDay = parts.TryGetValue("BYDAY", out string? bd) ? bd.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [];
        string Unit(string one, string many) => interval == 1 ? one : interval.ToString(CultureInfo.InvariantCulture) + many;

        switch (freq.ToUpperInvariant())
        {
            case "DAILY":
                approximated |= byDay.Length > 0 || parts.ContainsKey("BYMONTHDAY") || parts.ContainsKey("BYMONTH");
                return Unit("day", "days");
            case "WEEKLY":
                approximated |= parts.ContainsKey("BYMONTHDAY") || parts.ContainsKey("BYMONTH") || parts.ContainsKey("BYSETPOS");
                if (byDay.Length == 0)
                {
                    return Unit("week", "weeks");
                }

                List<string> names = [];
                foreach (string d in byDay)
                {
                    Match dm = ByDayRegex().Match(d);
                    if (!dm.Success || dm.Groups[1].Success)
                    {
                        return null;
                    }

                    names.Add(DayCodes[dm.Groups[2].Value]);
                }

                if (interval > 1)
                {
                    // Every other Monday is every two weeks from a Monday due date; several days cannot be said that way.
                    approximated = true;
                    return names.Count == 1 ? Unit("week", "weeks") : null;
                }

                string[] week = ["monday", "tuesday", "wednesday", "thursday", "friday"];
                return names.Count == 5 && week.All(names.Contains) ? "weekday" : string.Join(",", names.Distinct());
            case "MONTHLY":
                approximated |= parts.ContainsKey("BYMONTH");
                if (interval == 1 && parts.TryGetValue("BYMONTHDAY", out string? md))
                {
                    if (md == "-1")
                    {
                        return "last:day";
                    }

                    return int.TryParse(md, NumberStyles.None, CultureInfo.InvariantCulture, out int day) && day is >= 1 and <= 31 ? "month:" + day.ToString(CultureInfo.InvariantCulture) : null;
                }

                if (interval == 1 && byDay.Length == 1)
                {
                    Match dm = ByDayRegex().Match(byDay[0]);
                    string? place = dm.Success ? (dm.Groups[1].Success ? dm.Groups[1].Value : parts.GetValueOrDefault("BYSETPOS")) : null;
                    string? word = place?.TrimStart('+') switch { "1" => "1st", "2" => "2nd", "3" => "3rd", "4" => "4th", "-1" => "last", _ => null };
                    return word == null ? null : word + ":" + DayCodes[dm.Groups[2].Value];
                }

                if (byDay.Length > 0)
                {
                    return null;
                }

                approximated |= parts.ContainsKey("BYMONTHDAY");
                return Unit("month", "months");
            case "YEARLY":
                // The month and day come from the due date, which the importer sets from the start of the series.
                approximated |= byDay.Length > 0;
                return byDay.Length > 0 ? null : Unit("year", "years");
            default:
                return null;
        }
    }

    // Writes the repeat rule, or keeps the source rule in a dotted tag when Todomark cannot say it.
    public static void AddRecurrence(AppTask task, string rrule, string ns, string app, ImportNotes notes)
    {
        string? every = EveryFromRRule(rrule, out bool approximated, out string? until);
        if (every == null || TodoPlanning.ParseRule(every) == null)
        {
            Keep(task, ns, "repeat", rrule, "recurrence", "Todomark has no @every rule for this " + app + " repeat, so the rule is kept in a tag.", notes);
            return;
        }

        task.Rest.Add("@every=" + every);
        if (until != null)
        {
            task.Rest.Add("@until=" + until);
            notes.Add(task.Line, "recurrence-end", TodoImportFidelity.Exact, "UNTIL", "@until=" + until, "The last day of the repeat is @until.");
        }

        if (approximated)
        {
            notes.Add(task.Line, "recurrence", TodoImportFidelity.Approximated, rrule, "@every=" + every, "The repeat maps to an @every rule, but a part of it does not; the full " + app + " rule is kept in a tag beside it.");
            task.Rest.Add(PlanningFormatsKit.FormatTag(ns + ".repeat", rrule.Trim()));
        }
        else
        {
            notes.Add(task.Line, "recurrence", TodoImportFidelity.Exact, rrule, "@every=" + every, "The " + app + " repeat is the same @every rule.");
        }
    }

    // A rough source line for a JSON value: where its id first appears in the text, else line 1.
    public static int LineOf(string text, string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return 1;
        }

        int at = text.IndexOf("\"" + id + "\"", StringComparison.Ordinal);
        return at < 0 ? 1 : text.AsSpan(0, at).Count('\n') + 1;
    }

    public static void Heading(List<string> output, int level, string name)
    {
        string clean = PlanningFormatsKit.Collapse(name.Replace('\n', ' ').Replace('\r', ' '));
        output.Add(new string('#', level) + " " + (clean.Length > 0 ? clean : "Untitled"));
    }
}
