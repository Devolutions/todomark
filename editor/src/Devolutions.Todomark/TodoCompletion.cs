namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

public sealed record TodoSuggestion(string Insert, string Label, string Detail);

// What to offer while typing a marker: the names already used in the sheet, most used first, so a category or a person
// is spelled the same way everywhere.
public static class TodoCompletion
{
    private static readonly string[] PlanningTags = ["every=", "day=", "scheduled=", "at=", "remind=", "until=", "start=", "estimate="];

    private static readonly string[] DateWords = ["today", "tomorrow", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday", "next week", "next month"];

    // The token being typed ends at the caret. Start is where it begins in the line; null when there is nothing to offer.
    public static (int Start, IReadOnlyList<TodoSuggestion> Items)? Suggest(TodoDocument doc, string line, int caret, DateTime now)
    {
        caret = Math.Clamp(caret, 0, line.Length);
        int start = caret;
        while (start > 0 && !char.IsWhiteSpace(line[start - 1]))
        {
            start--;
        }

        string token = line[start..caret];

        // A due arrow wants a date: "-> fri" offers the next Friday written as yyyy-mm-dd.
        string before = line[..start].TrimEnd();
        if ((before.EndsWith("->", StringComparison.Ordinal) || before.EndsWith("<-", StringComparison.Ordinal)) && !token.StartsWith('@'))
        {
            List<TodoSuggestion> dates = DateWords
                .Where(w => w.StartsWith(token, StringComparison.OrdinalIgnoreCase))
                .Select(w => (Word: w, Due: TodoPlanning.TypedDate("x " + w, now)?.Due))
                .Where(static d => d.Due != null)
                .Select(static d => new TodoSuggestion(d.Due!, d.Word, d.Due!))
                .ToList();
            return dates.Count > 0 ? (start, dates) : null;
        }

        if (token.StartsWith("@@", StringComparison.Ordinal))
        {
            return Offer(start, token[2..], Count(TodoEdits.AllTasks(doc).Select(static t => t.Category)), "@@", "category");
        }

        if (token.StartsWith('@') && !token.Contains('='))
        {
            IEnumerable<string?> used = TodoEdits.AllTasks(doc).SelectMany(static t => t.NonTwinTags).Select(static m => m.Name);
            List<(string Name, int Count)> names = Count(used);
            names.AddRange(PlanningTags.Where(p => names.All(n => !string.Equals(n.Name + "=", p, StringComparison.OrdinalIgnoreCase))).Select(static p => (p, 0)));
            return Offer(start, token[1..], names, "@", "tag");
        }

        if (token.StartsWith('#') && !IsHeadingStart(line, start))
        {
            return Offer(start, token[1..], Count(TodoEdits.AllTasks(doc).SelectMany(static t => t.People).Select(static m => m.Name)), "#", "person");
        }

        return null;
    }

    // Inside an open [[: sheets beside this one and this sheet's headings, or after "name#" the headings of that sheet.
    // Start is just after the [[, so the list filters on what follows it; inserting closes the link unless ]] follows.
    public static (int Start, IReadOnlyList<TodoSuggestion> Items)? SuggestLink(
        TodoDocument doc, string line, int caret, IReadOnlyList<string> sheets, Func<string, IReadOnlyList<string>> headingsOf)
    {
        caret = Math.Clamp(caret, 0, line.Length);
        int open = line.LastIndexOf("[[", Math.Max(0, caret - 1), StringComparison.Ordinal);
        if (open < 0 || caret < open + 2 || line.IndexOf("]]", open, caret - open, StringComparison.Ordinal) >= 0)
        {
            return null;
        }

        int start = open + 2;
        string inner = line[start..caret];
        bool closed = line.AsSpan(caret).TrimStart().StartsWith("]]", StringComparison.Ordinal);
        string close = closed ? string.Empty : "]]";
        List<TodoSuggestion> items = [];
        int hash = inner.IndexOf('#');
        if (hash >= 0)
        {
            string file = inner[..hash];
            IReadOnlyList<string> headings = file.Length == 0 ? doc.Sections.Select(static s => s.Name.Trim()).ToList() : headingsOf(file);
            items.AddRange(headings.Distinct(StringComparer.OrdinalIgnoreCase).Select(h => new TodoSuggestion(file + "#" + h + close, file + "#" + h, file.Length == 0 ? "heading here" : "heading in " + file)));
        }
        else
        {
            items.AddRange(sheets.Select(s => new TodoSuggestion(s + close, s, "sheet")));
            items.AddRange(doc.Sections.Select(static s => s.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Select(h => new TodoSuggestion("#" + h + close, "#" + h, "heading here")));
        }

        items = items.Where(i => i.Label.StartsWith(inner, StringComparison.OrdinalIgnoreCase) || (hash < 0 && i.Label.TrimStart('#').StartsWith(inner, StringComparison.OrdinalIgnoreCase))).ToList();
        return items.Count > 0 ? (start, items) : null;
    }

    // A name as the spec allows it: letters, digits, _ and -, in lower case; "AD Console" gives "ad-console".
    public static string ToName(string text)
    {
        StringBuilder builder = new();
        foreach (char c in text.Trim().ToLower(CultureInfo.InvariantCulture))
        {
            if (char.IsLetterOrDigit(c) || c == '_')
            {
                builder.Append(c);
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        return builder.ToString().Trim('-');
    }

    private static bool IsHeadingStart(string line, int start) => line[..start].Trim().Length == 0;

    private static List<(string Name, int Count)> Count(IEnumerable<string?> names) =>
        names.OfType<string>()
            .GroupBy(static n => n, StringComparer.OrdinalIgnoreCase)
            .Select(static g => (g.First(), g.Count()))
            .OrderByDescending(static n => n.Item2).ThenBy(static n => n.Item1, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static (int, IReadOnlyList<TodoSuggestion>)? Offer(int start, string typed, List<(string Name, int Count)> names, string prefix, string kind)
    {
        List<TodoSuggestion> items = names
            .Where(n => n.Name.StartsWith(typed, StringComparison.OrdinalIgnoreCase) && !string.Equals(n.Name, typed, StringComparison.Ordinal))
            .Select(n => new TodoSuggestion(prefix + n.Name, prefix + n.Name, n.Count > 0 ? kind + " · used " + n.Count + (n.Count == 1 ? " time" : " times") : "planning tag"))
            .ToList();
        return items.Count > 0 ? (start, items) : null;
    }
}
