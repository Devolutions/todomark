namespace Devolutions.Todomark.Import;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

public sealed partial class OrgImporter : ITodoImporter
{
    private const string Ns = "org";

    private static readonly HashSet<string> FileKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "TITLE", "AUTHOR", "DATE", "EMAIL", "LANGUAGE", "STARTUP", "OPTIONS", "FILETAGS", "TAGS", "PROPERTY", "ARCHIVE", "CATEGORY", "SETUPFILE", "LINK", "PRIORITIES", "COLUMNS", "DRAWERS", "CONSTANTS", "SELECT_TAGS", "EXCLUDE_TAGS",
    };

    public string Id => "org";

    public string Name => "Org-mode";

    public IReadOnlyList<string> Extensions { get; } = [".org"];

    [GeneratedRegex(@"^(\*+)\s+(.*)$")]
    private static partial Regex HeadlineRegex();

    [GeneratedRegex(@"^\s*#\+(\w+):?\s*(.*)$")]
    private static partial Regex KeywordRegex();

    [GeneratedRegex(@"^\s*#\+BEGIN_(\w+)", RegexOptions.IgnoreCase)]
    private static partial Regex BeginRegex();

    [GeneratedRegex(@"^\s*#\+END_(\w+)", RegexOptions.IgnoreCase)]
    private static partial Regex EndRegex();

    [GeneratedRegex(@"\s+(:[\p{L}\p{N}_@#%]+(?::[\p{L}\p{N}_@#%]+)*:)\s*$")]
    private static partial Regex TagsRegex();

    [GeneratedRegex(@"^\[#([A-Za-z0-9]{1,2})\]\s*")]
    private static partial Regex PriorityRegex();

    [GeneratedRegex(@"\s*\[(?:\d*/\d*|\d*%)\]")]
    private static partial Regex CookieRegex();

    [GeneratedRegex(@"(SCHEDULED|DEADLINE|CLOSED):\s*([<\[][^>\]]*[>\]](?:--[<\[][^>\]]*[>\]])?)")]
    private static partial Regex PlanningRegex();

    [GeneratedRegex(@"^\s*(?:SCHEDULED|DEADLINE|CLOSED):")]
    private static partial Regex PlanningLineRegex();

    [GeneratedRegex(@"[<\[]\d{4}-\d{2}-\d{2}[^>\]]*[>\]]")]
    private static partial Regex StampRegex();

    [GeneratedRegex(@"^\s*:([^\s:]+):\s*(.*)$")]
    private static partial Regex PropertyRegex();

    [GeneratedRegex(@"^(\s*)(?:[-+*]|\d+[.)])\s+(?:\[@\d+\]\s+)?(?:\[([ xX-])\](?:\s+|$))?(.*)$")]
    private static partial Regex ListRegex();

    [GeneratedRegex(@"\[\[([^\]]+)\](?:\[([^\]]*)\])?\]")]
    private static partial Regex LinkRegex();

    [GeneratedRegex(@"^\s*\|")]
    private static partial Regex TableRegex();

    [GeneratedRegex(@"^\s*#(\s|$)")]
    private static partial Regex CommentRegex();

    [GeneratedRegex(@"(?:^|\s)([*/_=~+])[^\s*/_=~+][^\r\n]*?\S\1(?=\s|[.,;:!?)]|$)")]
    private static partial Regex InlineMarkupRegex();

    [GeneratedRegex(@"^(\.\+|\+\+|\+)(\d+)([hdwmy])(?:/(\d+)([hdwmy]))?$")]
    private static partial Regex RepeaterRegex();

    [GeneratedRegex(@"^\d{1,2}:\d{2}(?:-\d{1,2}:\d{2})?$")]
    private static partial Regex TimeRegex();

    // :CREATED: 2027-01-04, [2027-01-04 Mon 09:30] or <2027-01-04 Mon>; the day must exist and the time be a real clock time.
    [GeneratedRegex(@"^[\[<]?(\d{4}-\d{2}-\d{2})(?:\s+[A-Za-z]{2,}\.?)?(?:\s+((?:[01]?\d|2[0-3]):[0-5]\d))?[\]>]?$")]
    private static partial Regex CreatedRegex();

    [GeneratedRegex(@"^--?\d+[hdwmy]$")]
    private static partial Regex WarningRegex();

    [GeneratedRegex(@"^\*+\s+\S", RegexOptions.Multiline)]
    private static partial Regex AnyHeadlineRegex();

    [GeneratedRegex(@"^(#\+(TITLE|TODO|SEQ_TODO|TYP_TODO|STARTUP|FILETAGS|OPTIONS):|\s*:PROPERTIES:|\*+\s+(TODO|DONE)\b|\s*(SCHEDULED|DEADLINE):)", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex OrgHintRegex();

    public bool LooksLike(string text) => AnyHeadlineRegex().IsMatch(text) && OrgHintRegex().IsMatch(text);

    private sealed record Stamp(string Date, string? Time, string? Repeater, string? Warning, string? EndDate, string? EndTime, string Raw);

    private sealed record BodyLine(int Line, string Text, bool Raw);

    private sealed class Node
    {
        public int Line { get; init; }

        public int Level { get; init; }

        public bool IsRoot { get; init; }

        public string? Keyword { get; set; }

        public string? Priority { get; set; }

        public string Title { get; set; } = string.Empty;

        public List<string> Tags { get; } = [];

        public Stamp? Scheduled { get; set; }

        public Stamp? Deadline { get; set; }

        public Stamp? Closed { get; set; }

        public List<(int Line, string Key, string Value)> Props { get; } = [];

        public List<(int Line, string Text)> Log { get; } = [];

        public List<BodyLine> Body { get; } = [];

        public string? ShortId { get; set; }

        // The id is the org id or custom id as written, not a rewritten one.
        public bool IdDirect { get; set; }

        public string? OrgId => this.Props.FirstOrDefault(static p => p.Key.Equals("ID", StringComparison.OrdinalIgnoreCase)).Value;

        public string? CustomId => this.Props.FirstOrDefault(static p => p.Key.Equals("CUSTOM_ID", StringComparison.OrdinalIgnoreCase)).Value;

        public bool IsTask => this.Keyword != null || this.Scheduled != null || this.Deadline != null;
    }

    private sealed class OutTask
    {
        public string Text { get; set; } = string.Empty;

        public List<string> Description { get; } = [];

        public List<string> Notes { get; } = [];

        public List<string> Props { get; } = [];

        public List<OutTask> Children { get; } = [];
    }

    private sealed record TopEntry(string? Line, OutTask? Task);

    private sealed record StatusInfo(char Box, string Name, TodoStatusKind Kind, bool Custom, string Feature);

    // The state of one import run, so the importer itself stays reusable.
    private sealed class Run
    {
        public required DateTime Now { get; init; }

        public ImportNotes Notes { get; } = new();

        public List<Node> Nodes { get; } = [];

        public Dictionary<string, bool> Keywords { get; } = new(StringComparer.Ordinal);

        public List<List<(string Word, bool Done)>> Sequences { get; } = [];

        public Dictionary<string, StatusInfo> Statuses { get; } = new(StringComparer.Ordinal);

        public HashSet<char> UsedBoxes { get; } = [' ', '-', 'x', '?', '!', '>', '~', '@', 'X'];

        public HashSet<string> UsedIds { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<TopEntry> Top { get; } = [];

        public List<string> FileKeywordLines { get; } = [];

        public Dictionary<string, HashSet<string>> TagSpellings { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public TodoImportResult Import(string text, DateTime now)
    {
        Run run = new() { Now = now };
        List<string> source = PlanningFormatsKit.SplitLines(text);
        this.ReadKeywords(run, source);
        this.Parse(run, source);
        foreach (Node node in run.Nodes)
        {
            foreach (string tag in node.Tags)
            {
                if (!run.TagSpellings.TryGetValue(tag, out HashSet<string>? spellings))
                {
                    spellings = new HashSet<string>(StringComparer.Ordinal);
                    run.TagSpellings[tag] = spellings;
                }

                spellings.Add(tag);
            }

            this.PrepareIds(run, node);
        }

        this.Render(run);

        List<string> lines = [];
        List<string> statusLines = run.Statuses.Values.Where(static s => s.Custom).Select(static s => "status " + s.Box + " " + s.Name + " " + s.Kind.ToString().ToLowerInvariant()).ToList();
        if (statusLines.Count > 0)
        {
            lines.Add("---");
            lines.AddRange(statusLines);
            lines.Add("---");
            lines.Add(string.Empty);
        }

        if (run.FileKeywordLines.Count > 0)
        {
            lines.AddRange(run.FileKeywordLines);
            lines.Add(string.Empty);
        }

        foreach (TopEntry entry in run.Top)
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

        return new TodoImportResult(lines, run.Notes.All);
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

    private void ReadKeywords(Run run, List<string> source)
    {
        foreach (string line in source)
        {
            Match m = KeywordRegex().Match(line);
            if (!m.Success || !(m.Groups[1].Value.Equals("TODO", StringComparison.OrdinalIgnoreCase) || m.Groups[1].Value.Equals("SEQ_TODO", StringComparison.OrdinalIgnoreCase) || m.Groups[1].Value.Equals("TYP_TODO", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            List<(string Word, bool Done)> sequence = [];
            string[] tokens = m.Groups[2].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            int bar = Array.IndexOf(tokens, "|");
            for (int i = 0; i < tokens.Length; i++)
            {
                if (tokens[i] == "|")
                {
                    continue;
                }

                string word = Regex.Replace(tokens[i], @"\(.*\)$", string.Empty);
                bool done = bar >= 0 ? i > bar : i == tokens.Length - 1;
                sequence.Add((word, done));
            }

            run.Sequences.Add(sequence);
        }

        if (run.Sequences.Count == 0)
        {
            run.Sequences.Add([("TODO", false), ("DONE", true)]);
        }

        foreach ((string word, bool done) in run.Sequences.SelectMany(static s => s))
        {
            run.Keywords[word] = done;
        }
    }

    private void Parse(Run run, List<string> source)
    {
        Node root = new() { Line = 0, Level = 0, IsRoot = true };
        run.Nodes.Add(root);
        Node current = root;
        string? drawer = null;
        string? block = null;
        for (int i = 0; i < source.Count; i++)
        {
            string line = source[i];
            int lineNo = i + 1;
            if (block != null)
            {
                current.Body.Add(new BodyLine(lineNo, line, true));
                Match end = EndRegex().Match(line);
                if (end.Success && end.Groups[1].Value.Equals(block, StringComparison.OrdinalIgnoreCase))
                {
                    block = null;
                }

                continue;
            }

            if (drawer != null)
            {
                if (line.Trim().Equals(":END:", StringComparison.OrdinalIgnoreCase))
                {
                    drawer = null;
                }
                else if (drawer == "PROPERTIES")
                {
                    Match pm = PropertyRegex().Match(line);
                    if (pm.Success)
                    {
                        current.Props.Add((lineNo, pm.Groups[1].Value, pm.Groups[2].Value.Trim()));
                    }
                }
                else
                {
                    string entry = line.Trim();
                    if (entry.StartsWith("- ", StringComparison.Ordinal) || entry.StartsWith("CLOCK:", StringComparison.Ordinal) || current.Log.Count == 0)
                    {
                        current.Log.Add((lineNo, entry));
                    }
                    else
                    {
                        current.Log[^1] = (current.Log[^1].Line, current.Log[^1].Text + " " + entry);
                    }
                }

                continue;
            }

            string trimmed = line.Trim();
            if (trimmed.Equals(":PROPERTIES:", StringComparison.OrdinalIgnoreCase))
            {
                drawer = "PROPERTIES";
                continue;
            }

            if (trimmed.Equals(":LOGBOOK:", StringComparison.OrdinalIgnoreCase))
            {
                drawer = "LOGBOOK";
                continue;
            }

            Match hm = HeadlineRegex().Match(line);
            if (hm.Success)
            {
                current = this.ParseHeadline(run, lineNo, hm.Groups[1].Length, hm.Groups[2].Value);
                run.Nodes.Add(current);
                continue;
            }

            Match begin = BeginRegex().Match(line);
            if (begin.Success)
            {
                block = begin.Groups[1].Value;
                current.Body.Add(new BodyLine(lineNo, line, true));
                continue;
            }

            Match km = KeywordRegex().Match(line);
            if (km.Success && FileKeywords.Contains(km.Groups[1].Value))
            {
                run.FileKeywordLines.Add(PlanningFormatsKit.SafeBody(line, true, out _));
                run.Notes.Add(lineNo, "file-keyword", TodoImportFidelity.KeptAsText, line.Trim(), line.Trim(), "Todomark has no file-level keywords; the line is kept as a text line at the top and no tool acts on it.");
                continue;
            }

            if (km.Success && (km.Groups[1].Value.Equals("TODO", StringComparison.OrdinalIgnoreCase) || km.Groups[1].Value.Equals("SEQ_TODO", StringComparison.OrdinalIgnoreCase) || km.Groups[1].Value.Equals("TYP_TODO", StringComparison.OrdinalIgnoreCase)))
            {
                string keywords = km.Groups[2].Value;
                if (Regex.IsMatch(keywords, @"\(.*\)"))
                {
                    run.Notes.Add(lineNo, "status-custom", TodoImportFidelity.Lost, line.Trim(), "status lines in the header", "The fast-selection keys and logging flags in parentheses have no Todomark meaning and are removed; the keywords become header statuses.");
                }

                continue;
            }

            if (current.Body.Count == 0 && current.Props.Count == 0 && !current.IsRoot && PlanningLineRegex().IsMatch(line))
            {
                this.ParsePlanning(run, current, lineNo, line);
                continue;
            }

            current.Body.Add(new BodyLine(lineNo, line, false));
        }
    }

    private Node ParseHeadline(Run run, int lineNo, int level, string rest)
    {
        string s = rest.Trim();
        Node node = new() { Line = lineNo, Level = level };
        string firstWord = s.Split(' ', 2)[0];
        if (run.Keywords.ContainsKey(firstWord))
        {
            node.Keyword = firstWord;
            s = s[firstWord.Length..].TrimStart();
        }

        Match pm = PriorityRegex().Match(s);
        if (pm.Success)
        {
            node.Priority = pm.Groups[1].Value;
            s = s[pm.Length..];
        }

        Match tm = TagsRegex().Match(s);
        if (tm.Success)
        {
            node.Tags.AddRange(tm.Groups[1].Value.Split(':', StringSplitOptions.RemoveEmptyEntries));
            s = s[..tm.Index];
        }

        node.Title = s.Trim();
        return node;
    }

    private void ParsePlanning(Run run, Node node, int lineNo, string line)
    {
        foreach (Match m in PlanningRegex().Matches(line))
        {
            Stamp? stamp = ParseStamp(m.Groups[2].Value);
            if (stamp == null)
            {
                continue;
            }

            switch (m.Groups[1].Value)
            {
                case "SCHEDULED":
                    node.Scheduled = stamp;
                    break;
                case "DEADLINE":
                    node.Deadline = stamp;
                    break;
                default:
                    node.Closed = stamp;
                    break;
            }
        }
    }

    private static Stamp? ParseStamp(string raw)
    {
        MatchCollection parts = StampRegex().Matches(raw);
        if (parts.Count == 0)
        {
            return null;
        }

        (string Date, string? Time, string? Repeater, string? Warning) Read(string stamp)
        {
            string[] tokens = stamp.Trim('<', '>', '[', ']').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            string? time = null;
            string? repeater = null;
            string? warning = null;
            foreach (string token in tokens.Skip(1))
            {
                if (TimeRegex().IsMatch(token))
                {
                    time = token;
                }
                else if (RepeaterRegex().IsMatch(token) || token.Contains('/', StringComparison.Ordinal) && token.Length > 2 && (token[0] == '+' || token[0] == '.'))
                {
                    repeater = token;
                }
                else if (WarningRegex().IsMatch(token))
                {
                    warning = token;
                }
            }

            return (tokens[0], time, repeater, warning);
        }

        (string date, string? time, string? repeater, string? warning) = Read(parts[0].Value);
        string? endDate = null;
        string? endTime = null;
        if (parts.Count > 1)
        {
            (endDate, endTime, _, _) = Read(parts[1].Value);
        }

        return new Stamp(date, time, repeater, warning, endDate, endTime, raw);
    }

    private void PrepareIds(Run run, Node node)
    {
        // Links resolve on their own; ids are only given to the targets that something links to.
        foreach (BodyLine b in node.Body.Where(static b => !b.Raw))
        {
            this.ConvertLinks(run, b.Text, b.Line, [], null, false);
        }

        foreach ((int logLine, string entry) in node.Log)
        {
            this.ConvertLinks(run, entry, logLine, [], null, false);
        }

        this.ConvertLinks(run, node.Title, node.Line, [], null, false);
    }

    private Node? ResolveTarget(Run run, string target)
    {
        string t = target.Trim();
        if (t.StartsWith("id:", StringComparison.OrdinalIgnoreCase))
        {
            string id = t[3..].Trim();
            return run.Nodes.FirstOrDefault(n => n.OrgId != null && n.OrgId.Equals(id, StringComparison.OrdinalIgnoreCase));
        }

        if (t.StartsWith('#'))
        {
            string id = t[1..];
            return run.Nodes.FirstOrDefault(n => n.CustomId != null && n.CustomId.Equals(id, StringComparison.Ordinal));
        }

        string heading = t.StartsWith('*') ? t[1..].Trim() : t;
        return run.Nodes.FirstOrDefault(n => !n.IsRoot && n.Title.Equals(heading, StringComparison.OrdinalIgnoreCase));
    }

    private string EnsureId(Run run, Node node)
    {
        if (node.ShortId != null)
        {
            return node.ShortId;
        }

        // An org id that is already a Todomark id (letters, digits, - and _, up to 32) is used as it is.
        foreach (string? own in new[] { node.CustomId, node.OrgId })
        {
            if (own != null && TodoParser.IsIdValue(own) && run.UsedIds.Add(own))
            {
                node.ShortId = own;
                node.IdDirect = true;
                return own;
            }
        }

        string basis = new string((node.OrgId ?? node.CustomId ?? string.Empty).Where(static c => c < 128 && char.IsLetterOrDigit(c)).ToArray()).ToLowerInvariant();
        string candidate = string.Empty;
        for (int offset = 0; offset + 2 <= basis.Length && candidate.Length == 0; offset += 8)
        {
            string window = basis.Substring(offset, Math.Min(8, basis.Length - offset));
            if (window.Length >= 2 && run.UsedIds.Add(window))
            {
                candidate = window;
            }
        }

        int counter = 0;
        while (candidate.Length == 0)
        {
            byte[] hash = SHA1.HashData(Encoding.UTF8.GetBytes(node.Title + counter.ToString(CultureInfo.InvariantCulture)));
            string window = Convert.ToHexStringLower(hash)[..6];
            if (run.UsedIds.Add(window))
            {
                candidate = window;
            }

            counter++;
        }

        node.ShortId = candidate;
        return candidate;
    }

    private string ConvertLinks(Run run, string text, int lineNo, List<string> restore, List<string>? extraProps, bool emit)
    {
        return LinkRegex().Replace(text, m =>
        {
            string target = m.Groups[1].Value.Trim();
            string desc = m.Groups[2].Success ? m.Groups[2].Value.Trim() : string.Empty;
            string whole = m.Value;
            if (Regex.IsMatch(target, @"^[A-Za-z][A-Za-z0-9+.-]*://") || Regex.IsMatch(target, @"^(mailto|tel|sms|urn|magnet|rdm):", RegexOptions.IgnoreCase))
            {
                string result = desc.Length > 0 ? desc + " " + target : target;
                if (emit && desc.Length > 0)
                {
                    run.Notes.Add(lineNo, "link", TodoImportFidelity.Approximated, whole, result, "Todomark has no link with a shown text for a web address, so the text is written before the address and the two are no longer tied.");
                }
                else if (emit)
                {
                    run.Notes.Add(lineNo, "link", TodoImportFidelity.Exact, whole, result, "A bare web address is a link in both formats.");
                }

                return result;
            }

            if (target.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            {
                string path = target[5..];
                string? heading = null;
                int cut = path.IndexOf("::", StringComparison.Ordinal);
                if (cut >= 0)
                {
                    string search = path[(cut + 2)..];
                    path = path[..cut];
                    heading = search.StartsWith('*') ? search[1..] : null;
                }

                if (path.EndsWith(".org", StringComparison.OrdinalIgnoreCase))
                {
                    path = path[..^4];
                }

                string label = desc.Length > 0 ? "|" + desc.Replace('|', '/').Replace("]]", "]", StringComparison.Ordinal) : string.Empty;
                string link = "[[" + path + (heading != null ? "#" + heading : string.Empty) + label + "]]";
                if (!emit)
                {
                    return whole;
                }

                restore.Add(link);
                run.Notes.Add(lineNo, "link", TodoImportFidelity.Approximated, whole, link, "An org file link becomes a link between sheets; the file must be imported too, and a search other than a heading is dropped.");
                return "\u0002" + (restore.Count - 1).ToString(CultureInfo.InvariantCulture) + "\u0003";
            }

            if (Regex.IsMatch(target, @"^[a-z][a-z0-9+.-]*:", RegexOptions.IgnoreCase) && !target.StartsWith("id:", StringComparison.OrdinalIgnoreCase))
            {
                if (!emit)
                {
                    return whole;
                }

                if (extraProps == null)
                {
                    run.Notes.Add(lineNo, "link", TodoImportFidelity.KeptAsText, whole, whole, "Todomark knows no link of this kind and there is no task here to hold it, so it stays as typed.");
                    return whole;
                }

                extraProps.Add("org.link:: " + whole);
                run.Notes.Add(lineNo, "link", TodoImportFidelity.KeptAsText, whole, desc.Length > 0 ? desc : target, "Todomark knows no link of this kind; the shown text stays in the text and the link is kept in a property.");
                return desc.Length > 0 ? desc : target;
            }

            Node? node = this.ResolveTarget(run, target);
            if (node == null)
            {
                if (emit)
                {
                    run.Notes.Add(lineNo, "link", TodoImportFidelity.KeptAsText, whole, desc.Length > 0 ? desc : target, "The link points to something that is not in this file, so only its text is kept.");
                }

                return desc.Length > 0 ? desc : target;
            }

            string shown = desc.Length > 0 ? desc : node.Title;
            shown = shown.Replace('|', '/').Replace("]]", "]", StringComparison.Ordinal);
            string linkText;
            if (node.IsTask || node.OrgId != null || node.CustomId != null)
            {
                linkText = "[[#^" + this.EnsureId(run, node) + "|" + shown + "]]";
            }
            else
            {
                linkText = "[[#" + node.Title + (desc.Length > 0 ? "|" + shown : string.Empty) + "]]";
            }

            if (!emit)
            {
                return whole;
            }

            restore.Add(linkText);
            run.Notes.Add(lineNo, "block-ref", TodoImportFidelity.Approximated, whole, linkText, "An org link to a headline becomes a link to its id in the same sheet; the id is added only because something links to it.");
            return "\u0002" + (restore.Count - 1).ToString(CultureInfo.InvariantCulture) + "\u0003";
        });
    }

    private static string Restore(string text, List<string> restore)
    {
        string result = text;
        for (int i = 0; i < restore.Count; i++)
        {
            result = result.Replace("\u0002" + i.ToString(CultureInfo.InvariantCulture) + "\u0003", restore[i], StringComparison.Ordinal);
        }

        return result;
    }

    // Link conversion, cookie removal, marker quoting: the text of one headline or list item, ready for a task line.
    private string PrepareText(Run run, string text, int lineNo, List<string> extraProps, bool headline)
    {
        List<string> restore = [];
        string t = this.ConvertLinks(run, text, lineNo, restore, extraProps, true);
        Match cookie = CookieRegex().Match(t);
        if (cookie.Success)
        {
            run.Notes.Add(lineNo, "progress-cookie", TodoImportFidelity.Lost, cookie.Value.Trim(), "(removed)", "Todomark has no progress counter and a copied count would go stale; the subtasks carry the state.");
            t = CookieRegex().Replace(t, string.Empty, 1);
        }

        if (InlineMarkupRegex().IsMatch(t))
        {
            run.Notes.Add(lineNo, "inline-markup", TodoImportFidelity.KeptAsText, InlineMarkupRegex().Match(t).Value.Trim(), "(unchanged)", "Org bold, italic, code and strike-through marks stay as typed; Todomark shows them as plain characters.");
        }

        Match stamp = StampRegex().Match(t);
        if (headline && stamp.Success)
        {
            run.Notes.Add(lineNo, "timestamp-in-text", TodoImportFidelity.KeptAsText, stamp.Value, "(unchanged)", "A date written in the title is not a due or start date; it stays as text and no view acts on it.");
        }

        t = PlanningFormatsKit.Collapse(t);
        List<string> escaped = [];
        t = PlanningFormatsKit.EscapeStray(t, escaped, out bool failed);
        foreach (string raw in escaped)
        {
            run.Notes.Add(lineNo, "marker-collision", failed ? TodoImportFidelity.KeptAsText : TodoImportFidelity.Approximated, raw, failed ? raw : "`" + raw + "`", failed ? "Todomark reads this word as a marker but org does not, and a backtick in the line prevents quoting it." : "Todomark reads this word as a marker but org does not, so it is quoted in backticks to stay plain text.");
        }

        return Restore(t, restore);
    }

    private StatusInfo StatusFor(Run run, string keyword)
    {
        if (run.Statuses.TryGetValue(keyword, out StatusInfo? known))
        {
            return known;
        }

        bool done = run.Keywords[keyword];
        string upper = keyword.ToUpperInvariant();
        StatusInfo info;
        if (upper == "TODO")
        {
            info = new StatusInfo(' ', "todo", TodoStatusKind.Open, false, "status-open");
        }
        else if (upper == "DONE")
        {
            info = new StatusInfo('x', "done", TodoStatusKind.Closed, false, "status-done");
        }
        else if (upper is "CANCELLED" or "CANCELED")
        {
            info = new StatusInfo('~', "dropped", TodoStatusKind.Closed, false, "status-cancelled");
        }
        else if (upper is "WAITING" or "WAIT")
        {
            info = new StatusInfo('>', "waiting", TodoStatusKind.Active, false, "status-waiting");
        }
        else if (upper is "STARTED" or "INPROGRESS" or "IN-PROGRESS" or "DOING")
        {
            info = new StatusInfo('-', "doing", TodoStatusKind.Active, false, "status-doing");
        }
        else
        {
            char box = PickBox(run, upper);
            bool firstOfSequence = run.Sequences.Any(s => s.Count > 0 && s[0].Word == keyword);
            TodoStatusKind kind = done ? TodoStatusKind.Closed : firstOfSequence ? TodoStatusKind.Open : TodoStatusKind.Active;
            string name = new string(upper.ToLowerInvariant().Select(static c => char.IsLetterOrDigit(c) || c == '-' ? c : '-').ToArray());
            run.UsedBoxes.Add(box);
            info = new StatusInfo(box, name, kind, true, "status-custom");
        }

        run.Statuses[keyword] = info;
        return info;
    }

    private static char PickBox(Run run, string upper)
    {
        foreach (char c in upper.Where(static c => char.IsAsciiLetter(c)))
        {
            if (!run.UsedBoxes.Contains(c) && !run.UsedBoxes.Contains(char.ToLowerInvariant(c)))
            {
                return c;
            }
        }

        foreach (char c in "*+=/%&$.:")
        {
            if (!run.UsedBoxes.Contains(c))
            {
                return c;
            }
        }

        return '*';
    }

    private void Render(Run run)
    {
        List<(int Level, OutTask? Task)> stack = [];
        foreach (Node node in run.Nodes)
        {
            if (node.IsRoot)
            {
                this.ProcessBody(run, node, null);
                continue;
            }

            while (stack.Count > 0 && stack[^1].Level >= node.Level)
            {
                stack.RemoveAt(stack.Count - 1);
            }

            OutTask? ancestor = stack.LastOrDefault(static s => s.Task != null).Task;
            if (node.IsTask)
            {
                OutTask task = this.BuildTask(run, node);
                if (ancestor != null)
                {
                    ancestor.Children.Add(task);
                }
                else
                {
                    run.Top.Add(new TopEntry(null, task));
                }

                stack.Add((node.Level, task));
                this.ProcessBody(run, node, task);
                continue;
            }

            this.RenderHeading(run, node, ancestor);
            stack.Add((node.Level, null));
            this.ProcessBody(run, node, ancestor);
        }
    }

    private void RenderHeading(Run run, Node node, OutTask? ancestor)
    {
        string name = node.Title;
        if (node.Priority != null)
        {
            name = "[#" + node.Priority + "] " + name;
            run.Notes.Add(node.Line, "priority", TodoImportFidelity.KeptAsText, "[#" + node.Priority + "]", "(kept in the heading text)", "A heading cannot carry a priority; it stays in the text.");
        }

        if (node.Tags.Count > 0)
        {
            name += " :" + string.Join(":", node.Tags) + ":";
            run.Notes.Add(node.Line, "tag", TodoImportFidelity.KeptAsText, ":" + string.Join(":", node.Tags) + ":", "(kept in the heading text)", "A heading cannot carry tags, so they stay in the text and no view finds them.");
        }

        List<string> restore = [];
        name = PlanningFormatsKit.Collapse(this.ConvertLinks(run, name, node.Line, restore, null, true));
        Match cookie = CookieRegex().Match(name);
        if (cookie.Success)
        {
            run.Notes.Add(node.Line, "progress-cookie", TodoImportFidelity.Lost, cookie.Value.Trim(), "(removed)", "Todomark has no progress counter and a copied count would go stale; the subtasks carry the state.");
            name = CookieRegex().Replace(name, string.Empty, 1);
        }

        name = Restore(name, restore);
        foreach ((int pl, string key, string value) in node.Props)
        {
            if (key.Equals("ID", StringComparison.OrdinalIgnoreCase) || key.Equals("CUSTOM_ID", StringComparison.OrdinalIgnoreCase))
            {
                if (node.ShortId != null)
                {
                    name += " ^" + node.ShortId;
                }

                run.Notes.Add(pl, "property", node.ShortId == null ? TodoImportFidelity.Lost : node.IdDirect ? TodoImportFidelity.Exact : TodoImportFidelity.Approximated, ":" + key + ": " + value, node.ShortId != null ? "^" + node.ShortId : "(removed)", node.ShortId == null ? "A heading cannot carry properties and nothing links to it, so the id is removed." : node.IdDirect ? "The heading ends with the org id as it is, because a link points to it." : "The heading gets a shorter id because a link points to it; the long id is not kept.");
            }
            else
            {
                run.Notes.Add(pl, "property", TodoImportFidelity.Lost, ":" + key + ": " + value, "(removed)", "A heading cannot carry properties, so this value is lost.");
            }
        }

        if (node.Log.Count > 0)
        {
            run.Notes.Add(node.Log[0].Line, "time-tracking", TodoImportFidelity.Lost, node.Log[0].Text, "(removed)", "A heading cannot carry a logbook, so its clock lines and notes are lost.");
        }

        if (ancestor != null)
        {
            string line = PlanningFormatsKit.SafeBody(new string('*', node.Level) + " " + name, false, out _);
            ancestor.Description.Add(line);
            run.Notes.Add(node.Line, "nesting", TodoImportFidelity.KeptAsText, new string('*', node.Level) + " " + node.Title, line, "A heading without a keyword under a task has no Todomark form, so it stays as a text line of the task.");
            return;
        }

        int level = Math.Min(node.Level, 6);
        if (node.Level > 6)
        {
            run.Notes.Add(node.Line, "nesting", TodoImportFidelity.Approximated, new string('*', node.Level), new string('#', 6), "Todomark headings stop at six levels, so a deeper heading is written as level six.");
        }

        run.Top.Add(new TopEntry(new string('#', level) + " " + name, null));
        run.Notes.Add(node.Line, "section", TodoImportFidelity.Exact, new string('*', node.Level) + " " + node.Title, new string('#', level) + " " + name, "An org headline without a keyword is a heading in both.");
    }

    private OutTask BuildTask(Run run, Node node)
    {
        OutTask task = new();
        List<string> tags = [];
        List<string> rest = [];
        char box = ' ';
        if (node.Keyword != null)
        {
            StatusInfo status = this.StatusFor(run, node.Keyword);
            box = status.Box;
            run.Notes.Add(node.Line, status.Feature, TodoImportFidelity.Exact, node.Keyword, "[" + status.Box + "]", status.Custom ? "The keyword is declared as a status in the header, with its closed or open kind from the position before or after the bar." : "This keyword has the same meaning as the Todomark status.");
        }
        else
        {
            run.Notes.Add(node.Line, "status-open", TodoImportFidelity.Approximated, node.Title, "[ ]", "A headline with a date but no keyword is an agenda entry in org; it becomes an open task so the date is kept.");
        }

        string title = this.PrepareText(run, node.Title, node.Line, task.Props, true);

        foreach (string tag in node.Tags)
        {
            string? name = PlanningFormatsKit.TagName(tag, Ns, out bool changed);
            if (name == null)
            {
                run.Notes.Add(node.Line, "tag", TodoImportFidelity.Lost, ":" + tag + ":", "(removed)", "The tag has no letter or digit that a Todomark name can hold.");
                continue;
            }

            tags.Add("@" + name);
            if (changed)
            {
                run.Notes.Add(node.Line, "tag", TodoImportFidelity.Approximated, ":" + tag + ":", "@" + name, "An org tag with a symbol such as @ or %, or a name Todomark holds for a later draft (spent), is renamed.");
            }
            else
            {
                run.Notes.Add(node.Line, "tag", TodoImportFidelity.Exact, ":" + tag + ":", "@" + name, "An org tag is a tag.");
            }

            if (run.TagSpellings.TryGetValue(tag, out HashSet<string>? spellings) && spellings.Count > 1)
            {
                run.Notes.Add(node.Line, "tag", TodoImportFidelity.Approximated, ":" + tag + ":", "@" + name, "This file uses tags that differ only by case; org keeps them apart, Todomark compares names without case.");
            }
        }

        int priority = 0;
        if (node.Priority != null)
        {
            string letter = node.Priority.ToUpperInvariant();
            if (letter is "A" or "B" or "C")
            {
                priority = letter == "A" ? 3 : letter == "B" ? 2 : 1;
                run.Notes.Add(node.Line, "priority", TodoImportFidelity.Approximated, "[#" + node.Priority + "]", new string('!', priority), "Org letters are mapped A to !!!, B to !!, C to !; org also treats no letter as B, which Todomark shows as no priority.");
            }
            else
            {
                rest.Add("@org.priority=" + node.Priority);
                run.Notes.Add(node.Line, "priority-levels", TodoImportFidelity.KeptAsText, "[#" + node.Priority + "]", "@org.priority=" + node.Priority, "Todomark has three priority levels; an org letter below C or a number is kept in a tag only.");
            }
        }

        this.MapPlanning(run, node, tags, rest);
        this.MapProperties(run, node, task, rest);
        this.MapLog(run, node, task);

        if (node.Closed != null)
        {
            string done = node.Closed.Date + (node.Closed.Time != null ? "T" + node.Closed.Time.Split('-')[0].PadLeft(5, '0') : string.Empty);
            rest.Add("@done=" + done);
            run.Notes.Add(node.Line, "completed-date", TodoImportFidelity.Exact, "CLOSED: [" + node.Closed.Date + (node.Closed.Time != null ? " " + node.Closed.Time : string.Empty) + "]", "@done=" + done, "A closing stamp is the reserved @done tag.");
        }

        if (node.ShortId != null)
        {
            rest.Add("^" + node.ShortId);
        }

        task.Text = PlanningFormatsKit.BuildTaskLine(box, title, tags, priority, rest);
        return task;
    }

    private void MapPlanning(Run run, Node node, List<string> tags, List<string> rest)
    {
        Stamp? scheduled = node.Scheduled;
        Stamp? deadline = node.Deadline;
        string? day = null;
        string? due = null;
        Stamp? repeating = deadline?.Repeater != null ? deadline : scheduled?.Repeater != null ? scheduled : null;

        if (deadline != null)
        {
            due = deadline.Date;
            run.Notes.Add(node.Line, "due", TodoImportFidelity.Exact, "DEADLINE: <" + deadline.Date + ">", "-> " + deadline.Date, "An org deadline is the due date.");
            this.MapStampExtras(run, node, deadline, "deadline", rest, true);
            if (deadline.EndDate != null)
            {
                rest.Add("@org.deadline-end=" + deadline.EndDate);
                run.Notes.Add(node.Line, "date-range", TodoImportFidelity.KeptAsText, deadline.Raw, "@org.deadline-end=" + deadline.EndDate, "Todomark has no date range; the end of the range is kept in a tag only.");
            }

            if (scheduled != null)
            {
                day = scheduled.Date;
                run.Notes.Add(node.Line, "scheduled", TodoImportFidelity.Exact, "SCHEDULED: <" + scheduled.Date + ">", "@scheduled=" + day, "An org scheduled date is the reserved @scheduled tag: it shows in Today from that day on and is never overdue.");
                this.MapStampExtras(run, node, scheduled, "scheduled", rest, false);
                if (scheduled.EndDate != null)
                {
                    rest.Add("@org.scheduled-end=" + scheduled.EndDate);
                    run.Notes.Add(node.Line, "date-range", TodoImportFidelity.KeptAsText, scheduled.Raw, "@org.scheduled-end=" + scheduled.EndDate, "Todomark has no date range; the end of the range is kept in a tag only.");
                }
            }
        }
        else if (scheduled != null)
        {
            day = scheduled.Date;
            run.Notes.Add(node.Line, "scheduled", TodoImportFidelity.Exact, "SCHEDULED: <" + scheduled.Date + ">", "@scheduled=" + day, "An org scheduled date is the reserved @scheduled tag: it shows in Today from that day on and is never overdue.");
            if (scheduled.EndDate != null)
            {
                rest.Add("@org.scheduled-end=" + scheduled.EndDate);
                run.Notes.Add(node.Line, "date-range", TodoImportFidelity.KeptAsText, scheduled.Raw, "@org.scheduled-end=" + scheduled.EndDate, "Todomark has no date range; the end of the range is kept in a tag only.");
            }

            this.MapStampExtras(run, node, scheduled, "scheduled", rest, true);
        }

        List<string> dates = [];
        if (day != null)
        {
            dates.Add("@scheduled=" + day);
        }

        if (due != null)
        {
            dates.Add("-> " + due);
        }

        if (deadline?.Repeater != null && scheduled?.Repeater != null && deadline.Repeater != scheduled.Repeater)
        {
            rest.Add("@org.scheduled-repeat=" + scheduled.Repeater);
            run.Notes.Add(node.Line, "recurrence", TodoImportFidelity.KeptAsText, scheduled.Repeater, "@org.scheduled-repeat=" + scheduled.Repeater, "A task recurs once in Todomark; the deadline repeater is used and the scheduled one is kept in a tag only.");
        }

        if (repeating != null)
        {
            string? rule = this.MapRepeater(run, node, repeating, rest);
            if (rule != null)
            {
                dates.Add("@every=" + rule);
            }
        }

        rest.InsertRange(0, dates);
    }

    // atOk: the stamp's day is the day @at sits on (the deadline, or the scheduled day when there is no deadline).
    private void MapStampExtras(Run run, Node node, Stamp stamp, string kind, List<string> rest, bool atOk)
    {
        if (stamp.Time != null)
        {
            string[] clock = stamp.Time.Split('-');
            string start = clock[0].PadLeft(5, '0');
            if (atOk && TodoPlanning.IsValidReservedValue("at", start))
            {
                rest.Add("@at=" + start);
                if (clock.Length == 1)
                {
                    run.Notes.Add(node.Line, "due-time", TodoImportFidelity.Exact, stamp.Raw, "@at=" + start, "An org time of day is @at, the time on the due date (on the scheduled day when there is no deadline).");
                }
                else
                {
                    string end = "@org." + kind + "-time-end=" + clock[1].PadLeft(5, '0');
                    rest.Add(end);
                    run.Notes.Add(node.Line, "due-time", TodoImportFidelity.Approximated, stamp.Raw, "@at=" + start + " " + end, "Todomark has a time of day but no time range, so the start is @at and the end of the range is kept in a tag only.");
                }
            }
            else
            {
                string token = "@org." + kind + "-time=" + stamp.Time;
                rest.Add(token);
                run.Notes.Add(node.Line, "due-time", TodoImportFidelity.KeptAsText, stamp.Raw, token, atOk ? "This is not a time of day Todomark can read, so it is kept in a tag that no tool acts on." : "The time belongs to a scheduled day beside a deadline, and Todomark has one time of day, on the due date; it is kept in a tag that no tool acts on.");
            }
        }

        if (stamp.Warning != null)
        {
            string token = "@org." + kind + "-warning=" + stamp.Warning;
            rest.Add(token);
            run.Notes.Add(node.Line, "deadline-warning", TodoImportFidelity.KeptAsText, stamp.Raw, token, "Todomark has no early-warning period; it is kept in a tag only.");
        }
    }

    private string? MapRepeater(Run run, Node node, Stamp stamp, List<string> rest)
    {
        string repeater = stamp.Repeater!;
        Match m = RepeaterRegex().Match(repeater);
        if (!m.Success)
        {
            rest.Add("@org.repeat=" + repeater);
            run.Notes.Add(node.Line, "recurrence", TodoImportFidelity.KeptAsText, repeater, "@org.repeat=" + repeater, "Todomark cannot read this repeater (a habit range); it is kept in a tag only.");
            return null;
        }

        string kind = m.Groups[1].Value;
        int n = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        char unit = m.Groups[3].Value[0];
        if (unit == 'h')
        {
            rest.Add("@org.repeat=" + repeater);
            run.Notes.Add(node.Line, "recurrence", TodoImportFidelity.KeptAsText, repeater, "@org.repeat=" + repeater, "Todomark recurs by whole days at the smallest, so an hourly repeater is kept in a tag only.");
            return null;
        }

        string word = unit switch { 'd' => "day", 'w' => "week", 'm' => "month", _ => "year" };
        string rule;
        if (kind == ".+")
        {
            rule = "after:" + n.ToString(CultureInfo.InvariantCulture) + word + (n == 1 ? string.Empty : "s");
        }
        else
        {
            rule = n == 1 ? word : n.ToString(CultureInfo.InvariantCulture) + word + "s";
        }

        if (m.Groups[4].Success)
        {
            rest.Add("@org.repeat-range=" + repeater[(repeater.IndexOf('/', StringComparison.Ordinal) + 1)..]);
            run.Notes.Add(node.Line, "recurrence", TodoImportFidelity.KeptAsText, repeater, "@org.repeat-range", "The habit range after the slash has no Todomark meaning and is kept in a tag only.");
        }

        TodoImportFidelity fidelity = kind == "+" ? TodoImportFidelity.Approximated : TodoImportFidelity.Exact;
        string feature = kind == "+" ? "recurrence-strict" : "recurrence";
        string why = kind switch
        {
            "+" => "A plain org repeater moves one step even when the task is still late; Todomark skips to the first date after today.",
            "++" => "An org ++ repeater moves to the first date after today, which is what Todomark does for every.",
            _ => "An org .+ repeater counts from the day the task is closed, which is Todomark after.",
        };
        run.Notes.Add(node.Line, feature, fidelity, repeater, "@every=" + rule, why);
        return rule;
    }

    private void MapProperties(Run run, Node node, OutTask task, List<string> rest)
    {
        string? category = null;
        foreach ((int pl, string key, string value) in node.Props)
        {
            string upper = key.ToUpperInvariant();
            switch (upper)
            {
                case "ID":
                    if (node.IdDirect && string.Equals(node.ShortId, value, StringComparison.OrdinalIgnoreCase))
                    {
                        run.Notes.Add(pl, "block-ref", TodoImportFidelity.Exact, ":ID: " + value, "^" + node.ShortId, "An org id that fits a Todomark id (up to 32 letters, digits, - and _) is used as it is, and only because something links to it.");
                        break;
                    }

                    task.Props.Add("org.id:: " + value);
                    run.Notes.Add(pl, "block-ref", node.ShortId != null ? TodoImportFidelity.Approximated : TodoImportFidelity.KeptAsText, ":ID: " + value, node.ShortId != null ? "^" + node.ShortId + " and org.id::" : "org.id:: " + value, node.ShortId != null ? "The org id is too long or has other characters for a Todomark id (a UUID is 36 characters, the most is 32), so a short id is made, and only because something links to it; the org id stays in a property." : "The org id is a long unique key that Todomark cannot use as an id; it is kept as a property.");
                    break;
                case "CUSTOM_ID":
                    if (node.IdDirect && string.Equals(node.ShortId, value, StringComparison.OrdinalIgnoreCase))
                    {
                        run.Notes.Add(pl, "block-ref", TodoImportFidelity.Exact, ":CUSTOM_ID: " + value, "^" + node.ShortId, "A custom id that fits a Todomark id (up to 32 letters, digits, - and _) is used as it is, and only because something links to it.");
                        break;
                    }

                    task.Props.Add("org.custom_id:: " + value);
                    run.Notes.Add(pl, "block-ref", node.ShortId != null ? TodoImportFidelity.Approximated : TodoImportFidelity.KeptAsText, ":CUSTOM_ID: " + value, node.ShortId != null ? "^" + node.ShortId : "org.custom_id:: " + value, "A custom id becomes a Todomark id only when something links to it, and only if its letters, digits, - and _ fit in 32 characters.");
                    break;
                case "EFFORT":
                    this.MapEffort(run, pl, value, rest);
                    break;
                case "CATEGORY":
                    string? cat = PlanningFormatsKit.TagName(value.Replace(' ', '_'), Ns, out _);
                    if (cat != null && category == null)
                    {
                        category = cat;
                        rest.Add("@@" + cat);
                        run.Notes.Add(pl, "category", TodoImportFidelity.Approximated, ":CATEGORY: " + value, "@@" + cat, "An org category is a Todomark category; spaces and symbols in its name are replaced.");
                    }

                    break;
                case "CREATED":
                    if (CreatedRegex().Match(value.Trim()) is { Success: true } created && PlanningFormatsKit.IsRealDate(created.Groups[1].Value))
                    {
                        string stamp = created.Groups[1].Value + (created.Groups[2].Success ? "T" + created.Groups[2].Value.PadLeft(5, '0') : string.Empty);
                        rest.Add("@created=" + stamp);
                        run.Notes.Add(pl, "created-date", TodoImportFidelity.Exact, ":CREATED: " + value, "@created=" + stamp, "A creation stamp is the reserved @created tag.");
                        break;
                    }

                    task.Props.Add("org.created:: " + value);
                    run.Notes.Add(pl, "created-date", TodoImportFidelity.KeptAsText, ":CREATED: " + value, "org.created:: " + value, "This creation value is not a date Todomark can read, so it is kept in a property.");
                    break;
                case "ORDERED" or "BLOCKER" or "TRIGGER" or "DEPENDS" or "DEPENDS_ON":
                    task.Props.Add("org." + upper.ToLowerInvariant() + ":: " + value);
                    run.Notes.Add(pl, "dependency", TodoImportFidelity.KeptAsText, ":" + key + ": " + value, "org." + upper.ToLowerInvariant() + ":: " + value, "Todomark dependencies are written with << and an id; this rule is kept in a property and no tool acts on it.");
                    break;
                default:
                    string propName = PlanningFormatsKit.TagName(key.ToLowerInvariant().Replace("+", "-plus", StringComparison.Ordinal), Ns, out _) ?? "property";
                    task.Props.Add("org." + propName + ":: " + value);
                    run.Notes.Add(pl, "property", TodoImportFidelity.KeptAsText, ":" + key + ": " + value, "org." + propName + ":: " + value, "Todomark does not know this property; it is kept as a property line in the org namespace.");
                    break;
            }
        }
    }

    private void MapEffort(Run run, int lineNo, string value, List<string> rest)
    {
        string v = value.Trim();
        double minutes = -1;
        bool usedDays = false;
        Match hm = Regex.Match(v, @"^(\d+):(\d{2})(?::\d{2})?$");
        if (hm.Success)
        {
            minutes = int.Parse(hm.Groups[1].Value, CultureInfo.InvariantCulture) * 60 + int.Parse(hm.Groups[2].Value, CultureInfo.InvariantCulture);
        }
        else if (Regex.IsMatch(v, @"^\d+(\.\d+)?$"))
        {
            minutes = double.Parse(v, CultureInfo.InvariantCulture);
        }
        else
        {
            MatchCollection parts = Regex.Matches(v, @"(\d+(?:\.\d+)?)\s*(min|h|d|w|m|y)\b");
            string rebuilt = string.Concat(parts.Select(static p => p.Value));
            if (parts.Count > 0 && Regex.Replace(rebuilt, @"\s+", string.Empty) == Regex.Replace(v, @"\s+", string.Empty))
            {
                minutes = 0;
                foreach (Match p in parts)
                {
                    double n = double.Parse(p.Groups[1].Value, CultureInfo.InvariantCulture);
                    string u = p.Groups[2].Value;
                    usedDays |= u is "d" or "w" or "m" or "y";
                    minutes += u switch { "min" => n, "h" => n * 60, "d" => n * 1440, "w" => n * 10080, "m" => n * 43200, _ => n * 525960 };
                }
            }
        }

        if (minutes < 0 || minutes != Math.Floor(minutes) || minutes == 0)
        {
            rest.Add(PlanningFormatsKit.FormatTag("org.effort", v));
            run.Notes.Add(lineNo, "duration", TodoImportFidelity.KeptAsText, ":EFFORT: " + v, "@org.effort=" + v, "This effort is not a duration Todomark can read, so it is kept in a tag only.");
            return;
        }

        string token = PlanningFormatsKit.EstimateToken((int)minutes);
        rest.Add(token);
        run.Notes.Add(lineNo, "duration", usedDays ? TodoImportFidelity.Approximated : TodoImportFidelity.Exact, ":EFFORT: " + v, token, usedDays ? "Org counts a day as 24 hours and Todomark as 8, so the effort is written in hours to keep its length." : "An org effort is the Todomark estimate.");
    }

    private void MapLog(Run run, Node node, OutTask task)
    {
        foreach ((int ll, string entry) in node.Log)
        {
            if (entry.StartsWith("CLOCK:", StringComparison.Ordinal))
            {
                string clock = entry[6..].Trim();
                task.Props.Add("org.clock:: " + clock);
                run.Notes.Add(ll, "time-tracking", TodoImportFidelity.KeptAsText, entry, "org.clock:: " + clock, "Todomark has no time tracking (the name spent is held back); the clock line is kept in a property.");
                continue;
            }

            string text = entry.StartsWith("- ", StringComparison.Ordinal) ? entry[2..] : entry;
            Match sm = StampRegex().Match(text);
            string date = run.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            string time = string.Empty;
            if (sm.Success)
            {
                Stamp? stamp = ParseStamp(sm.Value);
                date = stamp!.Date;
                time = stamp.Time != null ? stamp.Time + " " : string.Empty;
                text = text.Remove(sm.Index, sm.Length);
            }

            text = text.Replace("\\\\", " ", StringComparison.Ordinal);
            text = Regex.Replace(text, @"^\s*Note taken on\s*", string.Empty);
            List<string> restoreLinks = [];
            text = Restore(this.ConvertLinks(run, text, ll, restoreLinks, task.Props, true), restoreLinks);
            text = PlanningFormatsKit.Collapse(text);
            string note = date + " logbook: " + time + text;
            task.Notes.Add(date + " logbook: " + time + text);
            run.Notes.Add(ll, "note", TodoImportFidelity.Approximated, entry, "> " + note, "A logbook entry becomes a dated note; org does not say who wrote it, so the author is logbook.");
        }
    }

    private void ProcessBody(Run run, Node node, OutTask? owner)
    {
        List<(int Indent, OutTask? Task)> listStack = [];
        bool inRaw = false;
        bool inTable = false;
        bool pendingBlank = false;
        bool emittedAny = false;
        bool blankNoted = false;

        void EmitText(OutTask? target, string line, int sourceLine)
        {
            List<string> restoreLinks = [];
            string converted = Restore(this.ConvertLinks(run, line, sourceLine, restoreLinks, target?.Props, true), restoreLinks);
            string safe = PlanningFormatsKit.SafeBody(converted, target == null, out bool changed);
            if (changed)
            {
                run.Notes.Add(sourceLine, "text-escape", TodoImportFidelity.Approximated, line.Trim(), safe, "A text line that starts like a note, a subtask, a property or a heading is quoted so Todomark keeps it as plain text.");
            }

            if (target != null)
            {
                target.Description.Add(safe);
            }
            else
            {
                run.Top.Add(new TopEntry(safe, null));
            }

            emittedAny = true;
        }

        foreach (BodyLine b in node.Body)
        {
            if (b.Raw)
            {
                if (!inRaw)
                {
                    run.Notes.Add(b.Line, "block", TodoImportFidelity.KeptAsText, b.Text.Trim(), "(kept as text lines)", "Todomark has no code, quote or example blocks; the lines stay as text, and blank lines inside them are dropped.");
                    inRaw = true;
                }

                if (b.Text.Trim().Length > 0)
                {
                    EmitText(owner, b.Text.Trim(), b.Line);
                }

                if (EndRegex().IsMatch(b.Text))
                {
                    inRaw = false;
                }

                continue;
            }

            inRaw = false;
            string line = b.Text;
            if (string.IsNullOrWhiteSpace(line))
            {
                pendingBlank = emittedAny;
                inTable = false;
                continue;
            }

            if (pendingBlank && !blankNoted)
            {
                run.Notes.Add(b.Line, "body-blank-lines", TodoImportFidelity.Approximated, "(blank line)", "(removed)", "A blank line would end the task block in Todomark, so blank lines between paragraphs are removed.");
                blankNoted = true;
            }

            pendingBlank = false;
            if (CommentRegex().IsMatch(line))
            {
                run.Notes.Add(b.Line, "comment", TodoImportFidelity.Lost, line.Trim(), "(removed)", "An org comment line is not content, and kept at column 0 it would read as a heading.");
                continue;
            }

            if (TableRegex().IsMatch(line))
            {
                if (!inTable)
                {
                    run.Notes.Add(b.Line, "table", TodoImportFidelity.KeptAsText, line.Trim(), "(kept as text lines)", "Todomark has no tables; the rows stay as text lines.");
                    inTable = true;
                }

                EmitText(owner, line.Trim(), b.Line);
                continue;
            }

            inTable = false;
            Match km = KeywordRegex().Match(line);
            if (km.Success)
            {
                run.Notes.Add(b.Line, "file-keyword", TodoImportFidelity.KeptAsText, line.Trim(), line.Trim(), "Todomark has no org keyword lines; the line stays as text.");
                EmitText(owner, line.Trim(), b.Line);
                continue;
            }

            Match lm = ListRegex().Match(line);
            bool isList = lm.Success && !(lm.Groups[1].Length == 0 && line.TrimStart()[0] == '*');
            if (!isList)
            {
                int indent = line.Length - line.TrimStart().Length;
                while (listStack.Count > 0 && listStack[^1].Indent >= indent)
                {
                    listStack.RemoveAt(listStack.Count - 1);
                }

                OutTask? target = listStack.Count > 0 ? listStack.LastOrDefault(static s => s.Task != null).Task ?? owner : owner;
                EmitText(target, line.Trim(), b.Line);
                continue;
            }

            int bullet = lm.Groups[1].Length;
            while (listStack.Count > 0 && listStack[^1].Indent >= bullet)
            {
                listStack.RemoveAt(listStack.Count - 1);
            }

            OutTask? parent = listStack.LastOrDefault(static s => s.Task != null).Task ?? owner;
            if (lm.Groups[2].Success)
            {
                OutTask item = this.BuildListTask(run, b.Line, lm.Groups[2].Value[0], lm.Groups[3].Value);
                if (parent != null)
                {
                    parent.Children.Add(item);
                }
                else
                {
                    run.Top.Add(new TopEntry(null, item));
                }

                listStack.Add((bullet, item));
                emittedAny = true;
            }
            else
            {
                EmitText(parent, line.Trim(), b.Line);
                listStack.Add((bullet, null));
            }
        }
    }

    private OutTask BuildListTask(Run run, int lineNo, char state, string text)
    {
        OutTask task = new();
        char box = state switch { 'X' or 'x' => 'x', '-' => '-', _ => ' ' };
        string title = this.PrepareText(run, text, lineNo, task.Props, false);
        task.Text = PlanningFormatsKit.BuildTaskLine(box, title, [], 0, []);
        if (box == '-')
        {
            run.Notes.Add(lineNo, "status-doing", TodoImportFidelity.Approximated, "[-]", "[-]", "A partly checked org box means some of its children are done; the doing status is the nearest Todomark status.");
        }
        else
        {
            run.Notes.Add(lineNo, box == 'x' ? "status-done" : "status-open", TodoImportFidelity.Exact, "- [" + state + "]", "[" + box + "]", "A checkbox list item is a subtask with the same state.");
        }

        run.Notes.Add(lineNo, "nesting", TodoImportFidelity.Exact, "- [ ] item", "indented subtask", "A checkbox list under a headline becomes subtasks, nested like the list.");
        return task;
    }
}
