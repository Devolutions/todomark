namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

public enum TodoPaletteKind
{
    View,
    Sheet,
    Section,
    Task,
    Tag,
    Command,
}

// One line of the command palette: what it shows and, in Tag, what the host needs to act on it.
public sealed record TodoPaletteItem(TodoPaletteKind Kind, string Title, string Detail = "", string? Shortcut = null)
{
    public object? Tag { get; init; }

    // A task's "{Group}" badges, which start its Title, and where the words after them begin.
    public IReadOnlyList<string> Badges { get; init; } = [];

    public int WordsStart { get; init; }

    public static TodoPaletteItem ForTask(TodoTask task, string detail)
    {
        TodoBadgedTitle title = TodoLabels.Badged(task);
        string badges = string.Concat(title.Badges.Select(static b => "{" + b + "} "));
        return new TodoPaletteItem(TodoPaletteKind.Task, badges + title.Words, detail) { Badges = title.Badges, WordsStart = badges.Length };
    }

    // The same place or command across two openings of the palette, for its Recent list.
    public string Key => this.Kind + "|" + this.Title + "|" + this.Detail;
}

public sealed record TodoPaletteMatch(TodoPaletteItem Item, int Score, IReadOnlyList<int> Highlight);

// The palette's search: words that start where the query does come first, then the query inside a word, then its
// letters in order with gaps (fuzzy), so "dev" finds DEVEX before Devolutions before "DVLS OpSec console for investigation".
public static class TodoPaletteSearch
{
    private const int WordScore = 300;

    private const int InsideScore = 200;

    private const int FuzzyScore = 100;

    // ">" keeps only commands, "#" only sections, "@" only tags, as VS Code's palette does with its own prefixes.
    public static (TodoPaletteKind? Only, string Text) ParseQuery(string query)
    {
        string q = query.TrimStart();
        return q.Length == 0 ? (null, string.Empty) : q[0] switch
        {
            '>' => (TodoPaletteKind.Command, q[1..].Trim()),
            '#' => (TodoPaletteKind.Section, q[1..].Trim()),
            '@' => (TodoPaletteKind.Tag, q[1..].Trim()),
            _ => (null, q.Trim()),
        };
    }

    // Null when the title does not match; otherwise a score, higher first, and the title's characters to highlight.
    public static int? Score(string title, string text, out List<int> hits)
    {
        hits = [];

        // "cafe" finds "Café": both sides lose their accents, one character for one, so the highlights stay in place.
        title = Fold(title);
        text = new string(Fold(text).Where(static c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return 0;
        }

        // Every word of the query at the start of a word of the title.
        List<int> wordHits = [];
        if (words.All(w => FindAtWordStart(title, w, wordHits)))
        {
            hits = wordHits;
            return WordScore + Bonus(title, text);
        }

        List<int> insideHits = [];
        if (words.All(w => Find(title, w, 0, insideHits)))
        {
            hits = insideHits;
            return InsideScore + Bonus(title, text);
        }

        // Letters in order, with gaps: fewer and shorter gaps first.
        string letters = string.Concat(words);
        int at = 0;
        int gaps = 0;
        List<int> fuzzyHits = [];
        foreach (char c in letters)
        {
            int found = IndexOfChar(title, c, at);
            if (found < 0)
            {
                return null;
            }

            if (fuzzyHits.Count > 0 && found != fuzzyHits[^1] + 1)
            {
                gaps++;
            }

            fuzzyHits.Add(found);
            at = found + 1;
        }

        hits = fuzzyHits;
        return Math.Max(1, FuzzyScore - (gaps * 10) - (fuzzyHits[^1] - fuzzyHits[0]) / 4);
    }

    // The matches in display order: one group per kind, the group with the best match first (ties keep the kind order),
    // and in each group the best first, ties in the order given. An empty query lists every item, in the order given.
    public static List<TodoPaletteMatch> Search(IEnumerable<TodoPaletteItem> items, string query, int perKind = 8, int tasks = 20)
    {
        (TodoPaletteKind? only, string text) = ParseQuery(query);
        if (only != null && text.Length == 0)
        {
            perKind = int.MaxValue;
            tasks = int.MaxValue;
        }

        List<(TodoPaletteMatch Match, int Index)> found = [];
        int index = 0;
        foreach (TodoPaletteItem item in items)
        {
            if (only is { } kind && item.Kind != kind)
            {
                index++;
                continue;
            }

            // A tag's title starts with "@": the query after the prefix is matched against the name.
            string title = item.Kind == TodoPaletteKind.Tag && item.Title.StartsWith('@') ? item.Title[1..] : item.Title;
            if (Score(title, text, out List<int> hits) is { } score)
            {
                int offset = title.Length == item.Title.Length ? 0 : 1;
                found.Add((new TodoPaletteMatch(item, score, [.. hits.Select(h => h + offset)]), index));
            }

            index++;
        }

        return [.. found
            .GroupBy(static f => f.Match.Item.Kind)
            .OrderByDescending(static g => g.Max(static f => f.Match.Score))
            .ThenBy(static g => g.Key)
            .SelectMany(g => g
                .OrderByDescending(static f => f.Match.Score)
                .ThenBy(static f => f.Index)
                .Take(g.Key == TodoPaletteKind.Task ? tasks : perKind)
                .Select(static f => f.Match))];
    }

    // A whole-title start and a short title rank a little higher among matches of the same kind.
    private static int Bonus(string title, string text) =>
        (title.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 50 : 0) + Math.Max(0, 40 - title.Length) / 4;

    private static bool FindAtWordStart(string title, string word, List<int> hits)
    {
        for (int at = 0; (at = title.IndexOf(word, at, StringComparison.OrdinalIgnoreCase)) >= 0; at++)
        {
            if (at == 0 || !char.IsLetterOrDigit(title[at - 1]) || (char.IsLower(title[at - 1]) && char.IsUpper(title[at])))
            {
                hits.AddRange(Enumerable.Range(at, word.Length));
                return true;
            }
        }

        return false;
    }

    private static bool Find(string title, string word, int from, List<int> hits)
    {
        int at = title.IndexOf(word, from, StringComparison.OrdinalIgnoreCase);
        if (at < 0)
        {
            return false;
        }

        hits.AddRange(Enumerable.Range(at, word.Length));
        return true;
    }

    private static string Fold(string s)
    {
        char[] chars = s.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (chars[i] > 127 && char.IsLetter(chars[i]))
            {
                // Only a letter plus accents: Korean syllables and the like decompose into other letters and stay whole.
                string plain = chars[i].ToString().Normalize(System.Text.NormalizationForm.FormD);
                if (plain.Length > 1 && plain.Skip(1).All(static c => CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark))
                {
                    chars[i] = plain[0];
                }
            }
        }

        return new string(chars);
    }

    private static int IndexOfChar(string title, char c, int from)
    {
        for (int i = from; i < title.Length; i++)
        {
            if (char.ToUpperInvariant(title[i]) == char.ToUpperInvariant(c))
            {
                return i;
            }
        }

        return -1;
    }
}
