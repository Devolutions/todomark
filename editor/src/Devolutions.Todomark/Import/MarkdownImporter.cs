namespace Devolutions.Todomark.Import;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

// Notes of one import run; an Exact note is written once per feature, the others every time.
internal sealed class MdNotes
{
    private readonly List<TodoImportNote> items = [];
    private readonly HashSet<string> exactSeen = new(StringComparer.Ordinal);

    public void Add(int line, string feature, TodoImportFidelity fidelity, string source, string result, string why)
    {
        if (fidelity == TodoImportFidelity.Exact && !this.exactSeen.Add(feature))
        {
            return;
        }

        this.items.Add(new TodoImportNote(line, feature, fidelity, source, result, why));
    }

    public IReadOnlyList<TodoImportNote> Sorted() => this.items.OrderBy(static n => n.SourceLine).ToList();
}

// Inline conversion shared by the Markdown and Logseq importers: code, links, tags.
internal static partial class MdText
{

    [GeneratedRegex(@"(?<code>`[^`\r\n]*`)|(?<embed>!\[\[[^\]\r\n]+?\]\])|(?<wiki>\[\[[^\]\r\n]+?\]\])|(?<md>(?<img>!?)\[(?<label>[^\]\r\n]*)\]\((?<target>[^)\s]*)(?:\s+""[^""]*"")?\))|(?<auto><(?<autourl>[a-z][a-z0-9+.-]*:[^\s<>]+)>)|(?<bare>(?<![\w/])[a-z][a-z0-9+.-]*://[^\s<>\])]+)|(?<ref>#\[\[(?<refname>[^\]\r\n]+?)\]\])|(?<tag>(?<=^|\s)#(?<tagname>[\p{L}\p{N}_](?:[\p{L}\p{N}_/-]*[\p{L}\p{N}_])?))|(?<at>(?<=^|\s)@@?[\p{L}\p{N}_][\p{L}\p{N}_.=-]*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InlineRegex();

    // Spans that no metadata or tag may be read from: code, links, embeds.
    public static List<(int Start, int End)> ProtectedSpans(string text)
    {
        List<(int Start, int End)> spans = [];
        foreach (Match m in InlineRegex().Matches(text))
        {
            if (!m.Groups["tag"].Success && !m.Groups["ref"].Success && !m.Groups["at"].Success)
            {
                spans.Add((m.Index, m.Index + m.Length));
            }
        }

        return spans;
    }

    public static bool IsTodomarkLink(string url)
    {
        if (Regex.IsMatch(url, @"^[a-z][a-z0-9+.-]*://\S+$", RegexOptions.IgnoreCase))
        {
            return true;
        }

        int colon = url.IndexOf(':');
        return colon > 0 && colon + 1 < url.Length && url[colon + 1] != '/' && !char.IsWhiteSpace(url[colon + 1])
            && TodoParser.SchemeOnlyLinks.Contains(url[..colon], StringComparer.OrdinalIgnoreCase);
    }

    public static string TagValue(string value) => value.Any(static c => char.IsWhiteSpace(c) || c == '"') ? "\"" + value.Replace('"', '\'') + "\"" : value;

    // A Todomark name: letters, digits, _ - . ; spaces and slashes become hyphens.
    public static string FlatName(string name) => Regex.Replace(name.Trim(), @"[^\p{L}\p{N}_.-]+", "-").Trim('-', '.');

    public static string Convert(string text, int line, string ns, bool logseq, MdNotes notes) => InlineRegex().Replace(text, m => Replace(m, line, ns, logseq, notes));

    private static string Replace(Match m, int line, string ns, bool logseq, MdNotes notes)
    {
        string value = m.Value;
        if (m.Groups["code"].Success)
        {
            return value;
        }

        if (m.Groups["embed"].Success)
        {
            notes.Add(line, "embed", TodoImportFidelity.KeptAsText, value, value, "Todomark cannot show one sheet inside another, so the embed stays as text.");
            return value;
        }

        if (m.Groups["wiki"].Success)
        {
            notes.Add(line, "page-link", TodoImportFidelity.Exact, value, value, "A double-bracket link reads the same in Todomark and points to a sheet, a heading or an id.");
            return value;
        }

        if (m.Groups["md"].Success)
        {
            return MarkdownLink(m, line, notes);
        }

        if (m.Groups["auto"].Success)
        {
            string url = m.Groups["autourl"].Value;
            if (!IsTodomarkLink(url))
            {
                return value;
            }

            notes.Add(line, "link", TodoImportFidelity.Exact, value, url, "A web address is a link in Todomark; the angle brackets are not needed.");
            return url;
        }

        if (m.Groups["bare"].Success)
        {
            notes.Add(line, "link", TodoImportFidelity.Exact, value, value, "A web address is a link in Todomark; the angle brackets are not needed.");
            return value;
        }

        if (m.Groups["ref"].Success)
        {
            return logseq ? TagFrom(m.Groups["refname"].Value, value, line, ns, logseq, notes) : value;
        }

        if (m.Groups["tag"].Success)
        {
            return TagFrom(m.Groups["tagname"].Value, value, line, ns, logseq, notes);
        }

        notes.Add(line, "context", TodoImportFidelity.Exact, value, value, "A word starting with @ is a tag in Todomark, so a GTD context or a mention keeps its look, but is no longer a person.");
        return value;
    }

    private static string TagFrom(string name, string source, int line, string ns, bool logseq, MdNotes notes)
    {
        string flat = Regex.Replace(name.Trim(), @"[^\p{L}\p{N}_./-]+", "-").Trim('-', '.', '/');
        if (flat.Length == 0 || flat.All(static c => char.IsDigit(c)))
        {
            return source;
        }

        if (TodoPlanning.IsReservedTag(flat) && TodoPlanning.IsValidReservedValue(flat, null))
        {
            string reserved = "@" + ns + "." + flat;
            notes.Add(line, "tag", TodoImportFidelity.Approximated, source, reserved, "The tag name is held by Todomark for a later draft, so it gets the importer's prefix.");
            return reserved;
        }

        string result = "@" + flat;
        if (name.Contains(' '))
        {
            notes.Add(line, "tag", TodoImportFidelity.Approximated, source, result, "A Todomark name cannot hold a space, so the multi-word tag is joined with hyphens.");
        }
        else if (logseq)
        {
            notes.Add(line, "tag", TodoImportFidelity.Approximated, source, result, "In Logseq a tag is also a page with backlinks; Todomark keeps the label but not the page.");
        }
        else
        {
            notes.Add(line, "tag", TodoImportFidelity.Exact, source, result, "In Markdown a hashtag is a label, so it becomes an @tag; a #name in Todomark would mean a person.");
        }

        return result;
    }

    private static string MarkdownLink(Match m, int line, MdNotes notes)
    {
        string value = m.Value;
        string label = m.Groups["label"].Value;
        string target = m.Groups["target"].Value;
        if (m.Groups["img"].Length > 0)
        {
            notes.Add(line, "link", TodoImportFidelity.KeptAsText, value, value, "Todomark does not show images, so the image link stays as written.");
            return value;
        }

        if (IsTodomarkLink(target))
        {
            if (label.Length == 0 || label == target)
            {
                notes.Add(line, "link", TodoImportFidelity.Exact, value, target, "A web address is a link in Todomark.");
                return target;
            }

            string result = label + " " + target;
            notes.Add(line, "link", TodoImportFidelity.Approximated, value, result, "Todomark links have no label, so the label stays as text and the address follows it.");
            return result;
        }

        bool relative = target.Length > 0 && target[0] != '#' && !Regex.IsMatch(target, @"^[a-z][a-z0-9+.-]*:", RegexOptions.IgnoreCase);
        if (relative)
        {
            string decoded = Uri.UnescapeDataString(target);
            int hash = decoded.IndexOf('#');
            string file = hash >= 0 ? decoded[..hash] : decoded;
            string fragment = hash >= 0 ? decoded[hash..] : string.Empty;
            string extension = System.IO.Path.GetExtension(file);
            if (file.Length > 0 && (extension.Length == 0 || TodoLinks.Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase)))
            {
                string bare = extension.Equals(".md", StringComparison.OrdinalIgnoreCase) ? file[..^3] : file;
                string link = "[[" + bare + fragment + (label.Length > 0 && label != bare ? "|" + label : string.Empty) + "]]";
                notes.Add(line, "link", TodoImportFidelity.Approximated, value, link, "A relative link to another note becomes a sheet link; a heading slug in it may not match the heading text.");
                return link;
            }
        }

        notes.Add(line, "link", TodoImportFidelity.KeptAsText, value, value, "Todomark has no link to a file, an in-page anchor or an unknown scheme, so it stays as written.");
        return value;
    }
}

public sealed partial class MarkdownImporter : ITodoImporter
{
    private const string Vs = "️?";
    private const string Highest = "\U0001F53A";
    private const string High = "⏫";
    private const string Medium = "\U0001F53C";
    private const string Low = "\U0001F53D";
    private const string Lowest = "⏬";
    private const string DueMark = "\U0001F4C5";
    private const string ScheduledMark = "⏳";
    private const string StartMark = "\U0001F6EB";
    private const string CreatedMark = "➕";
    private const string DoneMark = "✅";
    private const string CancelledMark = "❌";
    private const string RepeatMark = "\U0001F501";
    private const string IdMark = "\U0001F194";
    private const string DependsMark = "⛔";
    private const string CompletionMark = "\U0001F3C1";

    private static readonly Regex EmojiRegex = new(
        "(?<prio>" + Highest + "|" + High + "|" + Medium + "|" + Low + "|" + Lowest + ")" + Vs
        + "|(?<mark>" + DueMark + "|" + ScheduledMark + "|" + StartMark + "|" + CreatedMark + "|" + DoneMark + "|" + CancelledMark + ")" + Vs + @"\s*(?<date>\d{4}-\d{2}-\d{2})"
        + "|" + RepeatMark + Vs + @"\s*(?<rec>[A-Za-z0-9,!]+(?: +[A-Za-z0-9,!]+)*)"
        + "|" + IdMark + Vs + @"\s*(?<id>[A-Za-z0-9_-]+)"
        + "|" + DependsMark + Vs + @"\s*(?<dep>[A-Za-z0-9_-]+(?:\s*,\s*[A-Za-z0-9_-]+)*)"
        + "|" + CompletionMark + Vs + @"\s*(?<oc>[A-Za-z]+)",
        RegexOptions.CultureInvariant);

    private static readonly string[] DayNames = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];

    public string Id => "markdown";

    public string Name => "Markdown task list (GitHub, Obsidian Tasks, Dataview)";

    public IReadOnlyList<string> Extensions { get; } = [".md", ".markdown"];

    public bool LooksLike(string text) => TaskLineRegex().IsMatch(text);

    [GeneratedRegex(@"^[ \t]*(?:[-*+]|\d{1,9}[.)])[ \t]+\[.\](?:[ \t]|$)", RegexOptions.Multiline)]
    private static partial Regex TaskLineRegex();

    [GeneratedRegex(@"^(#{1,6})[ \t]+(.*)$")]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"^(`{3,}|~{3,})")]
    private static partial Regex FenceRegex();

    [GeneratedRegex(@"^([-*+]|\d{1,9}[.)])(?:[ \t]+(.*))?$")]
    private static partial Regex ItemRegex();

    [GeneratedRegex(@"^\[(.)\](?:[ \t]+(.*))?$")]
    private static partial Regex BoxRegex();

    [GeneratedRegex(@"^>[ \t]?(.*)$")]
    private static partial Regex QuoteRegex();

    [GeneratedRegex(@"^([A-Za-z][\w .-]*?)::[ \t]*(.*)$")]
    private static partial Regex FieldLineRegex();

    [GeneratedRegex(@"^\|.*\|$")]
    private static partial Regex TableRegex();

    [GeneratedRegex(@"(?:^|\s)\^([A-Za-z0-9-]+)\s*$")]
    private static partial Regex BlockIdRegex();

    [GeneratedRegex(@"\[(?<k>[A-Za-z][\w -]*?)::[ \t]*(?<v>[^\]\r\n]*?)[ \t]*\]|\((?<k>[A-Za-z][\w -]*?)::[ \t]*(?<v>[^)\r\n]*?)[ \t]*\)")]
    private static partial Regex DataviewRegex();

    [GeneratedRegex(@"^[a-z][a-z0-9.-]*(?:[ :]|$)")]
    private static partial Regex HeaderKeyRegex();

    [GeneratedRegex(@"^[A-Za-z0-9_""'-][^:]*:(?:\s|$)")]
    private static partial Regex YamlKeyRegex();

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

    private static bool InSpan(List<(int Start, int End)> spans, int index) => spans.Exists(s => index >= s.Start && index < s.End);

    // The Todomark recurrence for an Obsidian Tasks rule, and whether it keeps the whole rule.
    private static (string? Rule, bool Exact) MapRecurrence(string text)
    {
        string t = Regex.Replace(text.Trim().ToLowerInvariant(), @"\s+", " ");
        bool afterDone = t.EndsWith(" when done", StringComparison.Ordinal);
        if (afterDone)
        {
            t = t[..^10].TrimEnd();
        }

        if (t.StartsWith("every ", StringComparison.Ordinal))
        {
            t = t[6..];
        }

        Match unit = Regex.Match(t, @"^(?:(\d+) )?(day|week|month|year)s?$");
        if (unit.Success)
        {
            int n = unit.Groups[1].Success ? int.Parse(unit.Groups[1].Value, CultureInfo.InvariantCulture) : 1;
            string name = unit.Groups[2].Value + (n > 1 ? "s" : string.Empty);
            string interval = n > 1 ? n.ToString(CultureInfo.InvariantCulture) + name : name;
            return (afterDone ? "after:" + (n > 1 ? interval : "1" + name) : interval, true);
        }

        if (t is "weekday" or "weekdays")
        {
            return ("weekday", !afterDone);
        }

        Match onDays = Regex.Match(t, @"^(?:(\d+) )?weeks? on (.+)$");
        string dayList = onDays.Success ? onDays.Groups[2].Value : t;
        string[] words = Regex.Split(dayList.Replace(" and ", ","), @"[ ,]+").Where(static w => w.Length > 0).ToArray();
        if (words.Length > 0 && words.All(static w => w.Length >= 3 && DayNames.Any(d => d.StartsWith(w, StringComparison.Ordinal))))
        {
            string days = string.Join(",", words.Select(static w => DayNames.First(d => d.StartsWith(w, StringComparison.Ordinal))));
            int every = onDays.Success && onDays.Groups[1].Success ? int.Parse(onDays.Groups[1].Value, CultureInfo.InvariantCulture) : 1;
            return every > 1 ? (every.ToString(CultureInfo.InvariantCulture) + "weeks", false) : (days, !afterDone);
        }

        if (Regex.IsMatch(t, @"^month on the (?:\d+(?:st|nd|rd|th)|last)$"))
        {
            return (afterDone ? "after:1month" : "month", false);
        }

        return (null, false);
    }

    private sealed record Item(int SrcIndent, bool IsTask, int OutDepth);

    private sealed record Field(int Start, int End, string Key, string Value, string Source, string? Time = null, string? Name = null);

    private sealed class Run
    {
        private readonly List<string> src;
        private readonly List<string> output = [];
        private readonly MdNotes notes = new();
        private readonly List<Item> stack = [];
        private bool inFence;
        private string fenceMark = string.Empty;
        private int fenceSrcIndent;
        private int fenceOutIndent;
        private bool lastWasTable;
        private bool recurrenceNoted;
        private bool atUsed;

        public Run(List<string> src)
        {
            this.src = src;
        }

        public TodoImportResult Execute()
        {
            for (int i = this.FrontMatter(); i < this.src.Count; i++)
            {
                this.Line(i);
            }

            return new TodoImportResult(this.output, this.notes.Sorted());
        }

        private Item? Anc() => this.stack.LastOrDefault(static x => x.IsTask);

        private int FrontMatter()
        {
            if (this.src.Count == 0 || this.src[0].TrimEnd() != "---")
            {
                return 0;
            }

            int close = this.src.FindIndex(1, static l => l.TrimEnd() == "---");
            if (close < 0)
            {
                return 0;
            }

            List<string> body = this.src.GetRange(1, close - 1);
            string? first = body.FirstOrDefault(static l => !TodoParser.IsBlank(l));
            if (first == null || !YamlKeyRegex().IsMatch(first))
            {
                return 0;
            }

            string[] reserved = ["todomark", "status", "view", "set", "lanes", "archive", "weekstart"];
            bool asIs = body.All(l => TodoParser.IsBlank(l) || (HeaderKeyRegex().IsMatch(l) && !reserved.Contains(Regex.Match(l, @"^[a-z][a-z0-9.-]*").Value)));
            this.output.Add("---");
            if (asIs)
            {
                this.output.AddRange(body);
                this.notes.Add(1, "front-matter", TodoImportFidelity.KeptAsText, "YAML front matter, " + body.Count.ToString(CultureInfo.InvariantCulture) + " lines", "kept as header lines", "Every key is unknown to Todomark, so a tool keeps the lines and ignores them; tags and aliases in them are not tags of the tasks.");
            }
            else
            {
                List<string> flat = FlattenYaml(body);
                this.output.AddRange(flat);
                this.notes.Add(1, "front-matter", TodoImportFidelity.Approximated, "YAML front matter, " + body.Count.ToString(CultureInfo.InvariantCulture) + " lines", flat.Count.ToString(CultureInfo.InvariantCulture) + " md.* header lines", "The YAML is not valid header syntax, so each key became an md.key line with its list joined by commas; nothing reads them and the YAML structure is gone.");
            }

            this.output.Add("---");
            return close + 1;
        }

        private static List<string> FlattenYaml(List<string> body)
        {
            List<string> result = [];
            string? parent = null;
            string? key = null;
            List<string> values = [];
            void Flush()
            {
                if (key != null)
                {
                    result.Add("md." + key + ":" + (values.Count > 0 ? " " + string.Join(", ", values) : string.Empty));
                }

                key = null;
                values = [];
            }

            foreach (string line in body.Where(static l => !TodoParser.IsBlank(l)))
            {
                Match top = Regex.Match(line, @"^([A-Za-z0-9_][\w .-]*?):[ \t]*(.*)$");
                Match nested = Regex.Match(line, @"^[ \t]+([A-Za-z0-9_][\w .-]*?):[ \t]*(.*)$");
                string trimmed = line.Trim();
                if (top.Success)
                {
                    Flush();
                    parent = YamlName(top.Groups[1].Value);
                    key = parent;
                    AddValue(values, top.Groups[2].Value);
                }
                else if (trimmed.StartsWith("- ", StringComparison.Ordinal) && key != null)
                {
                    AddValue(values, trimmed[2..]);
                }
                else if (nested.Success && parent != null)
                {
                    Flush();
                    key = parent + "." + YamlName(nested.Groups[1].Value);
                    AddValue(values, nested.Groups[2].Value);
                }
                else
                {
                    Flush();
                    key = "line";
                    AddValue(values, trimmed);
                }
            }

            Flush();
            return result;
        }

        private static string YamlName(string name)
        {
            string flat = Regex.Replace(name.Trim().ToLowerInvariant(), @"[^a-z0-9.-]+", "-").Trim('-', '.');
            return flat.Length == 0 ? "key" : flat;
        }

        private static void AddValue(List<string> values, string raw)
        {
            string v = raw.Trim().Trim('"', '\'');
            if (v.StartsWith('[') && v.EndsWith(']'))
            {
                v = v[1..^1];
            }

            if (v.Length > 0)
            {
                values.Add(v);
            }
        }

        private void Line(int i)
        {
            string raw = this.src[i].TrimEnd();
            int ln = i + 1;
            bool wasTable = this.lastWasTable;
            this.lastWasTable = false;
            if (this.inFence)
            {
                this.FenceLine(raw);
                return;
            }

            if (TodoParser.IsBlank(raw))
            {
                this.Blank(i);
                return;
            }

            (int s, int len) = TodoParser.IndentOf(raw);
            string body = raw[len..];
            while (this.stack.Count > 0 && this.stack[^1].SrcIndent >= s)
            {
                this.stack.RemoveAt(this.stack.Count - 1);
            }

            Match fence = FenceRegex().Match(body);
            if (fence.Success)
            {
                this.OpenFence(fence.Groups[1].Value, body, s, ln);
                return;
            }

            Match heading = s == 0 ? HeadingRegex().Match(body) : Match.Empty;
            if (heading.Success)
            {
                this.stack.Clear();
                this.output.Add(body);
                this.notes.Add(ln, "heading", TodoImportFidelity.Exact, body, body, "A Markdown heading is a Todomark heading and opens a section.");
                return;
            }

            Match item = ItemRegex().Match(body);
            if (item.Success)
            {
                Match box = BoxRegex().Match(item.Groups[2].Success ? item.Groups[2].Value : string.Empty);
                if (box.Success)
                {
                    this.Task(s, item.Groups[1].Value, box, ln);
                }
                else
                {
                    this.Bullet(i, s, raw, body, item.Groups[1].Value, item.Groups[2].Success ? item.Groups[2].Value : string.Empty, ln);
                }

                return;
            }

            Match quote = QuoteRegex().Match(body);
            Item? anc = this.Anc();
            if (quote.Success && anc != null)
            {
                string noteLine = Pad(anc.OutDepth + 1) + "> " + quote.Groups[1].Value;
                this.output.Add(noteLine);
                this.notes.Add(ln, "note", TodoImportFidelity.Exact, body, noteLine.Trim(), "A quote under a task is a note of that task.");
                return;
            }

            this.Plain(raw, body, anc, wasTable, ln);
        }

        private void Plain(string raw, string body, Item? anc, bool wasTable, int ln)
        {
            Match field = FieldLineRegex().Match(body);
            if (anc != null)
            {
                int pad = anc.OutDepth + 1;
                if (field.Success)
                {
                    this.output.Add(Pad(pad) + FieldKey(field.Groups[1].Value) + ":: " + field.Groups[2].Value.Trim());
                    this.notes.Add(ln, "property", TodoImportFidelity.Exact, body, "key:: value", "A Dataview field on its own line is a Todomark property line under the task: both use the double colon.");
                }
                else
                {
                    this.output.Add(Pad(pad) + body);
                    this.notes.Add(ln, "description", TodoImportFidelity.Exact, body, body, "An indented line under a task continues its description.");
                }

                return;
            }

            this.output.Add(raw);
            if (TableRegex().IsMatch(body))
            {
                this.lastWasTable = true;
                if (!wasTable)
                {
                    this.notes.Add(ln, "table", TodoImportFidelity.KeptAsText, body, body, "Todomark has no tables; the rows stay as text lines and no tool lays them out.");
                }
            }
            else if (field.Success)
            {
                this.notes.Add(ln, "property", TodoImportFidelity.KeptAsText, body, body, "A page-level field has no task to belong to, so it stays as a text line.");
            }
            else
            {
                this.notes.Add(ln, "text", TodoImportFidelity.Exact, body, body, "Prose between tasks stays as text lines; a line directly above a task acts as its title.");
            }
        }

        private static string FieldKey(string key)
        {
            string flat = Regex.Replace(key.Trim(), @"[^\w.-]+", "-").Trim('-');
            return flat.Length > 0 && char.IsLetter(flat[0]) ? flat : "f-" + flat;
        }

        private void Blank(int i)
        {
            int j = i + 1;
            while (j < this.src.Count && TodoParser.IsBlank(this.src[j]))
            {
                j++;
            }

            if (j < this.src.Count)
            {
                int n = TodoParser.IndentOf(this.src[j]).Width;
                if (this.stack.Exists(x => x.IsTask && x.SrcIndent < n))
                {
                    this.notes.Add(i + 1, "nesting", TodoImportFidelity.Approximated, "(blank line inside a list)", "removed", "A blank line ends a Todomark block, so the blank line between a task and its nested lines is removed to keep them as its children.");
                    return;
                }
            }

            this.output.Add(string.Empty);
            this.stack.Clear();
        }

        private void OpenFence(string mark, string body, int s, int ln)
        {
            Item? anc = this.Anc();
            this.inFence = true;
            this.fenceMark = mark;
            this.fenceSrcIndent = s;
            this.fenceOutIndent = anc != null ? (anc.OutDepth + 1) * 4 : s;
            this.output.Add(new string(' ', this.fenceOutIndent) + body);
            this.notes.Add(ln, "code-block", TodoImportFidelity.KeptAsText, body.Length > 12 ? body[..12] : body, "kept as text lines", "Todomark has no code blocks; the lines stay as text, and a line that looks like a heading is indented so that it does not open a section.");
        }

        private void FenceLine(string raw)
        {
            string body = raw.TrimStart();
            if (body.StartsWith(this.fenceMark, StringComparison.Ordinal) && body.TrimEnd(this.fenceMark[0]).Trim().Length == 0)
            {
                this.inFence = false;
                this.output.Add(new string(' ', this.fenceOutIndent) + body);
                return;
            }

            if (TodoParser.IsBlank(raw))
            {
                this.output.Add(string.Empty);
                return;
            }

            int strip = Math.Min(this.fenceSrcIndent, TodoParser.IndentOf(raw).Length);
            string content = raw[strip..];
            int pad = this.fenceOutIndent;

            // A code line that looks like a heading would open a section, so it is indented.
            if (pad == 0 && HeadingRegex().IsMatch(content))
            {
                pad = 4;
            }

            this.output.Add(new string(' ', pad) + content);
        }

        private void Task(int s, string marker, Match box, int ln)
        {
            Item? anc = this.Anc();
            int depth = anc == null ? 0 : anc.OutDepth + 1;
            if (anc != null && this.stack.IndexOf(anc) < this.stack.Count - 1)
            {
                this.notes.Add(ln, "nesting", TodoImportFidelity.Approximated, "task under a plain bullet under a task", "subtask of the task", "Todomark nests tasks under tasks only, so the plain bullet in between stays a description line and the task becomes a subtask of the task above it.");
            }
            else if (anc != null)
            {
                this.notes.Add(ln, "nesting", TodoImportFidelity.Exact, "indented task", "indented subtask", "Indentation under a task makes a subtask in both formats.");
            }

            if (marker.Length > 1 || char.IsDigit(marker[0]))
            {
                this.notes.Add(ln, "list-marker", TodoImportFidelity.Exact, marker, "(removed)", "The list marker is dropped; a numbered list keeps its order through the order of lines, but not its numbers.");
            }

            char c = box.Groups[1].Value[0];
            string text = box.Groups[2].Success ? box.Groups[2].Value : string.Empty;
            (string line, List<string> props) = this.BuildTask(c, text, ln);
            this.output.Add(Pad(depth) + line);
            foreach (string prop in props)
            {
                this.output.Add(Pad(depth + 1) + prop);
            }

            this.stack.Add(new Item(s, true, depth));
        }

        private void Bullet(int i, int s, string raw, string body, string marker, string rest, int ln)
        {
            Item? anc = this.Anc();
            if (anc != null)
            {
                int levels = this.stack.Count - 1 - this.stack.IndexOf(anc);
                Match field = FieldLineRegex().Match(rest);
                if (field.Success && levels == 0)
                {
                    this.output.Add(Pad(anc.OutDepth + 1) + FieldKey(field.Groups[1].Value) + ":: " + field.Groups[2].Value.Trim());
                    this.notes.Add(ln, "property", TodoImportFidelity.Exact, body, "key:: value", "A Dataview field in a sub-bullet is a Todomark property line under the task.");
                }
                else
                {
                    string desc = Pad(anc.OutDepth + 1) + new string(' ', levels * 2) + marker + " " + rest;
                    this.output.Add(desc.TrimEnd());
                    this.notes.Add(ln, "non-task-bullet", TodoImportFidelity.Approximated, body, desc.Trim(), "A plain sub-bullet becomes a description line of the task; the bullet stays but nothing reads it as a list.");
                }

                this.stack.Add(new Item(s, false, anc.OutDepth + 1));
                return;
            }

            bool title = rest.Length > 0 && i + 1 < this.src.Count && this.NextIsDeeperTask(i + 1, s);
            if (title)
            {
                this.output.Add(rest);
                this.notes.Add(ln, "non-task-bullet", TodoImportFidelity.Approximated, body, rest, "A bullet that only groups tasks becomes a title line above them; its tasks move up one level.");
            }
            else
            {
                this.output.Add(raw);
                this.notes.Add(ln, "non-task-bullet", TodoImportFidelity.KeptAsText, body, body, "Todomark has no plain list items, so the bullet stays as a text line that no tool reads.");
            }

            this.stack.Add(new Item(s, false, 0));
        }

        private bool NextIsDeeperTask(int j, int s)
        {
            string next = this.src[j];
            if (TodoParser.IndentOf(next).Width <= s)
            {
                return false;
            }

            Match item = ItemRegex().Match(next.Trim());
            return item.Success && item.Groups[2].Success && BoxRegex().IsMatch(item.Groups[2].Value);
        }

        private (char Char, string? Tag) MapStatus(char c, int ln)
        {
            string box = "[" + c + "]";
            switch (c)
            {
                case ' ':
                    this.notes.Add(ln, "status-todo", TodoImportFidelity.Exact, box, box, "An open task is the same box in both formats.");
                    return (' ', null);
                case 'x' or 'X':
                    this.notes.Add(ln, "status-done", TodoImportFidelity.Exact, box, box, "Done is the same box in both formats, and the character the author chose is kept.");
                    return (c, null);
                case '/':
                    this.notes.Add(ln, "status-custom", TodoImportFidelity.Exact, box, "[-]", "The Obsidian Tasks In progress status is the Todomark doing box.");
                    return ('-', null);
                case '-':
                    this.notes.Add(ln, "status-cancelled", TodoImportFidelity.Exact, box, "[~]", "Obsidian Tasks writes cancelled as [-], which Todomark reads as doing, so it becomes the dropped box [~].");
                    return ('~', null);
                case '>':
                    this.notes.Add(ln, "status-custom", TodoImportFidelity.Approximated, box, box, "The forwarded or deferred status is the nearest to Todomark waiting, which uses the same character.");
                    return ('>', null);
                case '?':
                    this.notes.Add(ln, "status-custom", TodoImportFidelity.Approximated, box, box, "A question status is read by Todomark as review, which is close but not the same.");
                    return ('?', null);
                case '!':
                    this.notes.Add(ln, "status-custom", TodoImportFidelity.Approximated, box, "[ ] @obsidian.status=!", "Many Obsidian themes use [!] for important, but Todomark reads [!] as blocked, so the task stays open and the old character becomes a tag.");
                    return (' ', "@obsidian.status=!");
                case '~' or '@':
                    this.notes.Add(ln, "status-custom", TodoImportFidelity.Approximated, box, "[ ] @obsidian.status=" + c, "Todomark gives this character a built-in meaning that Obsidian does not, so the task stays open and the old character becomes a tag.");
                    return (' ', "@obsidian.status=" + c);
            }

            if (char.IsLetterOrDigit(c) || char.IsWhiteSpace(c))
            {
                this.notes.Add(ln, "status-custom", TodoImportFidelity.Approximated, box, "[ ] @obsidian.status=" + c, "A letter or digit is not a box in Todomark unless the header declares it, so the task stays open and the old character becomes a tag.");
                return (' ', "@obsidian.status=" + c);
            }

            this.notes.Add(ln, "status-custom", TodoImportFidelity.Approximated, box, box, "Todomark keeps an unknown status character and treats it as active, but no tool knows what it means.");
            return (c, null);
        }

        private (string Line, List<string> Props) BuildTask(char box, string text, int ln)
        {
            List<string> tail = [];
            List<string> props = [];
            (char status, string? statusTag) = this.MapStatus(box, ln);

            List<string> ids = [];
            Match blockId = BlockIdRegex().Match(text);
            if (blockId.Success)
            {
                ids.Add(blockId.Groups[1].Value);
                text = text[..blockId.Index].TrimEnd();
            }

            List<(int Start, int End)> spans = MdText.ProtectedSpans(text);
            List<Field> found = [];
            foreach (Match m in EmojiRegex.Matches(text))
            {
                if (!InSpan(spans, m.Index))
                {
                    found.Add(EmojiField(m));
                }
            }

            foreach (Match m in DataviewRegex().Matches(text))
            {
                if (!InSpan(spans, m.Index))
                {
                    found.Add(DataviewField(m));
                }
            }

            List<Field> used = [];
            foreach (Field f in found.OrderBy(static f => f.Start))
            {
                if (f.Key is "id" or "depends" or "other" || !used.Exists(u => u.Key == f.Key))
                {
                    used.Add(f);
                }
            }

            string rest = text;
            foreach (Field f in used.OrderByDescending(static f => f.Start))
            {
                int start = f.Start;
                while (start > 0 && rest[start - 1] == ' ')
                {
                    start--;
                }

                rest = rest.Remove(start, f.End - start);
            }

            this.Apply(used, tail, props, ids, ln);
            if (statusTag != null)
            {
                tail.Add(statusTag);
            }

            this.Identify(ids, tail, ln);
            string body = MdText.Convert(rest, ln, "md", false, this.notes).Trim();
            List<string> parts = [];
            if (body.Length > 0)
            {
                parts.Add(body);
            }

            parts.AddRange(tail);

            // A lone ! at the end of the line is punctuation, so a priority that ends up last takes the long form.
            if (parts.Count > 0 && parts[^1] == "!")
            {
                parts[^1] = "@priority=1";
            }

            return ("[" + status + "]" + (parts.Count > 0 ? " " + string.Join(" ", parts) : string.Empty), props);
        }

        private static Field EmojiField(Match m)
        {
            if (m.Groups["prio"].Success)
            {
                string level = m.Groups["prio"].Value switch
                {
                    Highest => "highest",
                    High => "high",
                    Medium => "medium",
                    Low => "low",
                    _ => "lowest",
                };
                return new Field(m.Index, m.Index + m.Length, "priority", level, m.Value);
            }

            if (m.Groups["mark"].Success)
            {
                string key = m.Groups["mark"].Value switch
                {
                    DueMark => "due",
                    ScheduledMark => "scheduled",
                    StartMark => "start",
                    CreatedMark => "created",
                    DoneMark => "done",
                    _ => "cancelled",
                };
                return new Field(m.Index, m.Index + m.Length, key, m.Groups["date"].Value, m.Value);
            }

            if (m.Groups["rec"].Success)
            {
                return new Field(m.Index, m.Index + m.Length, "repeat", m.Groups["rec"].Value.Trim(), m.Value.TrimEnd());
            }

            if (m.Groups["id"].Success)
            {
                return new Field(m.Index, m.Index + m.Length, "id", m.Groups["id"].Value, m.Value);
            }

            if (m.Groups["dep"].Success)
            {
                return new Field(m.Index, m.Index + m.Length, "depends", m.Groups["dep"].Value, m.Value);
            }

            return new Field(m.Index, m.Index + m.Length, "oncompletion", m.Groups["oc"].Value, m.Value);
        }

        private static Field DataviewField(Match m)
        {
            string name = m.Groups["k"].Value.Trim();
            string value = m.Groups["v"].Value.Trim();
            string key = name.ToLowerInvariant().Replace(" ", string.Empty).Replace("-", string.Empty) switch
            {
                "due" => "due",
                "scheduled" => "scheduled",
                "start" => "start",
                "created" => "created",
                "completion" => "done",
                "cancelled" => "cancelled",
                "priority" => "priority",
                "repeat" => "repeat",
                "id" => "id",
                "dependson" => "depends",
                "oncompletion" => "oncompletion",
                _ => "other",
            };
            string? time = null;
            if (key is "due" or "scheduled" or "start" or "created" or "done" or "cancelled")
            {
                Match date = Regex.Match(value, @"^(\d{4}-\d{2}-\d{2})(?:T(\d{2}:\d{2})\S*)?$");
                if (!date.Success)
                {
                    key = "other";
                }
                else
                {
                    value = date.Groups[1].Value;
                    time = date.Groups[2].Success ? date.Groups[2].Value : null;
                }
            }

            if (key == "priority" && !Regex.IsMatch(value, "^(highest|high|medium|low|lowest)$", RegexOptions.IgnoreCase))
            {
                key = "other";
            }

            return new Field(m.Index, m.Index + m.Length, key, key == "priority" ? value.ToLowerInvariant() : value, m.Value, time, name);
        }

        private void Apply(List<Field> used, List<string> tail, List<string> props, List<string> ids, int ln)
        {
            this.atUsed = false;
            Field? Get(string key) => used.FirstOrDefault(f => f.Key == key);
            Field? priority = Get("priority");
            if (priority != null)
            {
                string? marks = priority.Value switch { "highest" => "!!!", "high" => "!!", "medium" => "!", _ => null };
                if (marks != null)
                {
                    tail.Add(marks);
                    this.notes.Add(ln, "priority", TodoImportFidelity.Exact, priority.Source, marks, "Highest, high and medium become !!!, !! and !, so the order is kept; Todomark has no level below normal.");
                }
                else
                {
                    string tag = "@obsidian.priority=" + priority.Value;
                    tail.Add(tag);
                    this.notes.Add(ln, "priority-levels", TodoImportFidelity.KeptAsText, priority.Source, tag, "Todomark priorities only go up from normal, so low and lowest are kept as a dotted tag that no tool acts on.");
                }
            }

            Field? due = Get("due");
            if (due != null)
            {
                tail.Add("-> " + due.Value);
                this.notes.Add(ln, "due", TodoImportFidelity.Exact, due.Source, "-> " + due.Value, "The due date is the same date in both formats.");
                this.KeepTime(due, "due-time", tail, ln, true);
            }

            Field? start = Get("start");
            if (start != null)
            {
                tail.Add("<- " + start.Value);
                this.notes.Add(ln, "start", TodoImportFidelity.Exact, start.Source, "<- " + start.Value, "The start date is the same: the task stays out of Today until then.");
            }

            Field? scheduled = Get("scheduled");
            if (scheduled != null)
            {
                tail.Add("@scheduled=" + scheduled.Value);
                this.notes.Add(ln, "scheduled", TodoImportFidelity.Exact, scheduled.Source, "@scheduled=" + scheduled.Value, "A scheduled date is the reserved @scheduled tag: the task shows in Today from that day on and is never overdue.");
                this.KeepTime(scheduled, "due-time", tail, ln, due == null);
            }

            Field? repeat = Get("repeat");
            if (repeat != null)
            {
                this.Recurrence(repeat, tail, ln);
            }

            Field? done = Get("done");
            Field? cancelled = Get("cancelled");
            if (done != null || cancelled != null)
            {
                Field closing = (done ?? cancelled)!;
                tail.Add("@done=" + closing.Value);
                this.notes.Add(ln, "completed-date", TodoImportFidelity.Exact, closing.Source, "@done=" + closing.Value, "The date the task was closed is the reserved @done tag, whether it was done or cancelled.");
                if (done != null && cancelled != null)
                {
                    tail.Add("@obsidian.cancelled=" + cancelled.Value);
                    this.notes.Add(ln, "completed-date", TodoImportFidelity.KeptAsText, cancelled.Source, "@obsidian.cancelled=" + cancelled.Value, "A task can only have one @done date, so the second closing date is kept as a dotted tag.");
                }
            }

            Field? created = Get("created");
            if (created != null && TodoPlanning.IsValidReservedValue("created", created.Value))
            {
                tail.Add("@created=" + created.Value);
                this.notes.Add(ln, "created-date", TodoImportFidelity.Exact, created.Source, "@created=" + created.Value, "The creation date is the reserved @created tag.");
            }
            else if (created != null)
            {
                tail.Add("@obsidian.created=" + created.Value);
                this.notes.Add(ln, "created-date", TodoImportFidelity.KeptAsText, created.Source, "@obsidian.created=" + created.Value, "This creation value is not a date Todomark can read, so it is kept as a dotted tag that no tool acts on.");
            }

            Field? completion = Get("oncompletion");
            if (completion != null)
            {
                string tag = "@obsidian.oncompletion=" + completion.Value.ToLowerInvariant();
                tail.Add(tag);
                this.notes.Add(ln, "on-completion", TodoImportFidelity.KeptAsText, completion.Source, tag, "Todomark cannot delete or keep a task by itself when it is closed, so the choice is kept as a dotted tag.");
            }

            foreach (Field other in used.Where(static f => f.Key == "other"))
            {
                string key = FieldKey(other.Name ?? "field");
                props.Add(key + ":: " + other.Value);
                this.notes.Add(ln, "property", TodoImportFidelity.Approximated, other.Source, key + ":: " + other.Value, "An inline Dataview field moves to a property line under the task, because Todomark properties are lines, not inline.");
            }

            foreach (Field id in used.Where(static f => f.Key == "id"))
            {
                ids.Add(id.Value);
            }

            foreach (Field dep in used.Where(static f => f.Key == "depends"))
            {
                foreach (string d in dep.Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    if (TodoParser.IsIdValue(d))
                    {
                        tail.Add("<< ^" + d);
                        this.notes.Add(ln, "dependency", TodoImportFidelity.Exact, dep.Source, "<< ^" + d, "Depends on is the same as After: the task waits until the other one is closed.");
                    }
                    else
                    {
                        tail.Add("@obsidian.dependson=" + d);
                        this.notes.Add(ln, "dependency", TodoImportFidelity.KeptAsText, dep.Source, "@obsidian.dependson=" + d, "A Todomark id is 2 to 32 letters, digits, - or _, so this id cannot be a dependency and is kept as a dotted tag.");
                    }
                }
            }
        }

        private void KeepTime(Field f, string feature, List<string> tail, int ln, bool atFree)
        {
            if (f.Time != null)
            {
                string time = f.Time.PadLeft(5, '0');
                if (atFree && !this.atUsed && TodoPlanning.IsValidReservedValue("at", time))
                {
                    this.atUsed = true;
                    tail.Add("@at=" + time);
                    this.notes.Add(ln, feature, TodoImportFidelity.Exact, f.Source, "@at=" + time, "A time of day is @at, the time on the due date (on the scheduled day when there is no due date).");
                    return;
                }

                string tag = "@obsidian.time=" + f.Time;
                tail.Add(tag);
                this.notes.Add(ln, feature, TodoImportFidelity.KeptAsText, f.Source, tag, "Todomark has one time of day, on the due date; this one belongs to another date, so it is kept as a dotted tag.");
            }
        }

        private void Identify(List<string> ids, List<string> tail, int ln)
        {
            bool first = true;
            foreach (string id in ids)
            {
                if (first && TodoParser.IsIdValue(id))
                {
                    tail.Add("^" + id);
                    this.notes.Add(ln, "id", TodoImportFidelity.Exact, "^" + id, "^" + id, "A block or task id is a Todomark id, so links and dependencies still reach the task.");
                    first = false;
                }
                else
                {
                    string tag = "@obsidian.id=" + id;
                    tail.Add(tag);
                    this.notes.Add(ln, "id", TodoImportFidelity.KeptAsText, id, tag, "A Todomark id is 2 to 32 letters, digits, - or _ and a task has one, so this id is kept as a dotted tag.");
                }
            }
        }

        private void Recurrence(Field repeat, List<string> tail, int ln)
        {
            (string? rule, bool exact) = MapRecurrence(repeat.Value);
            if (rule == null)
            {
                string tag = "@obsidian.recurrence=" + MdText.TagValue(repeat.Value);
                tail.Add(tag);
                this.notes.Add(ln, "recurrence", TodoImportFidelity.KeptAsText, repeat.Source, tag, "Todomark has no way to say this repeat rule, so the text is kept as a dotted tag and the task does not recur.");
                return;
            }

            tail.Add("@every=" + rule);
            if (exact)
            {
                this.notes.Add(ln, "recurrence", TodoImportFidelity.Exact, repeat.Source, "@every=" + rule, "The repeat rule is a Todomark @every rule; when done becomes after:.");
            }
            else
            {
                string tag = "@obsidian.recurrence=" + MdText.TagValue(repeat.Value);
                tail.Add(tag);
                this.notes.Add(ln, "recurrence", TodoImportFidelity.Approximated, repeat.Source, "@every=" + rule + " " + tag, "Todomark rules cannot say a day of the month, every other week on a day, or after-done on a weekday, so the nearest rule is used and the original text is kept as a dotted tag.");
            }

            if (!this.recurrenceNoted)
            {
                this.recurrenceNoted = true;
                this.notes.Add(ln, "recurrence-strict", TodoImportFidelity.Approximated, repeat.Source, "@every=" + rule, "Obsidian adds a new task line after each repeat and counts from the old date even when late; Todomark reopens the same line and skips missed dates.");
            }
        }
    }
}
