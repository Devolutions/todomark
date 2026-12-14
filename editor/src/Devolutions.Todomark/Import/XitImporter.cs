namespace Devolutions.Todomark.Import;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

public sealed partial class XitImporter : ITodoImporter
{
    private const string Ns = "xit";

    public string Id => "xit";

    public string Name => "[x]it!";

    public IReadOnlyList<string> Extensions { get; } = [".xit"];

    [GeneratedRegex(@"^\[([ xX@~?])\](?:\s(.*))?$")]
    private static partial Regex ItemRegex();

    [GeneratedRegex(@"^([!.]+)(?:\s+|$)")]
    private static partial Regex PriorityRegex();

    [GeneratedRegex(@"(?<!\S)#([\p{L}\p{N}_-]+)(?:=(?:""([^""]*)""|'([^']*)'|([^\s""']\S*)))?(?=\s|$)")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"(?<!\S)->\s(\d{4}(?:[-/](?:\d{2}(?:[-/]\d{2})?|[wW]\d{2}|[qQ][1-4]))?)(?=\s|$)")]
    private static partial Regex DueRegex();

    [GeneratedRegex(@"^\s*[-*+]\s\[[ xX]\]", RegexOptions.Multiline)]
    private static partial Regex MarkdownTaskRegex();

    [GeneratedRegex(@"^\[[ xX@~?]\](\s|$)", RegexOptions.Multiline)]
    private static partial Regex AnyItemRegex();

    public bool LooksLike(string text) => AnyItemRegex().IsMatch(text) && !MarkdownTaskRegex().IsMatch(text);

    public TodoImportResult Import(string text, DateTime now)
    {
        List<string> source = PlanningFormatsKit.SplitLines(text);
        ImportNotes notes = new();
        List<string> body = [];
        bool question = false;
        bool groupStart = true;
        int i = 0;
        while (i < source.Count)
        {
            string line = source[i];
            int lineNo = i + 1;
            if (string.IsNullOrWhiteSpace(line))
            {
                if (body.Count > 0 && body[^1].Length > 0)
                {
                    body.Add(string.Empty);
                }

                groupStart = true;
                i++;
                continue;
            }

            Match item = ItemRegex().Match(line);
            if (item.Success)
            {
                List<(int Line, string Text)> continuation = [];
                int j = i + 1;
                while (j < source.Count && !string.IsNullOrWhiteSpace(source[j]) && (source[j][0] == ' ' || source[j][0] == '\t'))
                {
                    continuation.Add((j + 1, source[j]));
                    j++;
                }

                this.ConvertItem(lineNo, item.Groups[1].Value[0], item.Groups[2].Success ? item.Groups[2].Value : string.Empty, continuation, notes, body, ref question);
                i = j;
                groupStart = false;
                continue;
            }

            bool indented = line[0] == ' ' || line[0] == '\t';
            bool titles = !indented && groupStart && i + 1 < source.Count && ItemRegex().IsMatch(source[i + 1]);
            if (titles)
            {
                string title = line.Trim();
                body.Add("# " + title);
                notes.Add(lineNo, "section", TodoImportFidelity.Approximated, title, "# " + title, "A [x]it! group title becomes a heading, which also opens a section that Todomark can link to.");
            }
            else
            {
                string safe = PlanningFormatsKit.SafeBody(line, true, out bool changed);
                body.Add(safe);
                notes.Add(lineNo, "text", TodoImportFidelity.KeptAsText, line.Trim(), safe, changed ? "[x]it! allows only a group title and items; this stray line is kept as text, quoted so it is not read as structure." : "[x]it! allows only a group title and items; this stray line is kept as text.");
            }

            groupStart = false;
            i++;
        }

        while (body.Count > 0 && body[^1].Length == 0)
        {
            body.RemoveAt(body.Count - 1);
        }

        List<string> lines = [];
        if (question)
        {
            lines.AddRange(["---", "status ? question active", "---", string.Empty]);
        }

        lines.AddRange(body);
        return new TodoImportResult(lines, notes.All);
    }

    private void ConvertItem(int lineNo, char box, string rest, List<(int Line, string Text)> continuation, ImportNotes notes, List<string> body, ref bool question)
    {
        char outBox = box switch { 'X' => 'x', '@' => '-', _ => box };
        string boxSource = "[" + box + "]";
        switch (box)
        {
            case 'x' or 'X':
                notes.Add(lineNo, "status-done", TodoImportFidelity.Exact, boxSource, "[x]", "A checked box is a closed task in both formats.");
                break;
            case '@':
                notes.Add(lineNo, "status-doing", TodoImportFidelity.Exact, boxSource, "[-]", "Ongoing in [x]it! is doing in Todomark, written with the standard box.");
                break;
            case '~':
                notes.Add(lineNo, "status-cancelled", TodoImportFidelity.Exact, boxSource, "[~]", "Obsolete in [x]it! is dropped in Todomark: closed, but not done.");
                break;
            case '?':
                question = true;
                notes.Add(lineNo, "status-custom", TodoImportFidelity.Exact, boxSource, "[?] and a header line 'status ? question active'", "[x]it! means in question, not review, so the header renames the box to keep its meaning.");
                break;
            default:
                notes.Add(lineNo, "status-open", TodoImportFidelity.Exact, boxSource, "[ ]", "An empty box is an open task in both formats.");
                break;
        }

        string text = rest;
        int level = 0;
        Match pm = PriorityRegex().Match(text);
        if (pm.Success)
        {
            string token = pm.Groups[1].Value;
            level = token.Count(static c => c == '!');
            text = text[pm.Length..];
            if (token.Contains('.', StringComparison.Ordinal))
            {
                notes.Add(lineNo, "priority-padding", TodoImportFidelity.Approximated, token, level > 0 ? new string('!', Math.Min(level, 3)) : "(none)", "The dots only align the text in [x]it! and mean nothing, so they are removed.");
            }
        }

        List<string> extras = [];
        int priority = Math.Min(level, 3);
        if (level > 3)
        {
            extras.Add("@xit.priority=" + level.ToString(CultureInfo.InvariantCulture));
            notes.Add(lineNo, "priority-levels", TodoImportFidelity.Approximated, new string('!', level), "!!! @xit.priority=" + level, "[x]it! has no limit on priority, Todomark has three levels, so the number is kept in a tag.");
        }
        else if (level > 0)
        {
            notes.Add(lineNo, "priority", TodoImportFidelity.Exact, new string('!', level), new string('!', level), "One to three exclamation marks are the same priority in both formats.");
        }

        List<string> tags = [];
        List<string> dueTokens = [];
        bool hasDue = false;

        string Extract(string line, int ln, bool hoisted)
        {
            string afterTags = TagRegex().Replace(line, m =>
            {
                string rawName = m.Groups[1].Value;
                string? value = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Success ? m.Groups[3].Value : m.Groups[4].Success ? m.Groups[4].Value : null;
                string? name = PlanningFormatsKit.TagName(rawName, Ns, value, out bool changed);
                if (name == null)
                {
                    return m.Value;
                }

                string token = PlanningFormatsKit.FormatTag(name, value);
                tags.Add(token);
                if (changed)
                {
                    notes.Add(ln, "tag-reserved", TodoImportFidelity.Approximated, m.Value, token, "A [x]it! tag whose name and value Todomark would read as its own (due=2027-01-15, every=week...) or whose name it cannot hold is renamed so it does not start meaning something else.");
                }
                else if (value != null)
                {
                    notes.Add(ln, "tag-value", TodoImportFidelity.Exact, m.Value, token, "A [x]it! #tag=value is an @tag=value; in [x]it! it is a tag, in Todomark # alone would mean a person.");
                }
                else
                {
                    notes.Add(ln, "tag", TodoImportFidelity.Exact, m.Value, token, "A [x]it! #tag is an @tag; in Todomark # alone would mean a person.");
                }

                if (hoisted)
                {
                    notes.Add(ln, "continuation-markers", TodoImportFidelity.Approximated, m.Value, token, "Todomark reads markers only on the task line, so a tag found on a continuation line moves up to the task line.");
                }

                return string.Empty;
            });

            return DueRegex().Replace(afterTags, m => this.ConvertDue(m, ln, hoisted, ref hasDue, dueTokens, notes));
        }

        string title = PlanningFormatsKit.Collapse(Extract(text, lineNo, false));
        List<string> description = [];
        foreach ((int cl, string ct) in continuation)
        {
            string remainder = PlanningFormatsKit.Collapse(Extract(ct.Trim(), cl, true));
            if (remainder.Length == 0)
            {
                continue;
            }

            string safe = PlanningFormatsKit.SafeBody(remainder, false, out bool changed);
            description.Add(safe);
            if (changed)
            {
                notes.Add(cl, "text-escape", TodoImportFidelity.Approximated, remainder, safe, "A [x]it! continuation line that starts like a note, a subtask or a property is quoted so Todomark keeps it as description text.");
            }
        }

        List<string> escaped = [];
        string safeTitle = PlanningFormatsKit.EscapeStray(title, escaped, out bool failed);
        foreach (string raw in escaped)
        {
            notes.Add(lineNo, "marker-collision", failed ? TodoImportFidelity.KeptAsText : TodoImportFidelity.Approximated, raw, failed ? raw : "`" + raw + "`", failed ? "Todomark reads this word as a marker but [x]it! does not, and a backtick in the line prevents quoting it." : "Todomark reads this word as a marker but [x]it! does not, so it is quoted in backticks to stay plain text.");
        }

        TodoMarker? link = TodoParser.ParseMarkers(safeTitle).FirstOrDefault(static m => m.Type == TodoMarkerType.Link);
        if (link != null)
        {
            notes.Add(lineNo, "link", TodoImportFidelity.Exact, link.Raw, link.Raw, "A web address is a link in both formats; Todomark leaves it in the text.");
        }

        List<string> rest2 = [.. dueTokens, .. extras];
        body.Add(PlanningFormatsKit.BuildTaskLine(outBox, safeTitle, tags, priority, rest2));
        body.AddRange(description.Select(static d => "    " + d));
    }

    private string ConvertDue(Match m, int ln, bool hoisted, ref bool hasDue, List<string> dueTokens, ImportNotes notes)
    {
        string raw = m.Groups[1].Value;
        string[] parts = raw.Replace('/', '-').ToUpperInvariant().Split('-');
        int year = int.Parse(parts[0], CultureInfo.InvariantCulture);
        List<string> produced = [];
        string why;
        TodoImportFidelity fidelity = TodoImportFidelity.Exact;
        string feature = "due";
        if (parts.Length == 1)
        {
            produced.Add("-> " + parts[0]);
            feature = "due-period";
            why = "A due year is written the same way in both formats, and Todomark places it on 31 December.";
        }
        else if (parts[1].StartsWith('W'))
        {
            int week = int.Parse(parts[1][1..], CultureInfo.InvariantCulture);
            if (week is < 1 or > 53)
            {
                return m.Value;
            }

            produced.Add("-> " + parts[0] + "-W" + parts[1][1..]);
            feature = "due-period";
            why = "A due week is written the same way in both formats.";
        }
        else if (parts[1].StartsWith('Q'))
        {
            int quarter = int.Parse(parts[1][1..], CultureInfo.InvariantCulture);
            produced.Add("-> " + PlanningFormatsKit.LastDayOfQuarter(year, quarter));
            produced.Add("@xit.due-quarter=" + parts[0] + "-Q" + quarter);
            fidelity = TodoImportFidelity.Approximated;
            feature = "due-quarter";
            why = "Todomark has no due quarter, so the due date is the last day of the quarter and the quarter itself is kept in a tag.";
        }
        else if (parts.Length == 2)
        {
            int month = int.Parse(parts[1], CultureInfo.InvariantCulture);
            if (month is < 1 or > 12)
            {
                return m.Value;
            }

            produced.Add("-> " + parts[0] + "-" + parts[1]);
            feature = "due-period";
            why = "A due month is written the same way in both formats.";
        }
        else
        {
            string iso = parts[0] + "-" + parts[1] + "-" + parts[2];
            if (!PlanningFormatsKit.IsRealDate(iso))
            {
                return m.Value;
            }

            produced.Add("-> " + iso);
            why = "A due day is written the same way in both formats.";
        }

        if (hasDue)
        {
            string extra = "@xit.due-extra=" + raw.Replace('/', '-');
            dueTokens.Add(extra);
            notes.Add(ln, "due", TodoImportFidelity.KeptAsText, m.Value.Trim(), extra, "[x]it! reads one due date per item; a second one is kept in a tag so Todomark does not pick between them.");
            return string.Empty;
        }

        hasDue = true;
        dueTokens.AddRange(produced);
        notes.Add(ln, feature, fidelity, m.Value.Trim(), string.Join(" ", produced), why);
        if (hoisted)
        {
            notes.Add(ln, "continuation-markers", TodoImportFidelity.Approximated, m.Value.Trim(), string.Join(" ", produced), "Todomark reads markers only on the task line, so a due date found on a continuation line moves up to the task line.");
        }

        return string.Empty;
    }
}
