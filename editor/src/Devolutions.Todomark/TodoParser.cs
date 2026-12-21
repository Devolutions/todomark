namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

public static partial class TodoParser
{
    public static readonly IReadOnlyList<TodoStatus> BuiltinStatuses =
    [
        new(' ', "todo", TodoStatusKind.Open),
        new('-', "doing", TodoStatusKind.Active),
        new('x', "done", TodoStatusKind.Closed),
        new('?', "review", TodoStatusKind.Active),
        new('!', "blocked", TodoStatusKind.Active),
        new('>', "waiting", TodoStatusKind.Active),
        new('~', "won't do", TodoStatusKind.Closed),
    ];

    // Read-only aliases: accepted when reading, never offered when choosing a status.
    private static readonly Dictionary<char, char> Aliases = new() { ['X'] = 'x', ['@'] = '-' };

    // Month 01-12, day 01-31 (the day must also exist in its month, checked after the match), ISO week 01-53.
    private const string MonthPattern = "(?:0[1-9]|1[0-2])";
    private const string DayPattern = "(?:0[1-9]|[12][0-9]|3[01])";
    private const string WeekPattern = "(?:0[1-9]|[1-4][0-9]|5[0-3])";
    private const string DuePattern = "[0-9]{4}(?:[-/]W" + WeekPattern + "|[-/]" + MonthPattern + "(?:[-/]" + DayPattern + ")?)?";
    private const string StartPattern = "[0-9]{4}[-/]" + MonthPattern + "[-/]" + DayPattern;

    // An id: 2 to 32 letters, digits, - or _, starting with a letter or a digit.
    private const string IdPattern = "[A-Za-z0-9][A-Za-z0-9_-]{1,31}";

    // "#Next" reads like "# Next", as in the original Markdown. Only a letter may follow the "#"s directly, so
    // "#+TITLE" (Org), "#1" and "#!" stay text.
    [GeneratedRegex(@"^(#{1,6})(?: +(\S.*)|(\p{L}.*))$")]
    private static partial Regex HeadingRegex();

    // The box, then spaces or a tab, or the end of the line. A writer writes one space; a reader also takes a tab, and a
    // missing space unless a ( [ ] or : follows, which makes "[x](link)" and "[a]: note" text.
    [GeneratedRegex(@"^\[(.)\](?:[ \t]+|(?=$)|(?![(\[\]:]))(.*)")]
    public static partial Regex TaskRegex();

    // A name: letters, digits, _ - . ; it starts with a letter, a digit or _ and never ends with . or - (those stay text).
    // A tag name may also hold / inside (@project/alpha).
    [GeneratedRegex(@"(^|\s)(\[\[[^\]\r\n]+?\]\]|[a-z][a-z0-9+.-]*://\S+|(?:mailto|tel|sms|urn|magnet|rdm):[^\s/]\S*|@@[\p{L}\p{N}_](?:[\p{L}\p{N}_.-]*[\p{L}\p{N}_])?|@[\p{L}\p{N}_](?:[\p{L}\p{N}_./-]*[\p{L}\p{N}_])?(?:=(?:""[^""]*""|\S+))?|#\p{L}(?:[\p{L}\p{N}_.-]*[\p{L}\p{N}_])?|!{1,3}(?=\s|$)|->\s?" + DuePattern + @"(?=\s|$)|<-\s?" + StartPattern + @"(?=\s|$)|<<\s?\^" + IdPattern + @"(?=\s|$)|~\d+(?:\.\d+)?[mhd](?=\s|$)|\^" + IdPattern + @"(?=\s|$))", RegexOptions.IgnoreCase)]
    private static partial Regex MarkerRegex();

    // The name runs to the kind at the end, so it may hold spaces: "status ~ won't do closed".
    [GeneratedRegex(@"^status\s(.)\s+(\S.*?)(?:\s+(open|active|closed))?\s*$")]
    private static partial Regex StatusLineRegex();

    [GeneratedRegex(@"^[a-z][a-z0-9.-]*(?:[ :]|$)")]
    private static partial Regex HeaderKeyRegex();

    [GeneratedRegex(@"^view\s+(.+?)\s+=\s+(.*?)\s*$")]
    private static partial Regex ViewLineRegex();

    [GeneratedRegex(@"^set\s+([a-z][a-z0-9.\-]*)\s*=\s*(.*?)\s*$")]
    internal static partial Regex SetLineRegex();

    [GeneratedRegex(@"^section\s+(.+)\s+=\s*(.*?)\s*$")]
    internal static partial Regex SectionLineRegex();

    [GeneratedRegex(@"^(lanes|archive|weekstart)\s+(.*?)\s*$")]
    internal static partial Regex OldSettingLineRegex();

    [GeneratedRegex("^" + DuePattern + "$", RegexOptions.IgnoreCase)]
    private static partial Regex DueValueRegex();

    [GeneratedRegex("^" + StartPattern + "$")]
    private static partial Regex StartValueRegex();

    [GeneratedRegex(@"^\d+(?:\.\d+)?[mhd]$", RegexOptions.IgnoreCase)]
    private static partial Regex EstimateValueRegex();

    [GeneratedRegex("^" + IdPattern + "$")]
    private static partial Regex IdValueRegex();

    [GeneratedRegex(@"^[\p{L}\p{N}_](?:[\p{L}\p{N}_.-]*[\p{L}\p{N}_])?$")]
    private static partial Regex NameValueRegex();

    [GeneratedRegex(@"^\p{L}(?:[\p{L}\p{N}_.-]*[\p{L}\p{N}_])?$")]
    private static partial Regex PersonValueRegex();

    [GeneratedRegex(@"^(\d{4}-\d{2}-\d{2})\s+([^:]+):\s?(.*)$")]
    private static partial Regex NoteRegex();

    [GeneratedRegex(@"^([A-Za-z][\w.-]*)::(?:\s(.*)|$)")]
    private static partial Regex PropertyRegex();

    [GeneratedRegex(@"\s{2,}")]
    public static partial Regex MultiSpaceRegex();

    public static (List<string> Lines, string Eol) Split(string text)
    {
        string eol = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        return (text.Split('\n').Select(static l => l.EndsWith('\r') ? l[..^1] : l).ToList(), eol);
    }

    public static (int Width, int Length) IndentOf(string line)
    {
        int width = 0;
        int i = 0;
        for (; i < line.Length; i++)
        {
            if (line[i] == ' ')
            {
                width += 1;
            }
            else if (line[i] == '\t')
            {
                width += 4;
            }
            else
            {
                break;
            }
        }

        return (width, i);
    }

    public static bool IsBlank(string line) => string.IsNullOrWhiteSpace(line);

    // A box is a task when its character is built in or declared, or is neither a letter nor a digit: [1] and [a] are text.
    public static bool IsTaskBody(string body, IReadOnlyList<TodoStatus> table)
    {
        Match m = TaskRegex().Match(body);
        if (!m.Success)
        {
            return false;
        }

        char c = m.Groups[1].Value[0];
        return !char.IsLetterOrDigit(c) || Aliases.ContainsKey(c) || table.Any(t => t.Char == c);
    }

    // A day, a month, an ISO week or a year; a day must exist in its month.
    public static bool IsDueValue(string? value)
    {
        return value != null && DueValueRegex().IsMatch(value) && (value.Length != 10 || IsRealDate(value));
    }

    // A full date that exists: month 01-12, day valid for the month.
    public static bool IsStartValue(string? value) => value != null && StartValueRegex().IsMatch(value) && IsRealDate(value);

    public static bool IsIdValue(string? value) => value != null && IdValueRegex().IsMatch(value);

    public static bool IsEstimateValue(string? value) => value != null && EstimateValueRegex().IsMatch(value);

    public static bool IsPersonValue(string? value) => value != null && PersonValueRegex().IsMatch(value);

    public static bool IsNameValue(string? value) => value != null && NameValueRegex().IsMatch(value);

    private static bool IsRealDate(string value)
    {
        return DateOnly.TryParseExact(value.Replace('/', '-'), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }

    // The backtick pairs of a line, as (open, close) offsets; a backtick without a partner is an ordinary character.
    public static List<(int Open, int Close)> LiteralSpans(string text)
    {
        List<(int Open, int Close)> spans = [];
        int i = text.IndexOf('`');
        while (i >= 0)
        {
            int close = text.IndexOf('`', i + 1);
            if (close < 0)
            {
                break;
            }

            spans.Add((i, close));
            i = text.IndexOf('`', close + 1);
        }

        return spans;
    }

    // Schemes that are links without `//`; any other `word:` stays text, so `note: call` is not a link.
    public static readonly string[] SchemeOnlyLinks = ["mailto", "tel", "sms", "urn", "magnet", "rdm"];

    private static bool IsSchemeOnlyLink(string token)
    {
        int colon = token.IndexOf(':');
        return colon > 0 && SchemeOnlyLinks.Contains(token[..colon], StringComparer.OrdinalIgnoreCase);
    }

    public static List<TodoMarker> ParseMarkers(string text)
    {
        List<(int Open, int Close)> literals = LiteralSpans(text);
        string scan = text;
        if (literals.Count > 0)
        {
            char[] masked = text.ToCharArray();
            foreach ((int open, int close) in literals)
            {
                Array.Fill(masked, '\u0001', open, close - open + 1);
            }

            scan = new string(masked);
        }

        List<TodoMarker> markers = [];
        foreach (Match m in MarkerRegex().Matches(scan))
        {
            string token = m.Groups[2].Value;
            int start = m.Index + m.Groups[1].Length;
            int end = start + token.Length;
            if (literals.Exists(l => start <= l.Close && end > l.Open))
            {
                continue;
            }



            // A lone ! ending the line is punctuation.
            if (token == "!" && string.IsNullOrWhiteSpace(text[end..]))
            {
                continue;
            }

            // A date that does not exist (2027-02-30) is text, not a marker.
            if ((token.StartsWith("->", StringComparison.Ordinal) && !IsDueValue(token[2..].TrimStart()))
                || (token.StartsWith("<-", StringComparison.Ordinal) && !IsStartValue(token[2..].TrimStart())))
            {
                continue;
            }

            markers.Add(MakeMarker(token, start, end));
        }

        return markers;
    }

    private static int EstimateMinutes(string number, char unit)
    {
        double n = double.Parse(number, CultureInfo.InvariantCulture);

        // A day counts as 8 working hours.
        return (int)Math.Round(char.ToLowerInvariant(unit) == 'm' ? n : char.ToLowerInvariant(unit) == 'h' ? n * 60 : n * 480, MidpointRounding.AwayFromZero);
    }

    private static TodoMarker MakeMarker(string token, int start, int end)
    {
        if (token.StartsWith("[[", StringComparison.Ordinal))
        {
            return new TodoMarker(TodoMarkerType.SheetLink, token, start, end) { Value = token[2..^2] };
        }

        if (char.IsLetter(token[0]) && (token.Contains("://", StringComparison.Ordinal) || IsSchemeOnlyLink(token)))
        {
            return new TodoMarker(TodoMarkerType.Link, token, start, end) { Value = token };
        }

        if (token.StartsWith("@@", StringComparison.Ordinal))
        {
            return new TodoMarker(TodoMarkerType.Category, token, start, end) { Name = token[2..] };
        }

        if (token.StartsWith('@'))
        {
            int eq = token.IndexOf('=');
            string? value = eq > 0 ? token[(eq + 1)..] : null;
            if (value is { Length: >= 2 } && value[0] == '"' && value[^1] == '"')
            {
                value = value[1..^1];
            }

            return new TodoMarker(TodoMarkerType.Tag, token, start, end) { Name = eq > 0 ? token[1..eq] : token[1..], Value = value };
        }

        if (token.StartsWith('#'))
        {
            return new TodoMarker(TodoMarkerType.Person, token, start, end) { Name = token[1..] };
        }

        if (token.StartsWith('!'))
        {
            return new TodoMarker(TodoMarkerType.Priority, token, start, end) { Level = token.Length };
        }

        if (token.StartsWith("<<", StringComparison.Ordinal))
        {
            return new TodoMarker(TodoMarkerType.After, token, start, end) { Name = token[2..].TrimStart()[1..] };
        }

        if (token.StartsWith("<-", StringComparison.Ordinal))
        {
            return new TodoMarker(TodoMarkerType.Start, token, start, end) { Value = token[2..].TrimStart().Replace('/', '-') };
        }

        if (token.StartsWith('~'))
        {
            return new TodoMarker(TodoMarkerType.Estimate, token, start, end) { Minutes = EstimateMinutes(token[1..^1], token[^1]) };
        }

        if (token.StartsWith("->", StringComparison.Ordinal))
        {
            return new TodoMarker(TodoMarkerType.Due, token, start, end) { Value = token[2..].TrimStart().Replace('/', '-') };
        }

        return new TodoMarker(TodoMarkerType.Id, token, start, end) { Name = token[1..] };
    }

    // Plain words follow the marker before the next marker or the end of the line.
    public static bool IsInSentence(string text, TodoMarker marker, IReadOnlyList<TodoMarker> markers)
    {
        int next = marker.End;
        while (next < text.Length && char.IsWhiteSpace(text[next]))
        {
            next++;
        }

        return next < text.Length && !markers.Any(m => m.Start == next);
    }

    // The text without markers, a sheet link as its shown text, and the backticks of literal text removed.
    public static string TitleOf(string text, IReadOnlyList<TodoMarker> markers)
    {
        bool[] drop = new bool[text.Length];
        bool[] literal = new bool[text.Length];
        foreach ((int open, int close) in LiteralSpans(text))
        {
            drop[open] = true;
            drop[close] = true;
            Array.Fill(literal, true, open + 1, close - open - 1);
        }

        List<char> chars = [];
        List<bool> kept = [];
        void Append(int from, int to)
        {
            for (int i = from; i < to; i++)
            {
                if (!drop[i])
                {
                    chars.Add(text[i]);
                    kept.Add(literal[i]);
                }
            }
        }

        int pos = 0;
        foreach (TodoMarker marker in markers)
        {
            Append(pos, marker.Start);
            if (marker.Type == TodoMarkerType.SheetLink)
            {
                // A sheet link reads as its shown text, so it stays part of the title.
                foreach (char c in TodoLinks.ShownText(marker.Value!))
                {
                    chars.Add(c);
                    kept.Add(false);
                }
            }

            pos = marker.End;
        }

        Append(pos, text.Length);

        // Spaces inside literal text are kept as written; the rest are trimmed and runs collapse to one space.
        int first = 0;
        int last = chars.Count;
        while (first < last && !kept[first] && char.IsWhiteSpace(chars[first]))
        {
            first++;
        }

        while (last > first && !kept[last - 1] && char.IsWhiteSpace(chars[last - 1]))
        {
            last--;
        }

        System.Text.StringBuilder sb = new();
        int index = first;
        while (index < last)
        {
            if (kept[index] || !char.IsWhiteSpace(chars[index]))
            {
                sb.Append(chars[index++]);
                continue;
            }

            int run = index;
            while (run < last && !kept[run] && char.IsWhiteSpace(chars[run]))
            {
                run++;
            }

            sb.Append(run - index >= 2 ? ' ' : chars[index]);
            index = run;
        }

        return sb.ToString();
    }

    public static TodoStatus StatusFor(IReadOnlyList<TodoStatus> table, char c)
    {
        char key = Aliases.TryGetValue(c, out char alias) && table.All(t => t.Char != c) ? alias : c;
        return table.FirstOrDefault(t => t.Char == key) ?? new TodoStatus(c, c.ToString(), TodoStatusKind.Active, true);
    }

    private static TodoHeader ParseHeader(IReadOnlyList<string> lines)
    {
        TodoHeader header = new();

        // A byte order mark before the first --- is kept in the line but does not hide the header.
        if (lines.Count == 0 || lines[0].TrimStart('﻿') != "---")
        {
            return header;
        }

        int close = -1;
        for (int i = 1; i < lines.Count && close < 0; i++)
        {
            if (lines[i] == "---")
            {
                close = i;
            }
        }

        // No closing line, or a line that is not a key: the file has no header and line 1 is text.
        if (close < 0 || Enumerable.Range(1, close - 1).Any(j => !IsBlank(lines[j]) && !HeaderKeyRegex().IsMatch(lines[j])))
        {
            return header;
        }

        header.Start = 0;
        header.End = close + 1;
        for (int j = 1; j < close; j++)
        {
            ParseHeaderLine(header, lines[j]);
        }

        return header;
    }

    private static void ParseHeaderLine(TodoHeader header, string line)
    {
        string trimmed = line.Trim();
        if (trimmed.Length == 0)
        {
            return;
        }

        string key = trimmed.Split((char[]?)null, 2)[0];
        switch (key)
        {
            case "todomark" when trimmed.Length > key.Length:
                header.Version ??= trimmed[key.Length..].Trim();
                return;
            case "status" when StatusLineRegex().Match(trimmed) is { Success: true } m && m.Groups[1].Value != " ":
                TodoStatusKind kind = m.Groups[3].Success ? Enum.Parse<TodoStatusKind>(m.Groups[3].Value, true) : TodoStatusKind.Active;
                header.Statuses.Add(new TodoStatus(m.Groups[1].Value[0], m.Groups[2].Value, kind));
                return;
            case "view" when ViewLineRegex().Match(trimmed) is { Success: true } m:
                header.Views.Add(new TodoSavedView(m.Groups[1].Value, m.Groups[2].Value));
                break;
            case "set" when SetLineRegex().Match(trimmed) is { Success: true } m:
                ApplySetting(header, m.Groups[1].Value, m.Groups[2].Value);
                break;
            case "section" when SectionLineRegex().Match(trimmed) is { Success: true } m:
                header.SectionProps[m.Groups[1].Value.Trim()] = m.Groups[2].Value;
                break;
            case "lanes" or "archive" or "weekstart" when OldSettingLineRegex().Match(trimmed) is { Success: true } m:
                ApplySetting(header, m.Groups[1].Value, m.Groups[2].Value);
                return;
        }

        header.Extra.Add(line);
    }

    // "set lanes = x" and the older "lanes x" read the same.
    private static void ApplySetting(TodoHeader header, string name, string value)
    {
        header.Settings[name] = value;
        switch (name)
        {
            case "lanes":
                header.Lanes = value;
                break;
            case "archive":
                header.Archive = value;
                break;
            case "weekstart":
                header.WeekStart = value;
                break;
        }
    }

    private static List<TodoStatus> BuildStatusTable(TodoHeader header)
    {
        List<TodoStatus> table = [.. BuiltinStatuses];
        foreach (TodoStatus custom in header.Statuses)
        {
            int index = table.FindIndex(t => t.Char == custom.Char);
            if (index >= 0)
            {
                table[index] = custom;
            }
            else
            {
                table.Add(custom);
            }
        }

        return table;
    }

    // A keystroke changes one line, but the whole sheet is parsed again: the other lines' markers and titles come from
    // here. Markers are immutable records, so sharing them between parses is safe.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (TodoMarker[] Markers, string Title)> MarkerCache = new(StringComparer.Ordinal);

    private const int MarkerCacheLimit = 50_000;

    private static (TodoMarker[] Markers, string Title) MarkersAndTitle(string text)
    {
        if (MarkerCache.TryGetValue(text, out (TodoMarker[] Markers, string Title) hit))
        {
            return hit;
        }

        if (MarkerCache.Count >= MarkerCacheLimit)
        {
            MarkerCache.Clear();
        }

        List<TodoMarker> markers = ParseMarkers(text);
        (TodoMarker[] Markers, string Title) entry = ([.. markers], TitleOf(text, markers));
        MarkerCache[text] = entry;
        return entry;
    }
    private static TodoTask MakeTask(string line, int index, (int Width, int Length) indent, IReadOnlyList<TodoStatus> table)
    {
        string body = line[indent.Length..];
        Match m = TaskRegex().Match(body);
        string text = m.Groups[2].Success ? m.Groups[2].Value : string.Empty;
        (TodoMarker[] cachedMarkers, string title) = MarkersAndTitle(text);
        List<TodoMarker> markers = [.. cachedMarkers];
        char c = m.Groups[1].Value[0];
        List<TodoMarker> tags = markers.Where(static x => x.Type == TodoMarkerType.Tag).ToList();

        // Tag twins: a tag with a twin name and a value of the shorthand's form feeds the same field. A value that does not
        // read that way is an ordinary tag, so nothing is lost.
        List<TodoMarker> twins = [];
        string? twinDue = null;
        string? twinStart = null;
        int twinPriority = 0;
        string? twinCategory = null;
        int twinEstimate = 0;
        List<TodoMarker> people = markers.Where(static x => x.Type == TodoMarkerType.Person).ToList();
        List<TodoMarker> afterMarkers = markers.Where(static x => x.Type == TodoMarkerType.After).ToList();
        foreach (TodoMarker tag in tags)
        {
            string value = tag.Value ?? string.Empty;
            bool twin = true;
            switch (tag.Name!.ToLowerInvariant())
            {
                case "due" when IsDueValue(value):
                    twinDue ??= value.Replace('/', '-');
                    break;
                case "start" when IsStartValue(value):
                    twinStart ??= value.Replace('/', '-');
                    break;
                case "priority" when value is "1" or "2" or "3":
                    twinPriority = twinPriority == 0 ? int.Parse(value, CultureInfo.InvariantCulture) : twinPriority;
                    break;
                case "category" when NameValueRegex().IsMatch(value):
                    twinCategory ??= value;
                    break;
                case "estimate" when EstimateValueRegex().IsMatch(value):
                    twinEstimate += EstimateMinutes(value[..^1], value[^1]);
                    break;
                case "who" when PersonValueRegex().IsMatch(value):
                    people.Add(new TodoMarker(TodoMarkerType.Person, tag.Raw, tag.Start, tag.End) { Name = value });
                    break;
                case "after" when IsIdValue(value):
                    afterMarkers.Add(new TodoMarker(TodoMarkerType.After, tag.Raw, tag.Start, tag.End) { Name = value });
                    break;
                default:
                    twin = false;
                    break;
            }

            if (twin)
            {
                twins.Add(tag);
            }
        }

        // Single values: the shorthand wins, and between two of the same form the first wins.
        TodoTask task = new()
        {
            Line = index,
            End = index + 1,
            Indent = indent.Width,
            Char = c,
            Status = StatusFor(table, c),
            Text = text,
            Title = title,
            Markers = markers,
            Category = markers.FirstOrDefault(static x => x.Type == TodoMarkerType.Category)?.Name ?? twinCategory,
            Due = markers.FirstOrDefault(static x => x.Type == TodoMarkerType.Due)?.Value ?? twinDue,
            Priority = markers.FirstOrDefault(static x => x.Type == TodoMarkerType.Priority)?.Level ?? twinPriority,
            Id = markers.FirstOrDefault(static x => x.Type == TodoMarkerType.Id)?.Name,
            Start = markers.FirstOrDefault(static x => x.Type == TodoMarkerType.Start)?.Value ?? twinStart,
            Estimate = markers.Where(static x => x.Type == TodoMarkerType.Estimate).Sum(static x => x.Minutes) + twinEstimate,
        };
        task.Tags.AddRange(tags);
        task.NonTwinTags.AddRange(tags.Except(twins));
        task.People.AddRange(people.OrderBy(static x => x.Start));
        task.Links.AddRange(markers.Where(static x => x.Type == TodoMarkerType.Link));
        task.After.AddRange(afterMarkers.OrderBy(static x => x.Start).Select(static x => x.Name!));
        return task;
    }

    public static TodoDocument Parse(string text)
    {
        (List<string> lines, string eol) = Split(text);
        return Parse(lines, eol);
    }

    public static TodoDocument Parse(IReadOnlyList<string> lines, string eol)
    {
        TodoHeader header = ParseHeader(lines);
        List<TodoStatus> statuses = BuildStatusTable(header);
        List<TodoHeading> sections = [];
        List<TodoTask> tasks = [];
        TodoLineInfo[] info = new TodoLineInfo[lines.Count];
        List<TodoHeading> headingStack = [];
        TodoTitleGroup? group = null;
        List<TodoTask> stack = [];

        for (int i = 0; i < header.End; i++)
        {
            info[i] = new TodoLineInfo(TodoLineKind.Header);
        }

        for (int i = header.End; i < lines.Count; i++)
        {
            string line = lines[i];
            if (IsBlank(line))
            {
                stack.Clear();
                group = null;
                info[i] = new TodoLineInfo(TodoLineKind.Blank);
                continue;
            }

            (int Width, int Length) indent = IndentOf(line);
            string body = line[indent.Length..];

            if (indent.Width > 0 && stack.Count > 0)
            {
                // Child of the nearest task with a smaller indentation.
                while (stack.Count > 0 && stack[^1].Indent >= indent.Width)
                {
                    stack.RemoveAt(stack.Count - 1);
                }

                if (stack.Count > 0)
                {
                    TodoTask parent = stack[^1];
                    for (TodoTask? p = parent; p != null; p = p.Parent)
                    {
                        p.End = Math.Max(p.End, i + 1);
                    }

                    if (IsTaskBody(body, statuses))
                    {
                        TodoTask sub = MakeTask(line, i, indent, statuses);
                        sub.Parent = parent;
                        sub.Section = parent.Section;
                        sub.TitleGroup = parent.TitleGroup;
                        parent.Children.Add(sub);
                        stack.Add(sub);
                        info[i] = new TodoLineInfo(TodoLineKind.Task, sub);
                    }
                    else if (body.StartsWith('>'))
                    {
                        string note = body.Length > 1 && body[1] == ' ' ? body[2..] : body[1..];
                        Match nm = NoteRegex().Match(note);
                        parent.Notes.Add(nm.Success
                            ? new TodoNote(i, note, nm.Groups[1].Value, nm.Groups[2].Value, nm.Groups[3].Value)
                            : new TodoNote(i, note, null, null, note));
                        info[i] = new TodoLineInfo(TodoLineKind.Note, parent);
                    }
                    else if (PropertyRegex().Match(body) is { Success: true } pm)
                    {
                        parent.Properties.Add(new TodoProperty(i, pm.Groups[1].Value, pm.Groups[2].Value));
                        info[i] = new TodoLineInfo(TodoLineKind.Property, parent);
                    }
                    else
                    {
                        parent.Description.Add(new TodoDescription(i, body));
                        info[i] = new TodoLineInfo(TodoLineKind.Description, parent);
                    }

                    continue;
                }
            }

            Match heading = indent.Width == 0 ? HeadingRegex().Match(line) : Match.Empty;
            if (heading.Success)
            {
                int level = heading.Groups[1].Length;
                headingStack.RemoveAll(h => h.Level >= level);
                TodoHeading section = new()
                {
                    Line = i,
                    Level = level,
                    Name = TodoLinks.WithoutId((heading.Groups[2].Success ? heading.Groups[2] : heading.Groups[3]).Value.Trim(), out string? headingId),
                    Id = headingId,
                    Parent = headingStack.Count > 0 ? headingStack[^1] : null,
                };
                headingStack.Add(section);
                section.Path = headingStack.Select(static h => h.Name).ToList();
                sections.Add(section);
                info[i] = new TodoLineInfo(TodoLineKind.Heading, Heading: section);
                group = null;
                stack.Clear();
                continue;
            }

            if (IsTaskBody(body, statuses))
            {
                TodoTask task = MakeTask(line, i, indent, statuses);
                task.Section = headingStack.Count > 0 ? headingStack[^1] : null;
                task.TitleGroup = group;
                tasks.Add(task);
                stack.Clear();
                stack.Add(task);
                info[i] = new TodoLineInfo(TodoLineKind.Task, task);
                continue;
            }

            if (indent.Width == 0 && i + 1 < lines.Count && IsTaskBody(lines[i + 1].Trim(), statuses))
            {
                group = new TodoTitleGroup { Line = i, Name = line.Trim(), Section = headingStack.Count > 0 ? headingStack[^1] : null };
                info[i] = new TodoLineInfo(TodoLineKind.Title);
            }
            else
            {
                info[i] = new TodoLineInfo(TodoLineKind.Text);
            }

            stack.Clear();
        }

        return new TodoDocument
        {
            Lines = lines.ToList(),
            Eol = eol,
            Header = header,
            Statuses = statuses,
            Sections = sections,
            Tasks = tasks,
            LineInfo = info,
        };
    }
}
