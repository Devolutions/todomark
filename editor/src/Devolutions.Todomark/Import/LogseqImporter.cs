namespace Devolutions.Todomark.Import;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

public sealed partial class LogseqImporter : ITodoImporter
{
    private static readonly string[] ViewState = ["collapsed", "heading", "background-color", "icon", "logseq.order-list-type", "logseq.orderlisttype"];

    public string Id => "logseq";

    public string Name => "Logseq (outliner Markdown)";

    // Logseq files are .md, which the Markdown importer claims, so Logseq is chosen by id or by content.
    public IReadOnlyList<string> Extensions { get; } = [];

    public bool LooksLike(string text) => LooksRegex().IsMatch(text);

    [GeneratedRegex(@"^[ \t]*-[ \t]+(?:TODO|DOING|NOW|LATER|WAITING|DONE|CANCELED|CANCELLED|IN-PROGRESS)\b|^[ \t]*(?:SCHEDULED|DEADLINE):[ \t]*<|^[ \t]*:LOGBOOK:|^[ \t]*id::[ \t]*[0-9a-f]{8}-", RegexOptions.Multiline)]
    private static partial Regex LooksRegex();

    [GeneratedRegex(@"^([ \t]*)-(?:[ \t]+(.*))?$")]
    private static partial Regex BulletRegex();

    [GeneratedRegex(@"^(TODO|DOING|NOW|LATER|WAITING|WAIT|DONE|CANCELED|CANCELLED|IN-PROGRESS)(?:[ \t]+(.*))?$")]
    private static partial Regex MarkerRegex();

    [GeneratedRegex(@"^\[#([A-Za-z])\](?:[ \t]+(.*))?$")]
    private static partial Regex PriorityRegex();

    [GeneratedRegex(@"^([A-Za-z][\w.-]*)::[ \t]*(.*)$")]
    private static partial Regex PropertyRegex();

    [GeneratedRegex(@"^(#{1,6})[ \t]+(.*)$")]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"(?<kw>SCHEDULED|DEADLINE):[ \t]*<(?<in>[^>]*)>")]
    private static partial Regex PlanRegex();

    [GeneratedRegex(@"CLOSED:[ \t]*\[(?<in>[^\]]*)\]")]
    private static partial Regex ClosedRegex();

    [GeneratedRegex(@"CLOCK:[ \t]*\[(?<s>[^\]]+)\](?:--\[(?<e>[^\]]+)\])?")]
    private static partial Regex ClockRegex();

    [GeneratedRegex(@"\(\(([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\)\)")]
    private static partial Regex BlockRefRegex();

    [GeneratedRegex(@"^(\d{4}-\d{2}-\d{2})(?:\s+[A-Za-z]+)?(?:\s+(\d{1,2}):(\d{2}))?")]
    private static partial Regex StampRegex();

    public TodoImportResult Import(string text, DateTime now)
    {
        _ = now;
        List<string> source = TodoParser.Split(text).Lines;
        if (source.Count > 0 && source[^1].Length == 0)
        {
            source.RemoveAt(source.Count - 1);
        }

        Run run = new(source);
        return run.Execute();
    }

    private static string Pad(int depth) => new(' ', depth * 4);

    private sealed class Block
    {
        public int Line { get; init; }

        public int Indent { get; init; }

        public int IndentChars { get; init; }

        public string Text { get; set; } = string.Empty;

        public bool Bare { get; init; }

        public List<(int Line, string Text)> Extra { get; } = [];

        public List<Block> Kids { get; } = [];

        public Block? Parent { get; init; }
    }

    private sealed record Plan(string Keyword, string Date, string? Time, string? Repeater, string? Warning, string Source);

    private sealed class Run
    {
        private readonly List<string> src;
        private readonly List<string> output = [];
        private readonly MdNotes notes = new();
        private readonly Dictionary<string, Block> owners = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<Block, string> shortIds = [];
        private bool plainTextAtZero;

        public Run(List<string> src)
        {
            this.src = src;
        }

        public TodoImportResult Execute()
        {
            List<(int Line, string Text)> prelude = [];
            List<Block> roots = this.ParseBlocks(prelude);
            this.PageProperties(prelude, roots);
            this.AssignIds(roots);
            foreach (Block b in roots)
            {
                this.Emit(b, -1, 0, 0);
            }

            return new TodoImportResult(this.output, this.notes.Sorted());
        }

        private List<Block> ParseBlocks(List<(int Line, string Text)> prelude)
        {
            List<Block> roots = [];
            List<Block> stack = [];
            Block? current = null;
            bool fence = false;
            for (int i = 0; i < this.src.Count; i++)
            {
                string raw = this.src[i].TrimEnd();
                if (fence && current != null)
                {
                    int strip = Math.Min(TodoParser.IndentOf(raw).Length, current.IndentChars + 2);
                    current.Extra.Add((i + 1, raw[strip..]));
                    fence = !raw.Trim().StartsWith("```", StringComparison.Ordinal);
                    continue;
                }

                if (raw.Length == 0)
                {
                    continue;
                }

                (int width, int length) = TodoParser.IndentOf(raw);
                Match bullet = BulletRegex().Match(raw);
                if (bullet.Success || (current != null && width <= current.Indent))
                {
                    string text = bullet.Success ? (bullet.Groups[2].Success ? bullet.Groups[2].Value : string.Empty) : raw.Trim();
                    while (stack.Count > 0 && stack[^1].Indent >= width)
                    {
                        stack.RemoveAt(stack.Count - 1);
                    }

                    Block block = new() { Line = i + 1, Indent = width, IndentChars = length, Text = text.TrimEnd(), Bare = !bullet.Success, Parent = stack.Count > 0 ? stack[^1] : null };
                    (block.Parent?.Kids ?? roots).Add(block);
                    stack.Add(block);
                    current = block;
                    fence = text.TrimStart().StartsWith("```", StringComparison.Ordinal);
                    continue;
                }

                if (current == null)
                {
                    prelude.Add((i + 1, raw));
                    continue;
                }

                int cut = Math.Min(length, current.IndentChars + 2);
                string content = raw[cut..];
                current.Extra.Add((i + 1, content.TrimStart().StartsWith("```", StringComparison.Ordinal) ? content : content.Trim()));
                fence = content.TrimStart().StartsWith("```", StringComparison.Ordinal) && content.Trim().IndexOf("```", 3, StringComparison.Ordinal) < 0;
            }

            return roots;
        }

        private void PageProperties(List<(int Line, string Text)> prelude, List<Block> roots)
        {
            List<(int Line, string Key, string Value)> props = [];
            List<(int Line, string Text)> loose = [];
            foreach ((int line, string text) in prelude)
            {
                Match m = PropertyRegex().Match(text);
                if (m.Success)
                {
                    props.Add((line, m.Groups[1].Value, m.Groups[2].Value));
                }
                else
                {
                    loose.Add((line, text));
                }
            }

            if (roots.Count > 0 && roots[0].Kids.Count == 0 && PropertyRegex().IsMatch(roots[0].Text) && roots[0].Extra.All(static e => PropertyRegex().IsMatch(e.Text)))
            {
                Block first = roots[0];
                foreach ((int line, string text) in new[] { (first.Line, first.Text) }.Concat(first.Extra))
                {
                    Match m = PropertyRegex().Match(text);
                    props.Add((line, m.Groups[1].Value, m.Groups[2].Value));
                }

                roots.RemoveAt(0);
            }

            if (props.Count > 0)
            {
                this.output.Add("---");
                foreach ((int line, string key, string value) in props)
                {
                    string name = Regex.Replace(key.ToLowerInvariant(), @"[^a-z0-9.-]+", "-").Trim('-', '.');
                    string header = "logseq." + (name.Length > 0 ? name : "property") + ": " + value.Trim();
                    this.output.Add(header);
                    this.notes.Add(line, "front-matter", TodoImportFidelity.Approximated, key + ":: " + value, header, "Page properties become header lines of unknown keys, which Todomark keeps and ignores; page tags and aliases are not tags of the tasks.");
                }

                this.output.Add("---");
            }

            foreach ((int line, string text) in loose)
            {
                this.output.Add(text);
                this.notes.Add(line, "text", TodoImportFidelity.Exact, text, text, "Text before the first bullet stays as a text line.");
            }
        }

        private static IEnumerable<Block> Walk(IEnumerable<Block> blocks)
        {
            foreach (Block b in blocks)
            {
                yield return b;
                foreach (Block kid in Walk(b.Kids))
                {
                    yield return kid;
                }
            }
        }

        private static bool IsTask(Block b) => MarkerRegex().IsMatch(b.Text);

        private static bool HasTask(Block b) => b.Kids.Exists(static k => IsTask(k) || HasTask(k));

        private static bool UnderTask(Block b)
        {
            for (Block? p = b.Parent; p != null; p = p.Parent)
            {
                if (IsTask(p))
                {
                    return true;
                }
            }

            return false;
        }

        private void AssignIds(List<Block> roots)
        {
            List<Block> all = Walk(roots).ToList();
            HashSet<string> referenced = new(StringComparer.OrdinalIgnoreCase);
            foreach (Block b in all)
            {
                foreach (string line in new[] { b.Text }.Concat(b.Extra.Select(static e => e.Text)))
                {
                    foreach (Match m in BlockRefRegex().Matches(line))
                    {
                        referenced.Add(m.Groups[1].Value);
                    }

                    Match prop = PropertyRegex().Match(line);
                    if (prop.Success && prop.Groups[1].Value.Equals("id", StringComparison.OrdinalIgnoreCase))
                    {
                        this.owners.TryAdd(prop.Groups[2].Value.Trim(), b);
                    }
                }
            }

            HashSet<string> used = new(StringComparer.OrdinalIgnoreCase);
            foreach ((string uuid, Block b) in this.owners)
            {
                if (!referenced.Contains(uuid) || UnderTask(b))
                {
                    continue;
                }

                string hex = uuid.Replace("-", string.Empty).ToLowerInvariant();
                for (int offset = 0; offset + 8 <= hex.Length; offset++)
                {
                    string candidate = hex.Substring(offset, 8);
                    if (used.Add(candidate))
                    {
                        this.shortIds[b] = candidate;
                        break;
                    }
                }
            }
        }

        private string Refs(string text, int line)
        {
            return BlockRefRegex().Replace(text, m =>
            {
                if (this.owners.TryGetValue(m.Groups[1].Value, out Block? owner) && this.shortIds.TryGetValue(owner, out string? id))
                {
                    string link = "[[#^" + id + "]]";
                    this.notes.Add(line, "block-ref", TodoImportFidelity.Approximated, m.Value, link, "Logseq shows the referenced text in place; the Todomark link only points at the line, and the line gets a short id.");
                    return link;
                }

                this.notes.Add(line, "block-ref", TodoImportFidelity.KeptAsText, m.Value, m.Value, "The referenced block is on another page or is a note under a task, where Todomark has no id to link to, so the reference stays as text.");
                return m.Value;
            });
        }

        private void Add(string line, bool plainAtZero = false)
        {
            this.output.Add(line);
            this.plainTextAtZero = plainAtZero;
        }

        private void AddTask(int depth, string line)
        {
            if (depth == 0 && this.plainTextAtZero)
            {
                this.output.Add(string.Empty);
            }

            this.Add(Pad(depth) + line);
        }

        private void Emit(Block b, int taskDepth, int headLevel, int textDepth)
        {
            Match marker = MarkerRegex().Match(b.Text);
            if (marker.Success)
            {
                this.EmitTask(b, marker, taskDepth, headLevel, textDepth);
                return;
            }

            if (taskDepth >= 0)
            {
                this.EmitNote(b, taskDepth, headLevel, textDepth);
                return;
            }

            string id = this.shortIds.TryGetValue(b, out string? sid) ? " ^" + sid : string.Empty;
            Match heading = HeadingRegex().Match(b.Text);
            if (heading.Success || HasTask(b))
            {
                int level = heading.Success ? heading.Groups[1].Length : Math.Min(6, headLevel + 1);
                string title = heading.Success ? heading.Groups[2].Value : b.Text;
                string line = new string('#', level) + " " + this.Refs(title, b.Line) + id;
                if (this.output.Count > 0 && this.output[^1].Length > 0)
                {
                    this.output.Add(string.Empty);
                }

                this.Add(line);
                if (heading.Success)
                {
                    this.notes.Add(b.Line, "heading", TodoImportFidelity.Exact, "- " + b.Text, line, "A Logseq heading block is a Todomark heading.");
                }
                else
                {
                    this.notes.Add(b.Line, "nesting", TodoImportFidelity.Approximated, "- " + b.Text, line, "A bullet that only groups tasks becomes a heading, since Todomark has no plain parent items; its tasks follow the heading.");
                }

                this.PlainExtras(b, 0, 0);
                foreach (Block kid in b.Kids)
                {
                    this.Emit(kid, -1, level, 0);
                }

                return;
            }

            string bullet = Pad(textDepth) + "- " + this.Refs(b.Text, b.Line) + id;
            this.Add(bullet, textDepth == 0);
            this.notes.Add(b.Line, "non-task-bullet", TodoImportFidelity.KeptAsText, "- " + b.Text, bullet.TrimStart(), "Todomark has no plain list items, so the block stays as a text line that no tool reads.");
            this.PlainExtras(b, textDepth, 2);
            foreach (Block kid in b.Kids)
            {
                this.Emit(kid, -1, headLevel, textDepth + 1);
            }
        }

        private void PlainExtras(Block b, int textDepth, int extra)
        {
            foreach ((int line, string text) in b.Extra)
            {
                Match prop = PropertyRegex().Match(text);
                if (prop.Success && IsViewState(prop.Groups[1].Value))
                {
                    this.notes.Add(line, "view-state", TodoImportFidelity.Lost, text, "(dropped)", "Folding, colour and icon are how Logseq shows a block; a Todomark file never stores presentation.");
                    continue;
                }

                if (prop.Success && prop.Groups[1].Value.Equals("id", StringComparison.OrdinalIgnoreCase) && this.shortIds.ContainsKey(b))
                {
                    this.notes.Add(line, "block-ref", TodoImportFidelity.Approximated, text, "^" + this.shortIds[b], "Other blocks refer to this one, so its line ends with a short Todomark id; the long id is not kept.");
                    continue;
                }

                string line2 = new string(' ', textDepth * 4 + extra) + this.Refs(text, line);
                this.Add(line2);
                this.notes.Add(line, "text", prop.Success ? TodoImportFidelity.KeptAsText : TodoImportFidelity.Exact, text, line2.Trim(), "An extra line of a plain block stays as a text line under it.");
            }
        }

        private static bool IsViewState(string key) => ViewState.Contains(key, StringComparer.OrdinalIgnoreCase);

        private void EmitNote(Block b, int taskDepth, int headLevel, int textDepth)
        {
            string line = Pad(taskDepth + 1) + "> " + this.Refs(b.Text, b.Line);
            this.Add(line);
            bool flat = b.Kids.Count > 0 || (b.Parent != null && !IsTask(b.Parent));
            if (flat)
            {
                this.notes.Add(b.Line, "nesting", TodoImportFidelity.Approximated, "- " + b.Text, line.TrimStart(), "A note under a note is flattened: Todomark notes do not nest, so the structure under the first note is lost.");
            }
            else
            {
                this.notes.Add(b.Line, "note", TodoImportFidelity.Exact, "- " + b.Text, line.TrimStart(), "A plain child block of a task becomes a note line of that task.");
            }

            foreach ((int ln, string text) in b.Extra)
            {
                Match prop = PropertyRegex().Match(text);
                if (prop.Success && IsViewState(prop.Groups[1].Value))
                {
                    this.notes.Add(ln, "view-state", TodoImportFidelity.Lost, text, "(dropped)", "Folding, colour and icon are how Logseq shows a block; a Todomark file never stores presentation.");
                    continue;
                }

                this.Add(Pad(taskDepth + 1) + "> " + this.Refs(text, ln));
            }

            foreach (Block kid in b.Kids)
            {
                this.Emit(kid, taskDepth, headLevel, textDepth);
            }
        }

        private void EmitTask(Block b, Match marker, int parentDepth, int headLevel, int textDepth)
        {
            int ln = b.Line;
            int depth = parentDepth + 1;
            string keyword = marker.Groups[1].Value;
            string rest = marker.Groups[2].Success ? marker.Groups[2].Value : string.Empty;
            List<string> tail = [];
            List<string> props = [];
            List<string> description = [];
            char status = this.MapStatus(keyword, ln);

            Match prio = PriorityRegex().Match(rest);
            if (prio.Success)
            {
                string letter = prio.Groups[1].Value.ToUpperInvariant();
                string? marks = letter switch { "A" => "!!!", "B" => "!!", "C" => "!", _ => null };
                rest = prio.Groups[2].Success ? prio.Groups[2].Value : string.Empty;
                if (marks != null)
                {
                    tail.Add(marks);
                    this.notes.Add(ln, "priority", TodoImportFidelity.Exact, "[#" + letter + "]", marks, "Logseq has three priorities, A, B and C, which are Todomark's three levels.");
                }
                else
                {
                    string tag = "@logseq.priority=" + letter;
                    tail.Add(tag);
                    this.notes.Add(ln, "priority-levels", TodoImportFidelity.KeptAsText, "[#" + letter + "]", tag, "Todomark has three priority levels, so any other letter is kept as a dotted tag that no tool acts on.");
                }
            }

            string? shortId = this.shortIds.TryGetValue(b, out string? sid) ? sid : null;
            List<Plan> plans = [];
            string? closed = null;
            string? closedSource = null;
            List<string> clocks = [];
            bool inLog = false;
            foreach ((int line, string text) in b.Extra)
            {
                string trimmed = text.Trim();
                if (trimmed == ":LOGBOOK:")
                {
                    inLog = true;
                    continue;
                }

                if (trimmed == ":END:")
                {
                    inLog = false;
                    continue;
                }

                if (inLog)
                {
                    this.Clock(line, trimmed, clocks);
                    continue;
                }

                Match prop = PropertyRegex().Match(trimmed);
                if (prop.Success)
                {
                    this.Property(b, line, prop.Groups[1].Value, prop.Groups[2].Value.Trim(), tail, props, shortId);
                    continue;
                }

                string remainder = trimmed;
                foreach (Match m in PlanRegex().Matches(trimmed))
                {
                    plans.Add(ParsePlan(m.Groups["kw"].Value, m.Groups["in"].Value, m.Value));
                    remainder = remainder.Replace(m.Value, string.Empty);
                }

                Match close = ClosedRegex().Match(remainder);
                if (close.Success)
                {
                    closed = close.Groups["in"].Value;
                    closedSource = close.Value;
                    remainder = remainder.Replace(close.Value, string.Empty);
                }

                remainder = remainder.Trim();
                if (remainder.Length > 0)
                {
                    description.Add(this.Refs(remainder, line));
                }
            }

            this.Planning(plans, closed, closedSource, tail, ln);
            foreach (string clock in clocks)
            {
                tail.Add(clock);
            }

            if (shortId != null)
            {
                tail.Add("^" + shortId);
            }

            string body = this.Refs(MdText.Convert(rest, ln, "logseq", true, this.notes), ln).Trim();
            List<string> parts = [];
            if (body.Length > 0)
            {
                parts.Add(body);
            }

            parts.AddRange(tail);
            if (parts.Count > 0 && parts[^1] == "!")
            {
                parts[^1] = "@priority=1";
            }

            this.AddTask(depth, "[" + status + "]" + (parts.Count > 0 ? " " + string.Join(" ", parts) : string.Empty));
            foreach (string prop in props)
            {
                this.Add(Pad(depth + 1) + prop);
            }

            foreach (string d in description)
            {
                this.Add(Pad(depth + 1) + d);
            }

            foreach (Block kid in b.Kids)
            {
                this.Emit(kid, depth, headLevel, textDepth);
            }
        }

        private char MapStatus(string keyword, int ln)
        {
            switch (keyword)
            {
                case "TODO":
                    this.notes.Add(ln, "status-todo", TodoImportFidelity.Exact, keyword, "[ ]", "TODO is an open task.");
                    return ' ';
                case "DOING" or "IN-PROGRESS":
                    this.notes.Add(ln, "status-doing", TodoImportFidelity.Exact, keyword, "[-]", "DOING is the doing box.");
                    return '-';
                case "WAITING" or "WAIT":
                    this.notes.Add(ln, "status-waiting", TodoImportFidelity.Exact, keyword, "[>]", "WAITING is the waiting box.");
                    return '>';
                case "DONE":
                    this.notes.Add(ln, "status-done", TodoImportFidelity.Exact, keyword, "[x]", "DONE is the done box.");
                    return 'x';
                case "CANCELED" or "CANCELLED":
                    this.notes.Add(ln, "status-cancelled", TodoImportFidelity.Exact, keyword, "[~]", "Cancelled is the dropped box, which counts as closed.");
                    return '~';
                case "LATER":
                    this.notes.Add(ln, "status-custom", TodoImportFidelity.Approximated, keyword, "[ ]", "LATER is the open task of the NOW and LATER workflow; Todomark has one workflow, so which one the author used is not kept.");
                    return ' ';
                default:
                    this.notes.Add(ln, "status-custom", TodoImportFidelity.Approximated, keyword, "[-]", "NOW is the doing task of the NOW and LATER workflow; Todomark has one workflow, so which one the author used is not kept.");
                    return '-';
            }
        }

        private void Property(Block b, int line, string key, string value, List<string> tail, List<string> props, string? shortId)
        {
            string source = key + ":: " + value;
            if (key.Equals("id", StringComparison.OrdinalIgnoreCase))
            {
                props.Add("logseq.id:: " + value);
                if (shortId != null)
                {
                    this.notes.Add(line, "block-ref", TodoImportFidelity.Approximated, source, "^" + shortId + " and logseq.id:: " + value, "Other blocks refer to this one, so it gets a short Todomark id; the long id stays in a property so links from other pages can still be found.");
                }
                else
                {
                    this.notes.Add(line, "block-id", TodoImportFidelity.KeptAsText, source, "logseq.id:: " + value, "Nothing in this file refers to the block, so it gets no Todomark id; the long id stays in a property for links from other pages.");
                }

                return;
            }

            if (IsViewState(key))
            {
                this.notes.Add(line, "view-state", TodoImportFidelity.Lost, source, "(dropped)", "Folding, colour and icon are how Logseq shows a block; a Todomark file never stores presentation.");
                return;
            }

            if (key.Equals("tags", StringComparison.OrdinalIgnoreCase))
            {
                string hashes = string.Join(" ", value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(static t => "#[[" + t.Trim('[', ']', '#') + "]]"));
                tail.Add(MdText.Convert(hashes, line, "logseq", true, this.notes));
                return;
            }

            string result = key + ":: " + value;
            props.Add(this.Refs(result, line));
            this.notes.Add(line, "property", TodoImportFidelity.Exact, source, result, "A Logseq block property is a Todomark property line under the task: both use the double colon.");
        }

        private void Clock(int line, string text, List<string> clocks)
        {
            Match m = ClockRegex().Match(text);
            if (!m.Success)
            {
                this.notes.Add(line, "time-tracking", TodoImportFidelity.Lost, text, "(dropped)", "This logbook line is not a clock entry and Todomark has nowhere to keep it.");
                return;
            }

            (string Date, string Time)? start = Stamp(m.Groups["s"].Value);
            (string Date, string Time)? end = m.Groups["e"].Success ? Stamp(m.Groups["e"].Value) : null;
            if (start == null)
            {
                this.notes.Add(line, "time-tracking", TodoImportFidelity.Lost, text, "(dropped)", "The clock time could not be read, and Todomark has nowhere to keep it.");
                return;
            }

            string span = start.Value.Date + "T" + start.Value.Time + ".." + (end == null ? string.Empty : end.Value.Date == start.Value.Date ? end.Value.Time : end.Value.Date + "T" + end.Value.Time);
            string tag = "@logseq.clock=" + span;
            clocks.Add(tag);
            this.notes.Add(line, "time-tracking", TodoImportFidelity.KeptAsText, text, tag, "Todomark has no time spent (the name is held for a later draft), so each clock entry is kept as a dotted tag; the duration can be worked out from it.");
        }

        private static (string Date, string Time)? Stamp(string inner)
        {
            Match m = StampRegex().Match(inner.Trim());
            if (!m.Success || !m.Groups[2].Success)
            {
                return m.Success ? (m.Groups[1].Value, "00:00") : null;
            }

            return (m.Groups[1].Value, m.Groups[2].Value.PadLeft(2, '0') + ":" + m.Groups[3].Value);
        }

        private static Plan ParsePlan(string keyword, string inner, string source)
        {
            string[] tokens = inner.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            string date = tokens.Length > 0 ? tokens[0] : string.Empty;
            string? time = tokens.FirstOrDefault(static t => Regex.IsMatch(t, @"^\d{1,2}:\d{2}"));
            string? repeater = tokens.FirstOrDefault(static t => Regex.IsMatch(t, @"^(?:\.\+|\+\+|\+)\d+[hdwmy]$"));
            string? warning = tokens.FirstOrDefault(static t => Regex.IsMatch(t, @"^-{1,2}\d+[hdwmy]$"));
            return new Plan(keyword, date, time == null ? null : Regex.Match(time, @"^\d{1,2}:\d{2}").Value.PadLeft(5, '0'), repeater, warning, source);
        }

        private void Planning(List<Plan> plans, string? closed, string? closedSource, List<string> tail, int ln)
        {
            Plan? deadline = plans.FirstOrDefault(static p => p.Keyword == "DEADLINE");
            Plan? scheduled = plans.FirstOrDefault(static p => p.Keyword == "SCHEDULED");
            bool remindUsed = false;
            foreach (Plan? plan in new[] { deadline, scheduled })
            {
                if (plan == null)
                {
                    continue;
                }

                bool isDeadline = plan.Keyword == "DEADLINE";
                if (!Regex.IsMatch(plan.Date, @"^\d{4}-\d{2}-\d{2}$"))
                {
                    this.notes.Add(ln, isDeadline ? "due" : "scheduled", TodoImportFidelity.Lost, plan.Source, "(dropped)", "The date is not a plain date, so Todomark cannot read it and the line is not kept.");
                    continue;
                }

                if (isDeadline)
                {
                    tail.Add("-> " + plan.Date);
                    this.notes.Add(ln, "due", TodoImportFidelity.Exact, plan.Source, "-> " + plan.Date, "A deadline is the due date.");
                }
                else
                {
                    tail.Add("@scheduled=" + plan.Date);
                    this.notes.Add(ln, "scheduled", TodoImportFidelity.Exact, plan.Source, "@scheduled=" + plan.Date, "A scheduled date is the reserved @scheduled tag: the task shows in Today from that day on and is never overdue.");
                }

                if (plan.Time != null)
                {
                    bool atFree = !remindUsed && TodoPlanning.IsValidReservedValue("at", plan.Time) && (isDeadline || deadline == null);
                    string tag = atFree ? "@at=" + plan.Time : "@logseq.time=" + plan.Date + "T" + plan.Time;
                    remindUsed = true;
                    tail.Add(tag);
                    if (atFree)
                    {
                        this.notes.Add(ln, "due-time", TodoImportFidelity.Exact, plan.Source, tag, "A time of day is @at, the time on the due date (on the scheduled day when there is no deadline).");
                    }
                    else
                    {
                        this.notes.Add(ln, "due-time", TodoImportFidelity.KeptAsText, plan.Source, tag, "Todomark has one time of day, on the due date; this second time is kept in a dotted tag that no tool acts on.");
                    }
                }

                if (plan.Warning != null)
                {
                    string tag = "@logseq.warning=" + plan.Warning;
                    tail.Add(tag);
                    this.notes.Add(ln, "reminder", TodoImportFidelity.KeptAsText, plan.Source, tag, "Todomark cannot show a task some days before its date, so the warning period is kept as a dotted tag.");
                }
            }

            Plan? repeating = plans.FirstOrDefault(static p => p.Repeater != null && p.Keyword == "DEADLINE") ?? plans.FirstOrDefault(static p => p.Repeater != null);
            if (repeating != null)
            {
                this.Repeater(repeating, deadline != null, tail, ln);
            }

            foreach (Plan other in plans.Where(p => p.Repeater != null && p != repeating))
            {
                tail.Add("@logseq.repeat=" + other.Repeater);
                this.notes.Add(ln, "recurrence", TodoImportFidelity.KeptAsText, other.Source, "@logseq.repeat=" + other.Repeater, "A task has one rule, so the second repeater is kept as a dotted tag.");
            }

            if (closed != null)
            {
                Match stamp = StampRegex().Match(closed);
                if (stamp.Success)
                {
                    string value = stamp.Groups[1].Value + (stamp.Groups[2].Success ? "T" + stamp.Groups[2].Value.PadLeft(2, '0') + ":" + stamp.Groups[3].Value : string.Empty);
                    tail.Add("@done=" + value);
                    this.notes.Add(ln, "completed-date", TodoImportFidelity.Exact, closedSource ?? closed, "@done=" + value, "The time a task was closed is the reserved @done tag.");
                }
            }
        }

        private void Repeater(Plan plan, bool hasDeadline, List<string> tail, int ln)
        {
            Match m = Regex.Match(plan.Repeater!, @"^(\.\+|\+\+|\+)(\d+)([hdwmy])$");
            string kind = m.Groups[1].Value;
            int n = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            string? unit = m.Groups[3].Value switch { "d" => "day", "w" => "week", "m" => "month", "y" => "year", _ => null };
            if (unit == null)
            {
                string raw = "@logseq.repeat=" + plan.Repeater;
                tail.Add(raw);
                this.notes.Add(ln, "recurrence", TodoImportFidelity.KeptAsText, plan.Source, raw, "Todomark rules are in days, weeks, months and years, so an hourly repeat is kept as a dotted tag and the task does not recur.");
                return;
            }

            string name = unit + (n > 1 ? "s" : string.Empty);
            string interval = n > 1 ? n.ToString(CultureInfo.InvariantCulture) + name : name;
            string rule = kind == ".+" ? "after:" + n.ToString(CultureInfo.InvariantCulture) + name : interval;
            tail.Add("@every=" + rule);
            bool onScheduledOnly = plan.Keyword == "SCHEDULED" && !hasDeadline;
            if (onScheduledOnly)
            {
                this.notes.Add(ln, "recurrence", TodoImportFidelity.Exact, plan.Source, "@every=" + rule, "A task with a scheduled date and no due date recurs by moving @scheduled, which is how the scheduled repeater works.");
            }
            else if (kind == "+")
            {
                this.notes.Add(ln, "recurrence-strict", TodoImportFidelity.Approximated, plan.Source, "@every=" + rule, "A plain + repeater adds one step to the old date even when late; Todomark skips the missed dates, like the ++ repeater.");
            }
            else
            {
                this.notes.Add(ln, "recurrence", TodoImportFidelity.Exact, plan.Source, "@every=" + rule, kind == ".+" ? "The .+ repeater counts from the day the task is closed, which is after:." : "The ++ repeater goes to the next date after today, which is how Todomark counts.");
            }

        }
    }
}
