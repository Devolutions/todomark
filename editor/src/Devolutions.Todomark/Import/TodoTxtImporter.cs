namespace Devolutions.Todomark.Import;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

// Gina Trapani's todo.txt (and done.txt). One source line is one task; priority, dates and the "x" mark come first, the rest
// is free text whose +project, @context and key:value tokens are converted where they stand.
public sealed partial class TodoTxtImporter : ITodoImporter
{
    private const string Ns = "todotxt";

    // Tag names Todomark reserves: a todo.txt @context with one of these names must not become the reserved tag.

    public string Id => "todotxt";

    public string Name => "todo.txt";

    public IReadOnlyList<string> Extensions { get; } = [".todo.txt", "todo.txt", "done.txt"];

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$")]
    private static partial Regex DateShapeRegex();

    [GeneratedRegex(@"^(\d{4}-\d{2}-\d{2})T(\d{2}:\d{2})$")]
    private static partial Regex DateTimeRegex();

    [GeneratedRegex(@"^\(([A-Z])\)(?:\s+|$)")]
    private static partial Regex PriorityRegex();

    [GeneratedRegex(@"^\([A-Z]\)\S")]
    private static partial Regex GluedPriorityRegex();

    [GeneratedRegex(@"^([A-Za-z][\w-]*):(\S+)$")]
    private static partial Regex KeyValueRegex();

    [GeneratedRegex(@"^id:([^\s:]+)$", RegexOptions.IgnoreCase)]
    private static partial Regex IdTokenRegex();

    [GeneratedRegex(@"^[\p{L}\p{N}_](?:[\p{L}\p{N}_.-]*[\p{L}\p{N}_])?$")]
    private static partial Regex NameRegex();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_-]{1,31}$")]
    private static partial Regex IdValueRegex();

    [GeneratedRegex(@"^(\+?)(\d+)([dwmyb])$", RegexOptions.IgnoreCase)]
    private static partial Regex RecurrenceRegex();

    [GeneratedRegex(@"(^|\s)([+@]\S+|[A-Za-z]\w*:[^\s:/]\S*)")]
    private static partial Regex SignalTokenRegex();

    public bool LooksLike(string text)
    {
        int lines = 0;
        int signals = 0;
        foreach (string raw in TodoParser.Split(text).Lines)
        {
            string line = raw.TrimStart('\uFEFF');
            if (line.Trim().Length == 0)
            {
                continue;
            }

            // Boxes, headings, dashes and indentation belong to Todomark, Markdown and TaskPaper.
            if (char.IsWhiteSpace(line[0]) || line[0] is '[' or '#' or '>' || line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("---", StringComparison.Ordinal))
            {
                return false;
            }

            lines++;
            bool signal = PriorityRegex().IsMatch(line)
                || SignalTokenRegex().IsMatch(line)
                || (line.StartsWith("x ", StringComparison.Ordinal) && line.Length > 12 && DateShapeRegex().IsMatch(line.Substring(2, 10)))
                || (line.Length > 10 && DateShapeRegex().IsMatch(line[..10]));
            if (signal)
            {
                signals++;
            }
        }

        return lines > 0 && signals * 2 >= lines;
    }

    public TodoImportResult Import(string text, DateTime now)
    {
        (List<string> source, _) = TodoParser.Split(text);
        Run run = new();
        foreach (string line in source)
        {
            run.RegisterIds(line);
        }

        run.AssignIds();
        List<string> lines = [];
        for (int i = 0; i < source.Count; i++)
        {
            string? converted = ConvertLine(source[i], i + 1, run);
            if (converted != null)
            {
                lines.Add(converted);
            }
        }

        return new TodoImportResult(lines, run.Notes);
    }

    private static string[] Tokens(string line) => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private static bool IsDate(string value) => DateShapeRegex().IsMatch(value) && DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    private static string Dotted(string name, string? value = null) => "@" + Ns + "." + name + (value == null ? string.Empty : "=" + value);

    private static string? TakeDate(ref string rest)
    {
        string[] parts = rest.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || !IsDate(parts[0]))
        {
            return null;
        }

        rest = parts.Length > 1 ? parts[1].TrimStart() : string.Empty;
        return parts[0];
    }

    private static string? ConvertLine(string raw, int lineNumber, Run run)
    {
        string line = raw.TrimStart('\uFEFF').Trim();
        if (line.Length == 0)
        {
            return null;
        }

        string rest = line;
        bool closed = false;
        if (rest.Length >= 2 && rest[0] == 'x' && char.IsWhiteSpace(rest[1]))
        {
            closed = true;
            rest = rest[1..].TrimStart();
        }

        LineState state = new(lineNumber, closed);
        Match priority = PriorityRegex().Match(rest);
        if (priority.Success)
        {
            state.Letter = priority.Groups[1].Value[0];
            rest = rest[priority.Length..];
        }
        else if (!closed && GluedPriorityRegex().IsMatch(rest))
        {
            string glued = rest[..3];
            run.Add(lineNumber, "priority", TodoImportFidelity.KeptAsText, glued, glued, "todo.txt only reads a priority that is followed by a space, so this stays plain text.");
        }

        string? completed = null;
        string? created = null;
        string? first = TakeDate(ref rest);
        if (closed)
        {
            completed = first;
            created = completed == null ? null : TakeDate(ref rest);
        }
        else
        {
            created = first;
        }

        run.Exact(lineNumber, closed ? "status-done" : "status-open", closed ? "x " : "(no x)", closed ? "[x]" : "[ ]", closed ? "A leading x is a closed task in both formats." : "A line without a leading x is an open task in both formats.");
        List<Piece> pieces = [];
        bool hasText = false;
        foreach (string token in Tokens(rest))
        {
            string[]? replaced = ConvertToken(token, state, run);
            if (replaced == null)
            {
                pieces.Add(new Piece(token, true));
                hasText = true;
            }
            else
            {
                hasText |= replaced.Any(static r => r.StartsWith('`'));
                pieces.AddRange(replaced.Select(static r => new Piece(r, false)));
            }
        }

        AddPriority(state, run, pieces);
        if (completed != null)
        {
            if (created == null)
            {
                run.Add(lineNumber, "completed-date", TodoImportFidelity.Approximated, completed, "@done=" + completed, "A single date after the x could be a creation date; it is read as the completion date, as most todo.txt tools write it.");
            }
            else
            {
                run.Exact(lineNumber, "completed-date", completed, "@done=" + completed, "The completion date is what Todomark keeps in the reserved @done tag.");
            }

            pieces.Add(new Piece("@done=" + completed, false));
        }

        if (created != null)
        {
            if (TodoPlanning.IsValidReservedValue("created", created))
            {
                run.Exact(lineNumber, "created-date", created, "@created=" + created, "The creation date is the reserved @created tag.");
                pieces.Add(new Piece("@created=" + created, false));
            }
            else
            {
                run.Add(lineNumber, "created-date", TodoImportFidelity.KeptAsText, created, Dotted("created", created), "This creation date is not a real date, so it is kept as a dotted tag that no tool acts on.");
                pieces.Add(new Piece(Dotted("created", created), false));
            }
        }

        for (int i = 0; i < pieces.Count; i++)
        {
            if (pieces[i].Pass && NeedsEscape(pieces, i))
            {
                string token = pieces[i].Text;
                string why = token[0] == '#'
                    ? "In todo.txt a #word is plain text; in Todomark it would assign a person, so it is wrapped in backticks to stay text."
                    : "This text looks like a Todomark marker but is plain text in todo.txt, so it is wrapped in backticks to stay text.";
                run.Add(lineNumber, token[0] == '#' ? "hashtag" : "marker-clash", TodoImportFidelity.Approximated, token, "`" + token + "`", why);
                pieces[i] = new Piece("`" + token + "`", false);
            }
        }

        // A lone ! at the end of a line is punctuation in Todomark, so a priority of 1 falls back to its tag twin.
        if (pieces.Count > 0 && pieces[^1].Text == "!")
        {
            pieces[^1] = new Piece("@priority=1", false);
        }

        string body = string.Join(' ', pieces.Select(static p => p.Text));
        if (!hasText)
        {
            run.Add(lineNumber, "empty-title", TodoImportFidelity.Approximated, line, "[" + (closed ? 'x' : ' ') + "] " + body, "The line has no text of its own, only metadata, so the task has no title.");
        }

        return "[" + (closed ? 'x' : ' ') + "]" + (body.Length == 0 ? string.Empty : " " + body);
    }

    private static void AddPriority(LineState state, Run run, List<Piece> pieces)
    {
        if (state.Letter == null)
        {
            return;
        }

        char letter = state.Letter.Value;
        string source = state.FromKey ? "pri:" + letter : "(" + letter + ")";
        int level = letter switch { 'A' => 3, 'B' => 2, 'C' => 1, _ => 0 };
        if (level > 0)
        {
            string marker = new('!', level);
            run.Exact(state.Line, "priority", source, marker, "(A), (B) and (C) become the three Todomark levels !!!, !! and !.");
            pieces.Add(new Piece(marker, false));
            return;
        }

        string tag = Dotted("priority", letter.ToString());
        run.Add(state.Line, "priority-levels", TodoImportFidelity.Approximated, source, tag, "Todomark has three priority levels; D to Z have no equivalent, so the letter is kept as a dotted tag and the task is not marked important.");
        pieces.Add(new Piece(tag, false));
    }

    // True when the plain token, read with the token after it, would start a Todomark marker (a link is fine).
    private static bool NeedsEscape(List<Piece> pieces, int index)
    {
        string token = pieces[index].Text;
        if (token.Contains('`', StringComparison.Ordinal))
        {
            return false;
        }

        string probe = token + " " + (index + 1 < pieces.Count ? pieces[index + 1].Text : "zz");
        return TodoParser.ParseMarkers(probe).Any(static m => m.Start == 0 && m.Type != TodoMarkerType.Link);
    }

    private static bool IsLink(string token)
    {
        List<TodoMarker> markers = TodoParser.ParseMarkers(token);
        return markers.Count == 1 && markers[0].Type == TodoMarkerType.Link && markers[0].Start == 0 && markers[0].End == token.Length;
    }

    private static string[]? ConvertToken(string token, LineState state, Run run)
    {
        if (IsLink(token))
        {
            run.Exact(state.Line, "link", token, token, "A URL stays in the text and Todomark recognises it as a link.");
            return null;
        }

        if (token.Length > 1 && token[0] == '+')
        {
            return Project(token, state, run);
        }

        if (token.Length > 1 && token[0] == '@')
        {
            return Context(token, state, run);
        }

        Match pair = KeyValueRegex().Match(token);
        return pair.Success ? Extension(pair.Groups[1].Value, pair.Groups[2].Value, token, state, run) : null;
    }

    private static string[] Project(string token, LineState state, Run run)
    {
        string name = token[1..];
        if (!NameRegex().IsMatch(name))
        {
            run.Add(state.Line, "project", TodoImportFidelity.KeptAsText, token, "`" + token + "`", "The project name has characters a Todomark name can not hold, so it is kept as plain text.");
            return ["`" + token + "`"];
        }

        if (!state.Projects.Add(name))
        {
            run.Add(state.Line, "project", TodoImportFidelity.Approximated, token, string.Empty, "The same project is written twice on this task, so it is kept once.");
            return [];
        }

        if (state.Projects.Count == 1)
        {
            run.Exact(state.Line, "project", token, "@@" + name, "The first +project becomes the Todomark category.");
            return ["@@" + name];
        }

        string tag = Dotted("project", name);
        run.Add(state.Line, "project", TodoImportFidelity.KeptAsText, token, tag, "A task has one category in Todomark; the extra project is kept as a dotted tag that no tool acts on.");
        return [tag];
    }

    private static string[] Context(string token, LineState state, Run run)
    {
        string name = token[1..];
        if (!NameRegex().IsMatch(name))
        {
            run.Add(state.Line, "context", TodoImportFidelity.KeptAsText, token, "`" + token + "`", "The context name has characters a Todomark name can not hold, so it is kept as plain text.");
            return ["`" + token + "`"];
        }

        if (!state.Contexts.Add(name))
        {
            run.Add(state.Line, "context", TodoImportFidelity.Approximated, token, string.Empty, "The same context is written twice on this task, so it is kept once.");
            return [];
        }

        if (TodoPlanning.IsReservedTag(name) && TodoPlanning.IsValidReservedValue(name, null))
        {
            string tag = Dotted(name);
            run.Add(state.Line, "context", TodoImportFidelity.Approximated, token, tag, "Todomark holds this tag name for a later draft, so the context is renamed with the todotxt prefix.");
            return [tag];
        }

        run.Exact(state.Line, "context", token, token, "An @context is an ordinary Todomark tag.");
        return [token];
    }

    private static string[] Extension(string key, string value, string token, LineState state, Run run)
    {
        switch (key.ToLowerInvariant())
        {
            case "due":
                return DateKey(token, value, "due", "->", "due-time", ref state.HasDue, state, run);
            case "t":
                return DateKey(token, value, "start", "<-", "start-time", ref state.HasStart, state, run);
            case "rec":
                return Recurrence(token, value, state, run);
            case "h":
                run.Add(state.Line, "hidden", TodoImportFidelity.KeptAsText, token, Dotted("h", value), "Todomark has no hidden flag, so the task stays visible and the value is kept as a dotted tag.");
                return [Dotted("h", value)];
            case "id":
                return IdKey(token, value, state, run);
            case "dep":
                return DepKey(token, value, state, run);
            case "pri":
                return PriKey(token, value, state, run);
            default:
                string tag = Dotted(key, value);
                run.Add(state.Line, "tag-value", TodoImportFidelity.KeptAsText, token, tag, "Todomark has no key:value pairs on a task line, so the pair is kept as a dotted tag that no tool acts on.");
                return [tag];
        }
    }

    private static string[] DateKey(string token, string value, string feature, string arrow, string timeFeature, ref bool seen, LineState state, Run run)
    {
        Match withTime = DateTimeRegex().Match(value);
        string date = withTime.Success ? withTime.Groups[1].Value : value;
        if (IsDate(date) && !seen)
        {
            seen = true;
            string marker = arrow + " " + date;
            run.Exact(state.Line, feature, token, marker, feature == "due" ? "A due date is one yyyy-mm-dd date in both formats." : "A threshold date is the Todomark start date: hidden from Today until then.");
            if (!withTime.Success)
            {
                return [marker];
            }

            string time = Dotted(timeFeature, withTime.Groups[2].Value);
            run.Add(state.Line, timeFeature, TodoImportFidelity.KeptAsText, value, time, "Todomark dates have no time of day, so the time is kept as a dotted tag that no tool acts on.");
            return [marker, time];
        }

        string tag = Dotted(feature == "start" ? "t" : feature, value);
        run.Add(state.Line, feature, TodoImportFidelity.KeptAsText, token, tag, seen ? "The task already has this date, and Todomark keeps one." : "The value is not a yyyy-mm-dd date, so Todomark can not plan it.");
        return [tag];
    }

    private static string[] Recurrence(string token, string value, LineState state, Run run)
    {
        Match m = RecurrenceRegex().Match(value);
        int n = m.Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
        if (!m.Success || n == 0 || state.HasRec)
        {
            string tag = Dotted("rec", value);
            run.Add(state.Line, "recurrence", TodoImportFidelity.KeptAsText, token, tag, state.HasRec ? "The task already has a repeat rule, and Todomark keeps one." : "This repeat rule has a shape Todomark does not know, so it is kept as a dotted tag.");
            return [tag];
        }

        state.HasRec = true;
        bool strict = m.Groups[1].Value == "+";
        char unit = char.ToLowerInvariant(m.Groups[3].Value[0]);
        if (state.Closed)
        {
            run.Add(state.Line, "recurrence-history", TodoImportFidelity.Approximated, token, "closed task with @every", "todo.txt writes one closed copy per occurrence; Todomark would hold one open line, so this closed copy keeps the rule and nothing reopens it.");
        }

        if (unit == 'b')
        {
            if (strict && n == 1)
            {
                run.Add(state.Line, "recurrence-strict", TodoImportFidelity.Approximated, token, "@every=weekday", "Todomark counts from the old due date like todo.txt, but skips occurrences already missed instead of moving one step.");
                return ["@every=weekday"];
            }

            string tag = Dotted("rec", value);
            run.Add(state.Line, "recurrence", TodoImportFidelity.KeptAsText, token, tag, "Todomark can repeat on every weekday only, not after a number of business days, so the rule is kept as a dotted tag.");
            return [tag];
        }

        string name = unit switch { 'd' => "day", 'w' => "week", 'm' => "month", _ => "year" };
        string plural = n == 1 ? name : n.ToString(CultureInfo.InvariantCulture) + name + "s";
        if (strict)
        {
            string rule = "@every=" + plural;
            run.Add(state.Line, "recurrence-strict", TodoImportFidelity.Approximated, token, rule, "Todomark counts from the old due date like todo.txt, but skips occurrences already missed instead of moving one step.");
            return [rule];
        }

        string after = "@every=after:" + n.ToString(CultureInfo.InvariantCulture) + name + (n == 1 ? string.Empty : "s");
        run.Exact(state.Line, "recurrence", token, after, "Both formats count the next date from the day the task is closed.");
        return [after];
    }

    private static string[] IdKey(string token, string value, LineState state, Run run)
    {
        if (state.HasId)
        {
            string tag = Dotted("id", value);
            run.Add(state.Line, "id", TodoImportFidelity.KeptAsText, token, tag, "A task is known by one id in Todomark, so the second id is kept as a dotted tag.");
            return [tag];
        }

        state.HasId = true;
        string mapped = run.MapId(value);
        if (mapped == value)
        {
            run.Exact(state.Line, "id", token, "^" + mapped, "An id: value becomes the ^id handle other tasks can depend on.");
        }
        else
        {
            run.Add(state.Line, "id", TodoImportFidelity.Approximated, token, "^" + mapped, "A Todomark id is 2 to 32 letters, digits, - or _, so this id was rewritten (and every dep: that points to it).");
        }

        return ["^" + mapped];
    }

    private static string[] DepKey(string token, string value, LineState state, Run run)
    {
        List<string> markers = [];
        foreach (string part in value.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            string mapped = run.MapId(part);
            markers.Add("<< ^" + mapped);
            if (mapped == part)
            {
                run.Exact(state.Line, "dependency", token, "<< ^" + mapped, "dep: becomes << ^id: blocked until that task is closed.");
            }
            else
            {
                run.Add(state.Line, "dependency", TodoImportFidelity.Approximated, token, "<< ^" + mapped, "The id was rewritten to fit Todomark's 2 to 32 letters, digits, - or _, and so was the id: it points to.");
            }
        }

        return [.. markers];
    }

    private static string[] PriKey(string token, string value, LineState state, Run run)
    {
        if (value.Length == 1 && value[0] is >= 'A' and <= 'Z' && state.Letter == null)
        {
            state.Letter = value[0];
            state.FromKey = true;
            return [];
        }

        string tag = Dotted("pri", value);
        run.Add(state.Line, "priority", TodoImportFidelity.KeptAsText, token, tag, state.Letter == null ? "pri: is not a letter from A to Z, so it is kept as a dotted tag." : "The task already has a priority, and Todomark keeps one.");
        return [tag];
    }

    private sealed record Piece(string Text, bool Pass);

    private sealed class LineState(int line, bool closed)
    {
        public int Line { get; } = line;

        public bool Closed { get; } = closed;

        public char? Letter { get; set; }

        public bool FromKey { get; set; }

        public bool HasId { get; set; }

        public bool HasRec { get; set; }

        public bool HasDue;

        public bool HasStart;

        public HashSet<string> Projects { get; } = new(StringComparer.OrdinalIgnoreCase);

        public HashSet<string> Contexts { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class Run
    {
        private readonly HashSet<string> seenExact = [];
        private readonly List<string> idValues = [];
        private readonly Dictionary<string, string> idMap = new(StringComparer.Ordinal);
        private readonly HashSet<string> usedIds = new(StringComparer.OrdinalIgnoreCase);

        public List<TodoImportNote> Notes { get; } = [];

        public void Add(int line, string feature, TodoImportFidelity fidelity, string source, string result, string why)
        {
            this.Notes.Add(new TodoImportNote(line, feature, fidelity, source, result, why));
        }

        public void Exact(int line, string feature, string source, string result, string why)
        {
            if (why.Length > 0 && this.seenExact.Add(feature))
            {
                this.Add(line, feature, TodoImportFidelity.Exact, source, result, why);
            }
        }

        public void RegisterIds(string line)
        {
            foreach (string token in Tokens(line))
            {
                Match m = IdTokenRegex().Match(token);
                if (m.Success)
                {
                    this.idValues.Add(m.Groups[1].Value);
                }
            }
        }

        // Ids that already fit are kept first, so a rewritten id can never take one of them.
        public void AssignIds()
        {
            foreach (string value in this.idValues.Where(static v => IdValueRegex().IsMatch(v)))
            {
                this.MapId(value);
            }

            foreach (string value in this.idValues)
            {
                this.MapId(value);
            }
        }

        public string MapId(string value)
        {
            if (this.idMap.TryGetValue(value, out string? mapped))
            {
                return mapped;
            }

            string result = IdValueRegex().IsMatch(value) ? value : this.Generate(value);
            this.usedIds.Add(result);
            this.idMap[value] = result;
            return result;
        }

        private string Generate(string value)
        {
            string core = new([.. value.Where(char.IsAsciiLetterOrDigit)]);
            string baseId = ("t" + core).PadRight(2, 'x');
            if (baseId.Length > 8)
            {
                baseId = baseId[..8];
            }

            string candidate = baseId;
            for (int n = 2; this.usedIds.Contains(candidate); n++)
            {
                string suffix = n.ToString(CultureInfo.InvariantCulture);
                candidate = baseId[..Math.Min(baseId.Length, 8 - suffix.Length)] + suffix;
            }

            return candidate;
        }
    }
}
