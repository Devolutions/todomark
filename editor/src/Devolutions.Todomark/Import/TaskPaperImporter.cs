namespace Devolutions.Todomark.Import;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

// TaskPaper outlines: "Name:" projects, "- " tasks, plain lines as notes, indentation as nesting, @tag and @tag(value) anywhere
// in a project or task line. Projects become headings; tags are converted where they stand.
public sealed partial class TaskPaperImporter : ITodoImporter
{
    private const string Ns = "taskpaper";

    private static readonly Dictionary<string, DayOfWeek> Days = new(StringComparer.Ordinal)
    {
        ["monday"] = DayOfWeek.Monday,
        ["mon"] = DayOfWeek.Monday,
        ["tuesday"] = DayOfWeek.Tuesday,
        ["tue"] = DayOfWeek.Tuesday,
        ["wednesday"] = DayOfWeek.Wednesday,
        ["wed"] = DayOfWeek.Wednesday,
        ["thursday"] = DayOfWeek.Thursday,
        ["thu"] = DayOfWeek.Thursday,
        ["friday"] = DayOfWeek.Friday,
        ["fri"] = DayOfWeek.Friday,
        ["saturday"] = DayOfWeek.Saturday,
        ["sat"] = DayOfWeek.Saturday,
        ["sunday"] = DayOfWeek.Sunday,
        ["sun"] = DayOfWeek.Sunday,
    };

    public string Id => "taskpaper";

    public string Name => "TaskPaper";

    public IReadOnlyList<string> Extensions { get; } = [".taskpaper"];

    [GeneratedRegex(@"^(?<name>.*):(?<tail>(?:\s+@[^\s()]+(?:\([^)]*\))?)*)\s*$")]
    private static partial Regex ProjectRegex();

    [GeneratedRegex(@"^.*:\s+@search(?:[\s(]|$)")]
    private static partial Regex SearchRegex();

    [GeneratedRegex(@"\G[\p{L}\p{N}_](?:[\p{L}\p{N}_./-]*[\p{L}\p{N}_])?")]
    private static partial Regex TagNameRegex();

    [GeneratedRegex(@"^(\d{4}-\d{2}-\d{2})(?:[ t]+(.+))?$")]
    private static partial Regex AbsoluteDateRegex();

    [GeneratedRegex(@"^(\d{1,2})(?::(\d{2}))?(?::\d{2})?\s*(am|pm)?$")]
    private static partial Regex TimeRegex();

    [GeneratedRegex(@"^[A-Za-z][\w.-]*::(?:\s|$)")]
    private static partial Regex PropertyRegex();

    [GeneratedRegex(@"^#{1,6}(?:\s|\p{L})")]
    private static partial Regex HeadingLookalikeRegex();

    [GeneratedRegex(@"^\s*- \[.\]")]
    private static partial Regex BoxLineRegex();

    public bool LooksLike(string text)
    {
        int tasks = 0;
        int projects = 0;
        int indented = 0;
        foreach (string raw in TodoParser.Split(text).Lines)
        {
            string line = raw.TrimStart('﻿');
            if (line.Trim().Length == 0)
            {
                continue;
            }

            if (BoxLineRegex().IsMatch(line) || line.StartsWith('#') || line.StartsWith("[", StringComparison.Ordinal))
            {
                return false;
            }

            string body = line.TrimStart();
            if (body.StartsWith("- ", StringComparison.Ordinal))
            {
                tasks++;
            }
            else if (ProjectRegex().IsMatch(body))
            {
                projects++;
            }

            if (line.StartsWith('\t'))
            {
                indented++;
            }
        }

        return tasks > 0 && (projects > 0 || indented > 0);
    }

    public TodoImportResult Import(string text, DateTime now)
    {
        (List<string> source, _) = TodoParser.Split(text);
        Run run = new(now);
        List<Node> roots = Parse(source);
        Writer writer = new(run);
        writer.EmitProjectLevel(roots, 0);
        return new TodoImportResult(writer.Lines, run.Notes);
    }

    private static List<Node> Parse(List<string> source)
    {
        List<Node> roots = [];
        List<Node> stack = [];
        for (int i = 0; i < source.Count; i++)
        {
            string line = i == 0 ? source[i].TrimStart('﻿') : source[i];
            if (TodoParser.IsBlank(line))
            {
                continue;
            }

            (int width, int length) = TodoParser.IndentOf(line);
            string body = line[length..].TrimEnd();
            Node node;
            if (body == "-" || body.StartsWith("- ", StringComparison.Ordinal))
            {
                node = new Node(i + 1, width, Kind.Task, body.Length > 2 ? body[2..].Trim() : string.Empty, string.Empty);
            }
            else if (SearchRegex().IsMatch(body))
            {
                node = new Node(i + 1, width, Kind.Search, body, string.Empty);
            }
            else if (ProjectRegex().Match(body) is { Success: true } project)
            {
                node = new Node(i + 1, width, Kind.Project, project.Groups["name"].Value.Trim(), project.Groups["tail"].Value.Trim());
            }
            else
            {
                node = new Node(i + 1, width, Kind.Note, body, string.Empty);
            }

            while (stack.Count > 0 && stack[^1].Indent >= width)
            {
                stack.RemoveAt(stack.Count - 1);
            }

            (stack.Count > 0 ? stack[^1].Children : roots).Add(node);
            stack.Add(node);
        }

        return roots;
    }

    private static bool TryTime(string raw, out string time)
    {
        time = string.Empty;
        Match m = TimeRegex().Match(raw.Trim());
        if (!m.Success || (!m.Groups[2].Success && !m.Groups[3].Success))
        {
            return false;
        }

        int hour = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        int minute = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
        if (m.Groups[3].Success)
        {
            if (hour is < 1 or > 12)
            {
                return false;
            }

            hour = hour % 12 + (m.Groups[3].Value == "pm" ? 12 : 0);
        }

        if (hour > 23 || minute > 59)
        {
            return false;
        }

        time = hour.ToString("00", CultureInfo.InvariantCulture) + ":" + minute.ToString("00", CultureInfo.InvariantCulture);
        return true;
    }

    // A date TaskPaper wrote (2026-12-20, 2026-12-20 14:30) or one of its relative words (today, tomorrow, a day name).
    private static bool TryDate(string raw, DateTime now, out string date, out string? time, out bool relative)
    {
        date = string.Empty;
        time = null;
        relative = false;
        string value = raw.Trim().ToLowerInvariant();
        Match absolute = AbsoluteDateRegex().Match(value);
        if (absolute.Success)
        {
            if (!DateTime.TryParseExact(absolute.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                return false;
            }

            date = absolute.Groups[1].Value;
            if (absolute.Groups[2].Success)
            {
                if (!TryTime(absolute.Groups[2].Value, out string parsed))
                {
                    return false;
                }

                time = parsed;
            }

            return true;
        }

        int space = value.IndexOf(' ');
        string word = space > 0 ? value[..space] : value;
        DateTime day;
        if (word == "today")
        {
            day = now.Date;
        }
        else if (word == "tomorrow")
        {
            day = now.Date.AddDays(1);
        }
        else if (word == "yesterday")
        {
            day = now.Date.AddDays(-1);
        }
        else if (Days.TryGetValue(word, out DayOfWeek target))
        {
            int delta = ((int)target - (int)now.DayOfWeek + 7) % 7;
            day = now.Date.AddDays(delta == 0 ? 7 : delta);
        }
        else
        {
            return false;
        }

        if (space > 0)
        {
            if (!TryTime(value[(space + 1)..], out string parsed))
            {
                return false;
            }

            time = parsed;
        }

        relative = true;
        date = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return true;
    }

    private static int MatchingParen(string text, int open)
    {
        int depth = 0;
        for (int i = open; i < text.Length; i++)
        {
            if (text[i] == '(')
            {
                depth++;
            }
            else if (text[i] == ')' && --depth == 0)
            {
                return i;
            }
        }

        return -1;
    }

    private static List<TagToken> ScanTags(string text)
    {
        List<TagToken> tags = [];
        int i = 0;
        while (i < text.Length)
        {
            if (text[i] == '@' && (i == 0 || char.IsWhiteSpace(text[i - 1])) && TagNameRegex().Match(text, i + 1) is { Success: true } name)
            {
                int end = i + 1 + name.Length;
                string? value = null;
                if (end < text.Length && text[end] == '(' && MatchingParen(text, end) is int close and > 0)
                {
                    value = text.Substring(end + 1, close - end - 1).Trim();
                    end = close + 1;
                }

                tags.Add(new TagToken(i, end, name.Value, value));
                i = end;
                continue;
            }

            i++;
        }

        return tags;
    }

    private static string Dotted(string name, string? value = null) => "@" + Ns + "." + name + (string.IsNullOrEmpty(value) ? string.Empty : "=" + Quote(value, out _));

    // A value with spaces is quoted; the quoted form can not hold a double quote, so those become single quotes.
    private static string Quote(string value, out bool changed)
    {
        changed = false;
        if (!value.Any(char.IsWhiteSpace))
        {
            return value;
        }

        changed = value.Contains('"', StringComparison.Ordinal);
        return "\"" + value.Replace('"', '\'') + "\"";
    }

    private sealed record TagToken(int Start, int End, string Name, string? Value);

    private enum Kind
    {
        Project,
        Task,
        Note,
        Search,
    }

    private sealed class Node(int line, int indent, Kind kind, string text, string tail)
    {
        public int Line { get; } = line;

        public int Indent { get; } = indent;

        public Kind Kind { get; } = kind;

        public string Text { get; } = text;

        public string Tail { get; } = tail;

        public List<Node> Children { get; } = [];
    }

    private sealed class TaskState
    {
        public bool Done { get; set; }

        public bool Cancelled { get; set; }

        public bool HasDoneMarker { get; set; }

        public bool HasDue { get; set; }

        public bool HasStart { get; set; }

        public bool HasPriority { get; set; }

        public bool HasDay { get; set; }
    }

    private sealed class Run(DateTime now)
    {
        private readonly HashSet<string> seenExact = [];

        public DateTime Now { get; } = now;

        public List<TodoImportNote> Notes { get; } = [];

        public void Add(int line, string feature, TodoImportFidelity fidelity, string source, string result, string why)
        {
            this.Notes.Add(new TodoImportNote(line, feature, fidelity, source, result, why));
        }

        public void Exact(int line, string feature, string source, string result, string why)
        {
            if (this.seenExact.Add(feature))
            {
                this.Add(line, feature, TodoImportFidelity.Exact, source, result, why);
            }
        }
    }

    private sealed class Writer(Run run)
    {
        private readonly List<string> lines = [];
        private bool blankBeforeNext;

        public IReadOnlyList<string> Lines => this.lines;

        // Children of the root or of a project: projects become headings, tasks sit under the nearest heading.
        public void EmitProjectLevel(List<Node> children, int headingLevel)
        {
            string? lastProject = null;
            foreach (Node child in children)
            {
                switch (child.Kind)
                {
                    case Kind.Project:
                        this.EmitHeading(child, headingLevel);
                        lastProject = child.Text;
                        break;
                    case Kind.Task:
                        if (lastProject != null)
                        {
                            run.Add(child.Line, "project", TodoImportFidelity.Approximated, child.Text, "under the heading " + lastProject, "A Todomark section runs until the next heading, so a task that came after a project at the same level now sits under that project.");
                        }

                        this.EmitTask(child, 0, false);
                        break;
                    default:
                        this.EmitStandaloneText(child, headingLevel == 0 ? "the top of the file" : "a project");
                        this.EmitProjectLevel(child.Children, headingLevel);
                        break;
                }
            }
        }

        private void EmitHeading(Node project, int parentLevel)
        {
            int level = Math.Min(parentLevel + 1, 6);
            if (parentLevel + 1 > 6)
            {
                run.Add(project.Line, "nesting", TodoImportFidelity.Approximated, project.Text + ":", new string('#', 6), "Todomark has six heading levels, so a deeper project sits at level six.");
            }

            string name = project.Text.Length == 0 ? "Untitled" : project.Text;
            string text = project.Tail.Length == 0 ? name : name + " " + project.Tail;
            if (project.Tail.Length > 0)
            {
                run.Add(project.Line, "project-tags", TodoImportFidelity.KeptAsText, project.Tail, text, "A heading has no tags in Todomark, so the tags stay in the heading text as written and no tool acts on them.");
            }

            this.Heading(new string('#', level) + " " + text);
            run.Exact(project.Line, "project", project.Text + ":", new string('#', level) + " " + name, "A TaskPaper project (a line ending in a colon) becomes a Todomark heading and its tasks stay under it.");
            this.EmitProjectLevel(project.Children, level);
        }

        private void EmitTask(Node node, int depth, bool asProject)
        {
            string text = asProject && node.Tail.Length > 0 ? node.Text + " " + node.Tail : node.Text;
            (char status, string body) = this.ConvertTask(text, node.Line, asProject);
            this.Add(new string(' ', depth * 4) + "[" + status + "]" + (body.Length == 0 ? string.Empty : " " + body));
            if (depth > 0)
            {
                run.Exact(node.Line, "nesting", node.Text, "indented 4 spaces", "A task indented under a task becomes a subtask, to any depth.");
            }

            foreach (Node child in node.Children)
            {
                switch (child.Kind)
                {
                    case Kind.Task:
                        this.EmitTask(child, depth + 1, false);
                        break;
                    case Kind.Project:
                        run.Add(child.Line, "nesting", TodoImportFidelity.Approximated, child.Text + ":", "subtask with @taskpaper.project", "A project inside a task has no Todomark form (headings are never inside a task), so it becomes a subtask marked with a dotted tag.");
                        this.EmitTask(child, depth + 1, true);
                        break;
                    default:
                        this.EmitDescription(child, depth + 1);
                        break;
                }
            }
        }

        private void EmitDescription(Node note, int depth)
        {
            string indent = new(' ', depth * 4);
            if (note.Kind == Kind.Search)
            {
                run.Add(note.Line, "saved-search", TodoImportFidelity.KeptAsText, note.Text, note.Text, "A TaskPaper saved search can not be turned into a Todomark view (the query languages differ), so the line is kept as text.");
            }
            else if (note.Text.StartsWith('>') || PropertyRegex().IsMatch(note.Text) || TodoParser.IsTaskBody(note.Text, TodoParser.BuiltinStatuses))
            {
                run.Add(note.Line, "note", TodoImportFidelity.Approximated, note.Text, "> " + note.Text, "The note would be read as a subtask, property or log line if written bare, so it is written as a Todomark note line.");
                this.Add(indent + "> " + note.Text);
                this.EmitChildrenAsDescription(note, depth);
                return;
            }
            else
            {
                run.Exact(note.Line, "note", note.Text, indent + note.Text, "A note under a task becomes a description line under it.");
            }

            this.Add(indent + note.Text);
            this.EmitChildrenAsDescription(note, depth);
        }

        private void EmitChildrenAsDescription(Node note, int depth)
        {
            foreach (Node child in note.Children)
            {
                this.EmitDescription(child, depth);
            }
        }

        private void EmitStandaloneText(Node note, string where)
        {
            string text = note.Text;
            if (note.Kind == Kind.Search)
            {
                run.Add(note.Line, "saved-search", TodoImportFidelity.KeptAsText, text, text, "A TaskPaper saved search can not be turned into a Todomark view (the query languages differ), so the line is kept as text.");
            }
            else
            {
                run.Add(note.Line, "note", TodoImportFidelity.Approximated, text, text, "A note at " + where + " has no task to describe, so it is kept as a plain text line.");
            }

            bool risky = HeadingLookalikeRegex().IsMatch(text) || text.StartsWith("---", StringComparison.Ordinal) || TodoParser.IsTaskBody(text, TodoParser.BuiltinStatuses);
            if (risky)
            {
                int space = text.IndexOf(' ');
                text = space < 0 ? "`" + text + "`" : "`" + text[..space] + "`" + text[space..];
            }

            this.Add(text);
            this.blankBeforeNext = true;
        }

        private void Heading(string text)
        {
            if (this.lines.Count > 0 && this.lines[^1].Length > 0)
            {
                this.lines.Add(string.Empty);
            }

            this.blankBeforeNext = false;
            this.lines.Add(text);
        }

        private void Add(string text)
        {
            if (this.blankBeforeNext && this.lines.Count > 0 && this.lines[^1].Length > 0)
            {
                this.lines.Add(string.Empty);
            }

            this.blankBeforeNext = false;
            this.lines.Add(text);
        }

        private (char Status, string Body) ConvertTask(string text, int line, bool asProject)
        {
            TaskState state = new();
            StringBuilder sb = new();
            int pos = 0;
            foreach (TagToken tag in ScanTags(text))
            {
                sb.Append(this.EscapeSegment(text[pos..tag.Start], pos > 0 && !char.IsWhiteSpace(text[pos - 1]), line));
                sb.Append(this.ConvertTag(text[tag.Start..tag.End], tag, state, line));
                pos = tag.End;
            }

            sb.Append(this.EscapeSegment(text[pos..], pos > 0 && !char.IsWhiteSpace(text[pos - 1]), line));
            if (asProject)
            {
                sb.Append(' ').Append(Dotted("project"));
            }

            string body = TodoParser.MultiSpaceRegex().Replace(sb.ToString(), " ").Trim();

            // A lone ! at the end of a line is punctuation in Todomark, so a priority of 1 falls back to its tag twin.
            if (body == "!" || body.EndsWith(" !", StringComparison.Ordinal))
            {
                body = body[..^1] + "@priority=1";
            }

            char status = state.Cancelled ? '~' : state.Done ? 'x' : ' ';
            if (!state.Done && !state.Cancelled)
            {
                run.Exact(line, "status-open", "- task", "[ ]", "A task without @done is an open task in both formats.");
            }

            return (status, body);
        }

        // Wraps text that Todomark would read as a marker but TaskPaper treats as plain words (#word, !!, ~2h, ^abc).
        private string EscapeSegment(string segment, bool glued, int line)
        {
            if (segment.Length == 0)
            {
                return segment;
            }

            int shift = glued ? 1 : 0;
            string probe = (glued ? "x" : string.Empty) + segment + " zz";
            List<TodoMarker> hits = TodoParser.ParseMarkers(probe).Where(m => m.Start >= shift && m.End <= shift + segment.Length).ToList();
            foreach (TodoMarker link in hits.Where(static m => m.Type == TodoMarkerType.Link))
            {
                run.Exact(line, "link", link.Raw, link.Raw, "A URL stays in the text and Todomark recognises it as a link.");
            }

            foreach (TodoMarker hit in hits.Where(static m => m.Type != TodoMarkerType.Link).OrderByDescending(static m => m.Start))
            {
                int start = hit.Start - shift;
                int end = hit.End - shift;
                string raw = segment[start..end];
                string why = raw[0] == '#'
                    ? "In TaskPaper a #word is plain text; in Todomark it would assign a person, so it is wrapped in backticks to stay text."
                    : "This text looks like a Todomark marker but is plain text in TaskPaper, so it is wrapped in backticks to stay text.";
                run.Add(line, raw[0] == '#' ? "hashtag" : "marker-clash", TodoImportFidelity.Approximated, raw, "`" + raw + "`", why);
                segment = segment[..start] + "`" + raw + "`" + segment[end..];
            }

            return segment;
        }

        private string ConvertTag(string raw, TagToken tag, TaskState state, int line)
        {
            string value = tag.Value ?? string.Empty;
            switch (tag.Name.ToLowerInvariant())
            {
                case "done":
                    return this.Done(raw, tag, state, line);
                case "cancelled" or "canceled":
                    state.Cancelled = true;
                    run.Add(line, "status-cancelled", TodoImportFidelity.Approximated, raw, "[~]", "TaskPaper has no cancelled state; the common @cancelled tag becomes the Todomark dropped status.");
                    return this.CloseDate(raw, value, state, line);
                case "due":
                    return this.DateTag(raw, value, "due", "->", "due-time", state.HasDue, () => state.HasDue = true, line);
                case "start":
                    return this.DateTag(raw, value, "start", "<-", "start-time", state.HasStart, () => state.HasStart = true, line);
                case "priority":
                    return this.Priority(raw, value, state, line);
                case "today":
                    return this.Today(raw, state, line);
                case "flag":
                    run.Add(line, "flag", TodoImportFidelity.KeptAsText, raw, Dotted("flag"), "Todomark has no flag; the tag is kept as a dotted tag that no tool acts on.");
                    return Dotted("flag");
                case "parallel" or "autodone":
                    string behaviour = Dotted(tag.Name.ToLowerInvariant());
                    run.Add(line, tag.Name.ToLowerInvariant(), TodoImportFidelity.KeptAsText, raw, behaviour, "TaskPaper acts on this tag itself; Todomark has no such behaviour, so it is kept as a dotted tag.");
                    return behaviour;
                default:
                    return this.Generic(raw, tag, line);
            }
        }

        private string Done(string raw, TagToken tag, TaskState state, int line)
        {
            state.Done = true;
            run.Exact(line, "status-done", raw, "[x]", "A task with @done is closed in both formats.");
            return this.CloseDate(raw, tag.Value ?? string.Empty, state, line);
        }

        // The date inside @done(...) or @cancelled(...) becomes the reserved @done tag; no date adds nothing.
        private string CloseDate(string raw, string value, TaskState state, int line)
        {
            if (value.Length == 0)
            {
                return string.Empty;
            }

            if (state.HasDoneMarker || !TryDate(value, run.Now, out string date, out string? time, out bool relative))
            {
                string tag = Dotted("done", value);
                run.Add(line, "completed-date", TodoImportFidelity.KeptAsText, raw, tag, state.HasDoneMarker ? "The task already has a closing date, and Todomark keeps one." : "The value is not a date Todomark can read, so it is kept as a dotted tag.");
                return tag;
            }

            state.HasDoneMarker = true;
            string result = "@done=" + date + (time == null ? string.Empty : "T" + time);
            if (relative)
            {
                run.Add(line, "completed-date", TodoImportFidelity.Approximated, raw, result, "A relative word was turned into the date of the import day.");
            }
            else
            {
                run.Exact(line, "completed-date", raw, result, "The closing date and time become the reserved @done tag.");
            }

            return result;
        }

        private string DateTag(string raw, string value, string feature, string arrow, string timeFeature, bool seen, Action markSeen, int line)
        {
            if (seen || !TryDate(value, run.Now, out string date, out string? time, out bool relative))
            {
                string tag = Dotted(feature, value);
                run.Add(line, feature, TodoImportFidelity.KeptAsText, raw, tag, seen ? "The task already has this date, and Todomark keeps one." : "The value is not a date Todomark can read, so it is kept as a dotted tag.");
                return tag;
            }

            markSeen();
            string marker = arrow + " " + date;
            if (relative)
            {
                run.Add(line, feature, TodoImportFidelity.Approximated, raw, marker, "A relative word (today, tomorrow, a day name) was turned into a fixed date on the import day.");
            }
            else
            {
                run.Exact(line, feature, raw, marker, feature == "due" ? "A due date is one date per task in both formats." : "A start date is the Todomark start date: hidden from Today until then.");
            }

            if (time == null)
            {
                return marker;
            }

            if (feature == "due" && TodoPlanning.IsValidReservedValue("at", time))
            {
                run.Exact(line, timeFeature, raw, "@at=" + time, "A time of day is @at, the time on the due date.");
                return marker + " @at=" + time;
            }

            string timeTag = Dotted(timeFeature, time);
            run.Add(line, timeFeature, TodoImportFidelity.KeptAsText, raw, timeTag, "Todomark has one time of day, on the due date, so the time of a start date is kept as a dotted tag that no tool acts on.");
            return marker + " " + timeTag;
        }

        private string Priority(string raw, string value, TaskState state, int line)
        {
            int level = value.ToLowerInvariant() switch { "high" => 3, "medium" => 2, "low" => 1, _ => 0 };
            if (level == 0 || state.HasPriority)
            {
                string tag = Dotted("priority", value);
                run.Add(line, "priority-levels", TodoImportFidelity.KeptAsText, raw, tag, state.HasPriority ? "The task already has a priority, and Todomark keeps one." : "TaskPaper does not say whether 1 is the highest or the lowest, so a number is kept as a dotted tag instead of guessing.");
                return tag;
            }

            state.HasPriority = true;
            string marker = new('!', level);
            run.Exact(line, "priority", raw, marker, "The words high, medium and low become the three Todomark priority levels.");
            return marker;
        }

        private string Today(string raw, TaskState state, int line)
        {
            if (state.HasDay)
            {
                return Dotted("today");
            }

            state.HasDay = true;
            string marker = "@day=" + run.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            run.Add(line, "planned-day", TodoImportFidelity.Approximated, raw, marker, "@today has no date; Todomark plans a task for a day, so it gets the day of the import, and it will not follow later days.");
            return marker;
        }

        private string Generic(string raw, TagToken tag, int line)
        {
            if (TodoPlanning.IsReservedTag(tag.Name) && TodoPlanning.IsValidReservedValue(tag.Name, tag.Value))
            {
                string renamed = Dotted(tag.Name, tag.Value);
                run.Add(line, "tag", TodoImportFidelity.Approximated, raw, renamed, "Todomark would read this tag name and value as its own, so the tag is renamed with the taskpaper prefix.");
                return renamed;
            }

            if (string.IsNullOrEmpty(tag.Value))
            {
                run.Exact(line, "tag", raw, "@" + tag.Name, "A TaskPaper tag without a value is an ordinary Todomark tag.");
                return "@" + tag.Name;
            }

            string value = Quote(tag.Value, out bool changed);
            string result = "@" + tag.Name + "=" + value;
            if (changed)
            {
                run.Add(line, "tag-value", TodoImportFidelity.Approximated, raw, result, "A quoted Todomark tag value can not hold a double quote, so the quotes inside it became single quotes.");
            }
            else
            {
                run.Exact(line, "tag-value", raw, result, "@tag(value) becomes @tag=value, quoted when the value has spaces.");
            }

            return result;
        }
    }
}
