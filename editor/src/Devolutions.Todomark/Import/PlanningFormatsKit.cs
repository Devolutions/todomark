namespace Devolutions.Todomark.Import;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

// Collects the notes of one import. An Exact note is kept once per feature, the first time it is seen.
internal sealed class ImportNotes
{
    private readonly List<TodoImportNote> notes = [];
    private readonly HashSet<string> exactSeen = new(StringComparer.Ordinal);
    private readonly HashSet<string> onceSeen = new(StringComparer.Ordinal);

    public IReadOnlyList<TodoImportNote> All => this.notes;

    public void Add(int line, string feature, TodoImportFidelity fidelity, string source, string result, string why)
    {
        if (fidelity == TodoImportFidelity.Exact && !this.exactSeen.Add(feature))
        {
            return;
        }

        this.notes.Add(new TodoImportNote(line, feature, fidelity, PlanningFormatsKit.Clip(source), PlanningFormatsKit.Clip(result), why));
    }

    // For data every record carries (ids, sort keys, sync stamps), one note for the whole file is enough.
    public void AddOnce(int line, string feature, TodoImportFidelity fidelity, string source, string result, string why)
    {
        if (this.onceSeen.Add(feature))
        {
            this.Add(line, feature, fidelity, source, result, why);
        }
    }
}

// What the xit, org and Todoist importers share: tag names, escaping text that Todomark would read as a marker, and the task line.
internal static partial class PlanningFormatsKit
{
    [GeneratedRegex(@"^\[.\](\s|$)")]
    private static partial Regex BoxStartRegex();

    [GeneratedRegex(@"^[A-Za-z][\w.-]*::(\s|$)")]
    private static partial Regex PropertyStartRegex();

    [GeneratedRegex(@"^#{1,6}(?:\s|\p{L})")]
    private static partial Regex HeadingStartRegex();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex SpaceRunRegex();

    public static bool IsReserved(string name) => TodoPlanning.IsReservedTag(name);

    public static string Clip(string text)
    {
        string flat = text.Replace('\t', ' ').Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", " / ", StringComparison.Ordinal);
        return flat.Length <= 140 ? flat : flat[..137] + "...";
    }

    public static string Collapse(string text) => SpaceRunRegex().Replace(text, " ").Trim();

    // A reserved name gets the importer's namespace only when the tag's value would make it mean something (`@done=2027-01-01`,
    // `@every=week`); with no value or another form it is an ordinary tag already, so it keeps its name. A tag name may hold
    // / inside (`@project/alpha`).
    public static string? TagName(string raw, string ns, string? value, out bool changed)
    {
        int start = 0;
        while (start < raw.Length && !char.IsLetterOrDigit(raw[start]) && raw[start] != '_')
        {
            start++;
        }

        StringBuilder sb = new();
        foreach (char c in raw[start..])
        {
            sb.Append(char.IsLetterOrDigit(c) || c is '_' or '-' or '.' or '/' ? c : '_');
        }

        string name = sb.ToString().TrimEnd('.', '-', '/');
        if (name.Length == 0)
        {
            changed = true;
            return null;
        }

        changed = !string.Equals(name, raw, StringComparison.Ordinal);
        if (IsReserved(name) && TodoPlanning.IsValidReservedValue(name, value))
        {
            name = ns + "." + name;
            changed = true;
        }

        return name;
    }

    public static string? TagName(string raw, string ns, out bool changed) => TagName(raw, ns, null, out changed);

    public static string FormatTag(string name, string? value)
    {
        if (value == null)
        {
            return "@" + name;
        }

        string v = value.Replace('"', '\'');
        return v.Length == 0 || v.Any(char.IsWhiteSpace) ? "@" + name + "=\"" + v + "\"" : "@" + name + "=" + v;
    }

    // A person name from a display name: "Jane Doe" becomes jane-doe. Names start with a letter.
    public static string? Slug(string text)
    {
        StringBuilder sb = new();
        bool dash = false;
        foreach (char c in text.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c) || c == '_')
            {
                if (dash && sb.Length > 0)
                {
                    sb.Append('-');
                }

                sb.Append(c);
                dash = false;
            }
            else
            {
                dash = true;
            }
        }

        if (sb.Length == 0)
        {
            return null;
        }

        return char.IsLetter(sb[0]) ? sb.ToString() : "u-" + sb;
    }

    public static string EstimateToken(int minutes)
    {
        return minutes % 60 == 0 ? "~" + (minutes / 60).ToString(CultureInfo.InvariantCulture) + "h" : "~" + minutes.ToString(CultureInfo.InvariantCulture) + "m";
    }

    public static bool IsRealDate(string iso) => DateOnly.TryParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    // Words in `text` that Todomark would read as a marker, but the source format treats as plain text, are put in backticks.
    public static string EscapeStray(string text, List<string> escaped, out bool failed)
    {
        failed = false;
        List<TodoMarker> stray = TodoParser.ParseMarkers(text).Where(static m => m.Type != TodoMarkerType.Link).ToList();
        if (stray.Count == 0)
        {
            return text;
        }

        // A backtick without a partner would pair with the ones added here.
        if (text.Count(static c => c == '`') % 2 == 1 || stray.Any(static m => m.Raw.Contains('`', StringComparison.Ordinal)))
        {
            failed = true;
            escaped.AddRange(stray.Select(static m => m.Raw));
            return text;
        }

        string result = text;
        for (int i = stray.Count - 1; i >= 0; i--)
        {
            TodoMarker m = stray[i];
            result = result[..m.Start] + "`" + m.Raw + "`" + result[m.End..];
            escaped.Insert(0, m.Raw);
        }

        if (TodoParser.ParseMarkers(result).Any(static m => m.Type != TodoMarkerType.Link))
        {
            failed = true;
        }

        return result;
    }

    // Backticks keep a line that would read as a note, a subtask, a property or a heading as plain description text.
    public static string SafeBody(string line, bool column0, out bool changed)
    {
        string t = line.Trim();
        bool risky = t.StartsWith('>') || BoxStartRegex().IsMatch(t) || PropertyStartRegex().IsMatch(t) || (column0 && (HeadingStartRegex().IsMatch(t) || t == "---"));
        changed = risky;
        return risky ? "`" + t + "`" : t;
    }

    public static string BuildTaskLine(char box, string title, IReadOnlyList<string> tags, int priority, IReadOnlyList<string> rest)
    {
        List<string> parts = [];
        if (title.Length > 0)
        {
            parts.Add(title);
        }

        parts.AddRange(tags);
        string? pr = priority is >= 1 and <= 3 ? new string('!', priority) : null;
        if (pr != null)
        {
            parts.Add(pr);
        }

        parts.AddRange(rest);

        // A single ! that ends the line is punctuation, so it moves to the front, or becomes the long form when alone.
        if (pr == "!" && parts[^1] == "!")
        {
            if (parts.Count == 1)
            {
                parts[0] = "@priority=1";
            }
            else
            {
                parts.RemoveAt(parts.Count - 1);
                parts.Insert(0, "!");
            }
        }

        return "[" + box + "]" + (parts.Count > 0 ? " " + string.Join(" ", parts) : string.Empty);
    }

    public static string LastDayOfQuarter(int year, int quarter)
    {
        int month = quarter * 3;
        return new DateOnly(year, month, DateTime.DaysInMonth(year, month)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    public static List<string> SplitLines(string text)
    {
        List<string> lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n').ToList();
        while (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }
}
