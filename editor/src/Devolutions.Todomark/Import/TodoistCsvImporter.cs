namespace Devolutions.Todomark.Import;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public sealed partial class TodoistCsvImporter : ITodoImporter
{
    private const string Ns = "todoist";

    private const string DayPattern = "(?:mon(?:day)?|tue(?:s(?:day)?)?|wed(?:nesday)?|thu(?:r(?:s(?:day)?)?)?|fri(?:day)?|sat(?:urday)?|sun(?:day)?)";

    private const string MonthPattern = "(?:jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sep(?:t(?:ember)?)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?)";

    private static readonly string[] DayNames = ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"];

    private static readonly string[] MonthNames = ["jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"];

    public string Id => "todoist-csv";

    public string Name => "Todoist CSV export";

    public IReadOnlyList<string> Extensions { get; } = [".csv"];

    [GeneratedRegex(@"(?<!\S)@([\p{L}\p{N}_][\p{L}\p{N}_.:/-]*)")]
    private static partial Regex LabelRegex();

    [GeneratedRegex(@"\[([^\]]*)\]\(([^)\s]+)\)")]
    private static partial Regex MarkdownLinkRegex();

    [GeneratedRegex(@"(?:\*\*|__|~~)[^*_~\r\n]+(?:\*\*|__|~~)|(?<![\w*])\*[^*\s][^*\r\n]*\*(?!\w)|(?<![\w_])_[^_\s][^_\r\n]*_(?![\w_])")]
    private static partial Regex EmphasisRegex();

    [GeneratedRegex(@"\b(?:at\s+|@\s*)?(\d{1,2}):(\d{2})(?::\d{2})?\s*(am|pm)?\b")]
    private static partial Regex ClockRegex();

    [GeneratedRegex(@"\b(?:at\s+|@\s*)(\d{1,2})\s*(am|pm)?\b|\b(\d{1,2})\s*(am|pm)\b")]
    private static partial Regex HourRegex();

    [GeneratedRegex(@"^(?:every|ev)(!)?\s+(.*)$")]
    private static partial Regex EveryRegex();

    [GeneratedRegex(@"^TYPE\s*,\s*CONTENT", RegexOptions.IgnoreCase)]
    private static partial Regex HeaderRegex();

    public bool LooksLike(string text) => HeaderRegex().IsMatch(text.TrimStart('﻿', ' ', '\r', '\n'));

    private sealed class OutTask
    {
        public string Text { get; set; } = string.Empty;

        public List<string> Description { get; } = [];

        public List<string> Notes { get; } = [];

        public List<string> Props { get; } = [];

        public List<OutTask> Children { get; } = [];
    }

    private sealed record TopEntry(string? Line, OutTask? Task);

    public TodoImportResult Import(string text, DateTime now)
    {
        List<(int Line, List<string> Fields)> records = ReadCsv(text);
        ImportNotes notes = new();
        Dictionary<string, int> columns = new(StringComparer.OrdinalIgnoreCase);
        string[] defaults = ["TYPE", "CONTENT", "DESCRIPTION", "PRIORITY", "INDENT", "AUTHOR", "RESPONSIBLE", "DATE", "DATE_LANG", "TIMEZONE", "DURATION", "DURATION_UNIT"];
        for (int i = 0; i < defaults.Length; i++)
        {
            columns[defaults[i]] = i;
        }

        List<TopEntry> top = [];
        List<(int Indent, OutTask Task)> stack = [];
        OutTask? last = null;
        bool projectNoted = false;
        foreach ((int line, List<string> fields) in records)
        {
            string Field(string name) => columns.TryGetValue(name, out int index) && index < fields.Count ? fields[index].Trim() : string.Empty;

            string type = Field("TYPE").ToLowerInvariant();
            if (fields.Any(static f => f.Trim().Equals("TYPE", StringComparison.OrdinalIgnoreCase)) && fields.Any(static f => f.Trim().Equals("CONTENT", StringComparison.OrdinalIgnoreCase)))
            {
                columns.Clear();
                for (int i = 0; i < fields.Count; i++)
                {
                    columns[fields[i].Trim()] = i;
                }

                if (!projectNoted)
                {
                    notes.Add(line, "project", TodoImportFidelity.Lost, "(the export is one project)", "(none)", "The CSV holds the tasks of one project but not its name, so the tasks are not under a project heading.");
                    projectNoted = true;
                }

                continue;
            }

            switch (type)
            {
                case "meta":
                    notes.Add(line, "project-view", TodoImportFidelity.Lost, string.Join(",", fields.Where(static f => f.Length > 0)), "(removed)", "A Todoist project display setting (list or board) is a view choice, and Todomark keeps no presentation in the file.");
                    break;
                case "section":
                    string name = PlanningFormatsKit.Collapse(Field("CONTENT"));
                    top.Add(new TopEntry("# " + name, null));
                    stack.Clear();
                    last = null;
                    notes.Add(line, "section", TodoImportFidelity.Exact, name, "# " + name, "A Todoist section is a heading in Todomark.");
                    break;
                case "note":
                    last = this.AddNote(line, Field("CONTENT"), fields.Count > 0 ? Field("AUTHOR") : string.Empty, Field("DATE"), last, top, notes);
                    break;
                case "task":
                    last = this.AddTask(line, Field, now, stack, top, notes);
                    break;
                default:
                    string unknown = string.Join(",", fields);
                    top.Add(new TopEntry(PlanningFormatsKit.SafeBody(unknown, true, out _), null));
                    notes.Add(line, "text", TodoImportFidelity.KeptAsText, unknown, unknown, "This row is neither a task, a section nor a note, so it is kept as a text line.");
                    break;
            }
        }

        List<string> lines = [];
        foreach (TopEntry entry in top)
        {
            if (entry.Task != null)
            {
                Write(entry.Task, 0, lines);
            }
            else
            {
                lines.Add(entry.Line!);
            }
        }

        return new TodoImportResult(lines, notes.All);
    }

    private static void Write(OutTask task, int indent, List<string> output)
    {
        string pad = new(' ', indent);
        string childPad = new(' ', indent + 4);
        output.Add(pad + task.Text);
        output.AddRange(task.Description.Select(d => childPad + d));
        output.AddRange(task.Notes.Select(n => childPad + "> " + n));
        output.AddRange(task.Props.Select(p => childPad + p));
        foreach (OutTask child in task.Children)
        {
            Write(child, indent + 4, output);
        }
    }

    public static List<(int Line, List<string> Fields)> ReadCsv(string text)
    {
        string t = text.TrimStart('﻿').Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        List<(int Line, List<string> Fields)> records = [];
        List<string> fields = [];
        StringBuilder sb = new();
        bool inQuotes = false;
        bool quotedField = false;
        int line = 1;
        int recordLine = 1;
        void EndField()
        {
            fields.Add(sb.ToString());
            sb.Clear();
            quotedField = false;
        }

        void EndRecord()
        {
            EndField();
            if (fields.Any(static f => f.Length > 0))
            {
                records.Add((recordLine, fields));
            }

            fields = [];
        }

        for (int i = 0; i < t.Length; i++)
        {
            char c = t[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < t.Length && t[i + 1] == '"')
                    {
                        sb.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    sb.Append(c);
                    if (c == '\n')
                    {
                        line++;
                    }
                }

                continue;
            }

            if (c == '"' && sb.Length == 0 && !quotedField)
            {
                inQuotes = true;
                quotedField = true;
            }
            else if (c == ',')
            {
                EndField();
            }
            else if (c == '\n')
            {
                EndRecord();
                line++;
                recordLine = line;
            }
            else
            {
                sb.Append(c);
            }
        }

        if (sb.Length > 0 || fields.Count > 0)
        {
            EndRecord();
        }

        return records;
    }

    private OutTask? AddNote(int line, string content, string author, string date, OutTask? last, List<TopEntry> top, ImportNotes notes)
    {
        string[] noteLines = content.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (last == null)
        {
            foreach (string n in noteLines)
            {
                string safe = PlanningFormatsKit.SafeBody(n, true, out _);
                top.Add(new TopEntry(safe, null));
                notes.Add(line, "note", TodoImportFidelity.KeptAsText, n, safe, "A comment with no task above it (a project comment) has nothing to attach to, so it is kept as a text line.");
            }

            return null;
        }

        string? who = PlanningFormatsKit.Slug(Regex.Replace(author, @"\s*\(\d+\)$", string.Empty));
        string? isoDate = date.Length >= 10 && PlanningFormatsKit.IsRealDate(date[..10]) ? date[..10] : null;
        string prefix = isoDate != null && who != null ? isoDate + " " + who + ": " : string.Empty;
        foreach (string n in noteLines)
        {
            last.Notes.Add(prefix + n);
        }

        if (prefix.Length > 0)
        {
            notes.Add(line, "note", TodoImportFidelity.Exact, content, "> " + prefix + noteLines.FirstOrDefault(), "A Todoist comment is a dated note by its author.");
        }
        else
        {
            notes.Add(line, "note", TodoImportFidelity.Approximated, content, "> " + noteLines.FirstOrDefault(), "The export gives no date for this comment, so it is a plain note; its author " + (author.Length > 0 ? author + " " : string.Empty) + "is not kept in the note.");
        }

        return last;
    }

    private OutTask? AddTask(int line, Func<string, string> field, DateTime now, List<(int Indent, OutTask Task)> stack, List<TopEntry> top, ImportNotes notes)
    {
        string content = field("CONTENT");
        if (content.StartsWith("* ", StringComparison.Ordinal))
        {
            string plain = PlanningFormatsKit.Collapse(content[2..]);
            string safe = PlanningFormatsKit.SafeBody(plain, stack.Count == 0, out _);
            if (stack.Count > 0)
            {
                stack[^1].Task.Description.Add(safe);
            }
            else
            {
                top.Add(new TopEntry(safe, null));
            }

            notes.Add(line, "non-task-item", TodoImportFidelity.KeptAsText, content, safe, "A Todoist item that starts with * has no checkbox; Todomark has no such item, so it stays as a text line.");
            return null;
        }

        OutTask task = new();
        List<string> tags = [];
        List<string> rest = [];

        // Labels live in the content in the export; they are lifted out so the markers sit together at the end of the line.
        List<(int Open, int Close)> literals = TodoParser.LiteralSpans(content);
        string noLabels = LabelRegex().Replace(content, m =>
        {
            if (literals.Exists(l => m.Index >= l.Open && m.Index <= l.Close))
            {
                return m.Value;
            }

            string core = m.Groups[1].Value;
            string trailing = string.Empty;
            while (core.Length > 0 && core[^1] is '.' or ':' or '-' or '/')
            {
                trailing = core[^1] + trailing;
                core = core[..^1];
            }

            string? name = PlanningFormatsKit.TagName(core, Ns, out bool changed);
            if (name == null)
            {
                return m.Value;
            }

            tags.Add("@" + name);
            notes.Add(line, "tag", changed ? TodoImportFidelity.Approximated : TodoImportFidelity.Exact, "@" + core, "@" + name, changed ? "A Todoist label with a character a Todomark name cannot hold, or a name Todomark holds for a later draft (spent), is renamed. A label has no value, so a reserved name such as every or due stays an ordinary tag." : "A Todoist label is a tag.");
            return trailing.Length > 0 ? trailing : string.Empty;
        });

        string withLinks = MarkdownLinkRegex().Replace(noLabels, m =>
        {
            string label = m.Groups[1].Value.Trim();
            string url = m.Groups[2].Value;
            string result = label.Length == 0 || label == url ? url : label + " " + url;
            notes.Add(line, "link", TodoImportFidelity.Approximated, m.Value, result, "A Todoist markdown link becomes its text followed by the address; Todomark does not tie the two together.");
            return result;
        });

        Match emphasis = EmphasisRegex().Match(withLinks);
        if (emphasis.Success)
        {
            notes.Add(line, "markdown-in-text", TodoImportFidelity.KeptAsText, emphasis.Value, "(unchanged)", "Todoist bold, italic and strike-through marks stay as typed; Todomark shows them as plain characters.");
        }

        string title = PlanningFormatsKit.Collapse(withLinks);
        List<string> escaped = [];
        title = PlanningFormatsKit.EscapeStray(title, escaped, out bool failed);
        foreach (string raw in escaped)
        {
            notes.Add(line, "marker-collision", failed ? TodoImportFidelity.KeptAsText : TodoImportFidelity.Approximated, raw, failed ? raw : "`" + raw + "`", failed ? "Todomark reads this word as a marker but Todoist does not, and a backtick in the line prevents quoting it." : "Todomark reads this word as a marker but Todoist does not, so it is quoted in backticks to stay plain text.");
        }

        int priority = 0;
        if (int.TryParse(field("PRIORITY"), NumberStyles.None, CultureInfo.InvariantCulture, out int p))
        {
            priority = p switch { 4 => 3, 3 => 2, 2 => 1, _ => 0 };
            notes.Add(line, "priority", TodoImportFidelity.Exact, "PRIORITY " + p, priority > 0 ? new string('!', priority) : "(none)", "Todoist p1, p2, p3 are !!!, !! and !; p4 is the default and has no marker. The export numbers them backwards (4 is p1).");
        }

        string responsible = field("RESPONSIBLE");
        if (responsible.Length > 0)
        {
            string? person = PlanningFormatsKit.Slug(Regex.Replace(responsible, @"\s*\(\d+\)$", string.Empty));
            if (person != null)
            {
                tags.Add("#" + person);
                task.Props.Add("todoist.responsible:: " + responsible);
                notes.Add(line, "assignee", TodoImportFidelity.Approximated, responsible, "#" + person, "The assignee becomes a person made from the display name; the Todoist user id is kept only in a property line.");
            }
        }

        string author = field("AUTHOR");
        if (author.Length > 0)
        {
            task.Props.Add("todoist.author:: " + author);
            notes.Add(line, "author", TodoImportFidelity.KeptAsText, author, "todoist.author:: " + author, "Todomark does not record who created a task; the name is kept in a property line.");
        }

        string durationValue = field("DURATION");
        string durationUnit = field("DURATION_UNIT").ToLowerInvariant();
        if (durationValue.Length > 0 && int.TryParse(durationValue, NumberStyles.None, CultureInfo.InvariantCulture, out int dur) && dur > 0)
        {
            string token;
            TodoImportFidelity fidelity = TodoImportFidelity.Approximated;
            string why = "A Todoist duration is a block on the calendar and a Todomark estimate is the effort, which is close but not the same thing.";
            if (durationUnit.StartsWith("day", StringComparison.Ordinal))
            {
                token = "~" + dur.ToString(CultureInfo.InvariantCulture) + "d";
                why = "A Todoist duration of days is kept as ~Nd, but Todomark counts a day as 8 working hours.";
            }
            else if (durationUnit.StartsWith("hour", StringComparison.Ordinal))
            {
                token = PlanningFormatsKit.EstimateToken(dur * 60);
            }
            else
            {
                token = PlanningFormatsKit.EstimateToken(dur);
            }

            rest.Add(token);
            notes.Add(line, "duration", fidelity, durationValue + " " + durationUnit, token, why);
        }

        this.ConvertDate(line, field("DATE"), field("DATE_LANG"), field("TIMEZONE"), field("DEADLINE"), now, rest, notes);

        task.Text = PlanningFormatsKit.BuildTaskLine(' ', title, tags, priority, rest);

        string description = field("DESCRIPTION");
        if (description.Length > 0)
        {
            string[] parts = description.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n');
            bool blankBetween = false;
            foreach (string part in parts)
            {
                string d = part.Trim();
                if (d.Length == 0)
                {
                    blankBetween = task.Description.Count > 0;
                    continue;
                }

                string safe = PlanningFormatsKit.SafeBody(d, false, out bool changed);
                task.Description.Add(safe);
                if (changed)
                {
                    notes.Add(line, "text-escape", TodoImportFidelity.Approximated, d, safe, "A description line that starts like a note, a subtask or a property is quoted so Todomark keeps it as description text.");
                }
            }

            if (blankBetween)
            {
                notes.Add(line, "description-blank-lines", TodoImportFidelity.Approximated, "(blank line in the description)", "(removed)", "A blank line would end the task block in Todomark, so blank lines between paragraphs are removed.");
            }

            notes.Add(line, "markdown-in-text", TodoImportFidelity.KeptAsText, "DESCRIPTION", "description lines", "The description is kept line by line; any markdown in it stays as typed.");
        }

        int indent = int.TryParse(field("INDENT"), NumberStyles.None, CultureInfo.InvariantCulture, out int ind) && ind > 0 ? ind : 1;
        while (stack.Count > 0 && stack[^1].Indent >= indent)
        {
            stack.RemoveAt(stack.Count - 1);
        }

        if (stack.Count > 0)
        {
            stack[^1].Task.Children.Add(task);
            notes.Add(line, "nesting", TodoImportFidelity.Exact, "INDENT " + indent, "subtask of the task above", "A Todoist subtask is an indented subtask.");
        }
        else
        {
            top.Add(new TopEntry(null, task));
        }

        stack.Add((indent, task));
        notes.Add(line, "status-open", TodoImportFidelity.Exact, "task", "[ ]", "The export holds only tasks that are not completed, so each is an open task.");
        return task;
    }

    private static int DayIndex(string word)
    {
        string w = word.ToLowerInvariant();
        return Array.FindIndex(DayNames, n => n[..3] == w[..3]);
    }

    private static int MonthIndex(string word) => Array.IndexOf(MonthNames, word.ToLowerInvariant()[..3]) + 1;

    private static DateOnly NextOnOrAfter(DateOnly from, Func<DateOnly, bool> test)
    {
        DateOnly d = from;
        for (int i = 0; i < 800 && !test(d); i++)
        {
            d = d.AddDays(1);
        }

        return d;
    }

    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    // Returns the date and whether the source was exact (a full date) or had to be resolved from today.
    private static (string Iso, bool Exact)? ParseAbsolute(string input, DateOnly today)
    {
        string s = input.Trim().TrimEnd('.');
        Match iso = Regex.Match(s, @"^(\d{4})[-/](\d{2})[-/](\d{2})$");
        if (iso.Success)
        {
            string candidate = iso.Groups[1].Value + "-" + iso.Groups[2].Value + "-" + iso.Groups[3].Value;
            return PlanningFormatsKit.IsRealDate(candidate) ? (candidate, true) : null;
        }

        switch (s)
        {
            case "today" or "tod":
                return (Iso(today), false);
            case "tomorrow" or "tom" or "tmr":
                return (Iso(today.AddDays(1)), false);
            case "yesterday":
                return (Iso(today.AddDays(-1)), false);
            case "next week":
                return (Iso(NextOnOrAfter(today.AddDays(1), static d => d.DayOfWeek == DayOfWeek.Monday)), false);
        }

        Match dayMatch = Regex.Match(s, "^(next |this )?(" + DayPattern + ")$");
        if (dayMatch.Success)
        {
            int target = DayIndex(dayMatch.Groups[2].Value);
            DateOnly from = dayMatch.Groups[1].Value == "next " ? today.AddDays(1) : today;
            return (Iso(NextOnOrAfter(from, d => (int)d.DayOfWeek == target)), false);
        }

        Match inMatch = Regex.Match(s, @"^in (\d+) (day|week|month|year)s?$");
        if (inMatch.Success)
        {
            int n = int.Parse(inMatch.Groups[1].Value, CultureInfo.InvariantCulture);
            DateOnly d = inMatch.Groups[2].Value switch { "day" => today.AddDays(n), "week" => today.AddDays(n * 7), "month" => today.AddMonths(n), _ => today.AddYears(n) };
            return (Iso(d), false);
        }

        string stripped = Regex.Replace(s, "^" + DayPattern + @"[,.]?\s+(?=\d|" + MonthPattern + ")", string.Empty);
        Match md = Regex.Match(stripped, "^(" + MonthPattern + @")\.?\s+(\d{1,2})(?:st|nd|rd|th)?(?:,?\s+(\d{4}))?$");
        string? monthWord = null;
        string? dayText = null;
        string? yearText = null;
        if (md.Success)
        {
            (monthWord, dayText, yearText) = (md.Groups[1].Value, md.Groups[2].Value, md.Groups[3].Success ? md.Groups[3].Value : null);
        }
        else
        {
            Match dm = Regex.Match(stripped, @"^(\d{1,2})(?:st|nd|rd|th)?\s+(" + MonthPattern + @")\.?(?:,?\s+(\d{4}))?$");
            if (dm.Success)
            {
                (monthWord, dayText, yearText) = (dm.Groups[2].Value, dm.Groups[1].Value, dm.Groups[3].Success ? dm.Groups[3].Value : null);
            }
        }

        if (monthWord == null)
        {
            return null;
        }

        int month = MonthIndex(monthWord);
        int day = int.Parse(dayText!, CultureInfo.InvariantCulture);
        if (yearText != null)
        {
            string full = yearText + "-" + month.ToString("00", CultureInfo.InvariantCulture) + "-" + day.ToString("00", CultureInfo.InvariantCulture);
            return PlanningFormatsKit.IsRealDate(full) ? (full, true) : null;
        }

        for (int year = today.Year; year <= today.Year + 1; year++)
        {
            if (day <= DateTime.DaysInMonth(year, month) && new DateOnly(year, month, day) >= today)
            {
                return (Iso(new DateOnly(year, month, day)), false);
            }
        }

        return null;
    }

    private void ConvertDate(int line, string raw, string lang, string timezone, string deadlineRaw, DateTime now, List<string> rest, ImportNotes notes)
    {
        if (raw.Length == 0 && deadlineRaw.Length == 0)
        {
            return;
        }

        DateOnly today = DateOnly.FromDateTime(now);
        string? deadlineIso = null;
        if (deadlineRaw.Length > 0)
        {
            (string Iso, bool Exact)? dl = ParseAbsolute(deadlineRaw.ToLowerInvariant(), today);
            if (dl != null)
            {
                deadlineIso = dl.Value.Iso;
            }
            else
            {
                rest.Add(PlanningFormatsKit.FormatTag("todoist.deadline", deadlineRaw));
                notes.Add(line, "due", TodoImportFidelity.KeptAsText, "DEADLINE " + deadlineRaw, "@todoist.deadline", "Todomark could not read this deadline text, so it is kept in a tag.");
            }
        }

        if (raw.Length == 0)
        {
            if (deadlineIso != null)
            {
                rest.Add("-> " + deadlineIso);
                notes.Add(line, "due", TodoImportFidelity.Exact, "DEADLINE " + deadlineRaw, "-> " + deadlineIso, "A Todoist deadline is the due date.");
            }

            return;
        }

        string s = Regex.Replace(raw.Trim().ToLowerInvariant(), @"\s+", " ");
        s = Regex.Replace(s, @"(\d{4}-\d{2}-\d{2})t(?=\d)", "$1 ");
        s = Regex.Replace(s, @"(\d{2}:\d{2})(?::\d{2})?(?:\.\d+)?(?:z|[+-]\d{2}:?\d{2})?$", "$1");

        string? time = null;
        Match clock = ClockRegex().Match(s);
        Match hour = HourRegex().Match(s);
        if (clock.Success)
        {
            time = Clock(int.Parse(clock.Groups[1].Value, CultureInfo.InvariantCulture), clock.Groups[2].Value, clock.Groups[3].Value);
            s = s.Remove(clock.Index, clock.Length);
        }
        else if (hour.Success)
        {
            string h = hour.Groups[1].Success ? hour.Groups[1].Value : hour.Groups[3].Value;
            string ap = hour.Groups[2].Success ? hour.Groups[2].Value : hour.Groups[4].Value;
            time = Clock(int.Parse(h, CultureInfo.InvariantCulture), "00", ap);
            s = s.Remove(hour.Index, hour.Length);
        }

        s = Regex.Replace(s, @"\s+(?:at|on|@)$", string.Empty).Trim();

        List<string> dateTokens = [];
        Match every = EveryRegex().Match(s);
        if (every.Success)
        {
            this.ConvertRecurrence(line, raw, every.Groups[1].Success, every.Groups[2].Value, today, dateTokens, notes);
        }
        else
        {
            (string Iso, bool Exact)? one = ParseAbsolute(s, today);
            if (one == null)
            {
                dateTokens.Add(PlanningFormatsKit.FormatTag("todoist.date", raw));
                notes.Add(line, "due", TodoImportFidelity.KeptAsText, raw, "@todoist.date", lang.Length > 0 && lang != "en" ? "Todomark can only read English date words (" + lang + " here), so the text is kept in a tag." : "Todomark could not read this date text, so it is kept in a tag.");
            }
            else if (deadlineIso != null)
            {
                dateTokens.Add("@scheduled=" + one.Value.Iso);
                dateTokens.Add("-> " + deadlineIso);
                notes.Add(line, "scheduled", TodoImportFidelity.Exact, raw, "@scheduled=" + one.Value.Iso, "With both a date and a deadline, the Todoist date is the day to do the task, which is @scheduled; the deadline is the due date.");
                notes.Add(line, "due", TodoImportFidelity.Exact, "DEADLINE " + deadlineRaw, "-> " + deadlineIso, "A Todoist deadline is the due date.");
            }
            else
            {
                dateTokens.Add("-> " + one.Value.Iso);
                notes.Add(line, "due", one.Value.Exact ? TodoImportFidelity.Exact : TodoImportFidelity.Approximated, raw, "-> " + one.Value.Iso, one.Value.Exact ? "A full date is the due date in both formats." : "A relative or year-less date is turned into a real date as of the import day.");
            }
        }

        if (time != null)
        {
            // @at sits on the due date, so the time can use it only when the date it belongs to is the due date.
            bool onDue = dateTokens.Any(static t => t.StartsWith("-> ", StringComparison.Ordinal)) && !dateTokens.Any(static t => t.StartsWith("@scheduled=", StringComparison.Ordinal));
            if (onDue)
            {
                dateTokens.Add("@at=" + time);
                notes.Add(line, "due-time", TodoImportFidelity.Exact, raw, "@at=" + time, "A Todoist time of day is @at, the time on the due date.");
            }
            else
            {
                dateTokens.Add("@todoist.time=" + time);
                notes.Add(line, "due-time", TodoImportFidelity.KeptAsText, raw, "@todoist.time=" + time, "The time belongs to a date that is not the due date (a Todoist date beside a deadline, or text Todomark cannot read), so it is kept in a tag that no tool acts on.");
            }
        }

        if (timezone.Length > 0)
        {
            if (time != null)
            {
                dateTokens.Add("@todoist.timezone=" + timezone);
                notes.Add(line, "timezone", TodoImportFidelity.KeptAsText, timezone, "@todoist.timezone=" + timezone, "Todomark dates have no time zone; it is kept in a tag beside the time it belongs to.");
            }
            else
            {
                notes.Add(line, "timezone", TodoImportFidelity.Lost, timezone, "(removed)", "Todomark dates have no time zone; this date has no time of day, so the zone changes nothing.");
            }
        }

        rest.InsertRange(0, dateTokens);
    }

    private static string Clock(int hour, string minutes, string meridiem)
    {
        int h = hour;
        if (meridiem == "pm" && h < 12)
        {
            h += 12;
        }
        else if (meridiem == "am" && h == 12)
        {
            h = 0;
        }

        return h.ToString("00", CultureInfo.InvariantCulture) + ":" + minutes;
    }

    private void ConvertRecurrence(int line, string raw, bool strict, string phrase, DateOnly today, List<string> dateTokens, ImportNotes notes)
    {
        string rule = phrase;
        string? until = null;
        string? untilIso = null;
        bool untilExact = false;
        Match um = Regex.Match(rule, @"\s+(?:until|ending|end|through|till|by)\s+(.+)$");
        if (um.Success)
        {
            until = um.Groups[1].Value;
            rule = rule[..um.Index];
            if (ParseAbsolute(until, today) is { } parsedUntil)
            {
                (untilIso, untilExact) = parsedUntil;
            }
        }

        string? untilText = untilIso == null ? until : null;
        Match fm = Regex.Match(rule, @"\s+for\s+(\d+\s*\w+)$");
        if (fm.Success)
        {
            untilText = (untilText == null ? string.Empty : untilText + " ") + "for " + fm.Groups[1].Value;
            rule = rule[..fm.Index];
        }

        DateOnly? start = null;
        Match sm = Regex.Match(rule, @"\s+(?:starting|starts|start|from|beginning)\s+(.+)$");
        if (sm.Success)
        {
            (string Iso, bool Exact)? parsed = ParseAbsolute(sm.Groups[1].Value, today);
            if (parsed != null)
            {
                start = DateOnly.ParseExact(parsed.Value.Iso, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                rule = rule[..sm.Index];
            }
        }

        rule = Regex.Replace(rule.Trim(), @"^on\s+", string.Empty);
        DateOnly from = start ?? today;
        string? every = null;
        DateOnly? anchor = null;
        TodoImportFidelity fidelity = TodoImportFidelity.Exact;
        string why = "A plain repeat is the same rule in Todomark.";

        Match interval = Regex.Match(rule, @"^(?:(other)\s+|(\d+)\s*)?(day|week|month|year)s?$");
        Match workdays = Regex.Match(rule, @"^(?:weekday|workday)s?$");
        Match weekend = Regex.Match(rule, @"^weekends?$");
        Match dayList = Regex.Match(rule, "^(" + DayPattern + @"(?:\s*(?:,|and|&)\s*" + DayPattern + ")*)$");
        Match otherDay = Regex.Match(rule, "^other (" + DayPattern + ")$");
        Match weeksOn = Regex.Match(rule, @"^(\d+) weeks? on (" + DayPattern + ")$");
        Match monthDay = Regex.Match(rule, @"^(?:month on )?(?:the )?(\d{1,2})(?:st|nd|rd|th)?(?: day)?(?: of (?:the )?month)?$");
        Match yearDay = Regex.Match(rule, "^(" + MonthPattern + @")\.? (\d{1,2})(?:st|nd|rd|th)?$");
        Match nthDay = Regex.Match(rule, "^(?:the )?(1st|2nd|3rd|4th|first|second|third|fourth|last) (" + DayPattern + @")(?: of (?:the )?month)?$");
        Match lastDay = Regex.Match(rule, @"^(?:the )?last day(?: of (?:the )?month)?$");

        if (interval.Success)
        {
            string unit = interval.Groups[3].Value;
            int n = interval.Groups[1].Success ? 2 : interval.Groups[2].Success ? int.Parse(interval.Groups[2].Value, CultureInfo.InvariantCulture) : 1;
            every = strict ? "after:" + n.ToString(CultureInfo.InvariantCulture) + unit + (n == 1 ? string.Empty : "s") : n == 1 ? unit : n.ToString(CultureInfo.InvariantCulture) + unit + "s";
            anchor = from;
            if (interval.Groups[1].Success)
            {
                fidelity = TodoImportFidelity.Approximated;
                why = "Every other is every two; which week counts as the first is not in the export.";
            }

            if (strict)
            {
                why = "Todoist every! counts from the day the task is completed, which is Todomark after.";
            }
        }
        else if (workdays.Success && !strict)
        {
            every = "weekday";
            anchor = NextOnOrAfter(from, static d => d.DayOfWeek is >= DayOfWeek.Monday and <= DayOfWeek.Friday);
        }
        else if (weekend.Success && !strict)
        {
            every = "saturday,sunday";
            anchor = NextOnOrAfter(from, static d => d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);
        }
        else if (dayList.Success && !strict)
        {
            int[] days = Regex.Matches(dayList.Value, DayPattern).Select(static m => DayIndex(m.Value)).Distinct().ToArray();
            every = string.Join(",", days.Select(static d => DayNames[d]));
            anchor = NextOnOrAfter(from, d => days.Contains((int)d.DayOfWeek));
        }
        else if (otherDay.Success && !strict)
        {
            int target = DayIndex(otherDay.Groups[1].Value);
            every = "2weeks";
            anchor = NextOnOrAfter(from, d => (int)d.DayOfWeek == target);
            fidelity = TodoImportFidelity.Approximated;
            why = "Every other Monday (or other day) is every two weeks starting from the next such day; the export does not say which week is the first.";
        }
        else if (weeksOn.Success && !strict)
        {
            int target = DayIndex(weeksOn.Groups[2].Value);
            every = weeksOn.Groups[1].Value + "weeks";
            anchor = NextOnOrAfter(from, d => (int)d.DayOfWeek == target);
            fidelity = TodoImportFidelity.Approximated;
            why = "Every N weeks on a day is every N weeks from the next such day; the export does not say which week is the first.";
        }
        else if (monthDay.Success && !strict)
        {
            int day = int.Parse(monthDay.Groups[1].Value, CultureInfo.InvariantCulture);
            if (day is >= 1 and <= 31)
            {
                every = "month:" + day.ToString(CultureInfo.InvariantCulture);
                anchor = NextOnOrAfter(from, d => d.Day == day);
                why = "Every month on the Nth is month:N in Todomark.";
                if (day > 28)
                {
                    fidelity = TodoImportFidelity.Approximated;
                    why = "Every month on the 29th, 30th or 31st is month:N, which uses the last day of a month that is too short; the export does not say what Todoist does there.";
                }
            }
        }
        else if (nthDay.Success && !strict)
        {
            string place = nthDay.Groups[1].Value switch { "first" or "1st" => "1st", "second" or "2nd" => "2nd", "third" or "3rd" => "3rd", "fourth" or "4th" => "4th", _ => "last" };
            int target = DayIndex(nthDay.Groups[2].Value);
            every = place + ":" + DayNames[target];
            anchor = NextOnOrAfter(from, d => (int)d.DayOfWeek == target && (place == "last" ? d.AddDays(7).Month != d.Month : ((d.Day - 1) / 7) + 1 == place[0] - '0'));
            why = "Every 3rd Friday (1st to 4th, or last) is the same position in the month in Todomark.";
        }
        else if (lastDay.Success && !strict)
        {
            every = "last:day";
            anchor = NextOnOrAfter(from, static d => d.AddDays(1).Day == 1);
            why = "Every last day of the month is last:day in Todomark.";
        }
        else if (yearDay.Success && !strict)
        {
            int month = MonthIndex(yearDay.Groups[1].Value);
            int day = int.Parse(yearDay.Groups[2].Value, CultureInfo.InvariantCulture);
            every = "year";
            anchor = NextOnOrAfter(from, d => d.Month == month && d.Day == day);
            fidelity = TodoImportFidelity.Approximated;
            why = "Every year on a date is a yearly repeat from the next such day.";
        }

        if (every == null || anchor == null)
        {
            dateTokens.Add(PlanningFormatsKit.FormatTag("todoist.date", raw));
            notes.Add(line, "recurrence", TodoImportFidelity.KeptAsText, raw, "@todoist.date", "Todomark cannot express this repeat (a time interval, a fifth weekday, or every! on weekdays); the Todoist text is kept in a tag only.");
            return;
        }

        dateTokens.Add("-> " + Iso(anchor.Value));
        dateTokens.Add("@every=" + every);
        notes.Add(line, strict ? "recurrence-strict" : "recurrence", fidelity, raw, "@every=" + every + " -> " + Iso(anchor.Value), why);
        notes.Add(line, "due", TodoImportFidelity.Approximated, raw, "-> " + Iso(anchor.Value), start != null ? "The export holds the repeat rule and not the next date; the first date is the start date given in the rule." : "The export holds the repeat rule and not the next date, so the first due date is computed from the import day.");
        if (untilIso != null)
        {
            dateTokens.Add("@until=" + untilIso);
            notes.Add(line, "recurrence-end", untilExact ? TodoImportFidelity.Exact : TodoImportFidelity.Approximated, until!, "@until=" + untilIso, untilExact ? "The last day of a repeat is @until: the task is not reopened past it." : "The end of the repeat is a relative or year-less date, turned into a real date as of the import day.");
        }

        if (untilText != null)
        {
            dateTokens.Add(PlanningFormatsKit.FormatTag("todoist.until", untilText));
            notes.Add(line, "recurrence-end", TodoImportFidelity.KeptAsText, untilText, "@todoist.until", "A repeat that ends after a length of time ('for 3 weeks') or at a date Todomark cannot read has no @until; the text is kept in a tag that no tool acts on.");
        }
    }
}
