namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public enum TodoLabelKind
{
    Badge,
    Tag,
    Category,
}

// A label on one task line. Start and End are columns in the whole line; Name is the text inside the braces for a badge,
// the name after @ or @@ for a tag or a category.
public sealed record TodoLabel(TodoLabelKind Kind, string Name, int Start, int End);

// A title whose badges are drawn apart: the badges in line order, and where its words start and end. A title that is nothing
// but badges keeps them as its words.
public sealed record TodoBadgedTitle(IReadOnlyList<TodoLabel> Badges, string Title, int Start, int End)
{
    public string Words => this.Title[this.Start..this.End];
}

// Three ways to put a word on a task, and the moves between them.
// - A badge, "{Forum}" at the start or the end of the words, is an editor convention: the format reads it as plain text, the
//   editor draws it as a badge. There may be several: "{Inherited} {Asset} Asset from the parent". Braces between words stay
//   text, being often code.
// - A tag, "@forum", and a category, "@@forum", are markers of the format.
// Only tags without a value move: "@area=forum" stays where it is.
public static partial class TodoLabels
{
    // A name of letters, digits, spaces and . _ -, starting with a letter or digit and not ending with a space.
    [GeneratedRegex(@"\G[ \t]*\{(?<name>[\p{L}\p{N}](?:[\p{L}\p{N} _.\-]{0,38}[\p{L}\p{N}_.\-])?)\}")]
    private static partial Regex BadgeRegex();

    // Where the task text starts in a task line, or -1 when the line is not a task.
    public static int TextStart(string line)
    {
        int indent = TodoParser.IndentOf(line).Length;
        return TodoParser.TaskRegex().Match(line, indent, line.Length - indent) is { Success: true } m ? m.Groups[2].Index : -1;
    }

    // The badges leading and ending a task's text, with offsets in that text.
    public static IReadOnlyList<TodoLabel> Badges(string text)
    {
        List<TodoLabel> badges = Leading(text);
        badges.AddRange(AtEnd(text, End(badges)));
        return badges;
    }

    // A task's title with its badges apart, for rows and cards. The end is decided on the line as written: the title has lost
    // its backticks, so "Use `{x}`" would look like a badge there.
    public static TodoBadgedTitle Badged(TodoTask task) => Badged(task.Title, CountAtEnd(task.Text));

    public static int CountAtEnd(string text) => AtEnd(text, End(Leading(text))).Count;

    public static TodoBadgedTitle Badged(string title, int atEnd)
    {
        List<TodoLabel> badges = Leading(title);
        int start = End(badges);
        int end = title.Length;
        if (atEnd > 0)
        {
            List<TodoLabel> last = [.. AtEnd(title, start).TakeLast(atEnd)];
            end = last.Count > 0 ? last[0].Start : end;
            badges.AddRange(last);
        }

        while (start < end && char.IsWhiteSpace(title[start]))
        {
            start++;
        }

        while (end > start && char.IsWhiteSpace(title[end - 1]))
        {
            end--;
        }

        return badges.Count == 0 || start == end ? new TodoBadgedTitle([], title, 0, title.Length) : new TodoBadgedTitle(badges, title, start, end);
    }

    // A title for plain text (a status line, a notification): "{Certificates} Generate" reads "Certificates · Generate".
    public static string Plain(TodoTask task)
    {
        TodoBadgedTitle title = Badged(task);
        return string.Join(" · ", title.Badges.Select(static b => b.Name).Append(title.Words));
    }

    private static int End(List<TodoLabel> badges) => badges.Count == 0 ? 0 : badges[^1].End;

    private static List<TodoLabel> Leading(string text)
    {
        List<TodoLabel> badges = [];
        int at = 0;
        for (Match m = BadgeRegex().Match(text, at); m.Success; m = BadgeRegex().Match(text, at))
        {
            Group name = m.Groups["name"];
            badges.Add(new TodoLabel(TodoLabelKind.Badge, name.Value, name.Index - 1, m.Index + m.Length));
            at = m.Index + m.Length;
        }

        return badges;
    }

    // The badges after the last word, from "from" on. Markers may stand between and after them, so a due date or a tag added at
    // the end of the line leaves the badge one; a link is part of the words. A space comes before, which "${name}" has not.
    private static List<TodoLabel> AtEnd(string text, int from)
    {
        List<TodoLabel> badges = [];
        if (text.IndexOf('}', from) < 0)
        {
            return badges;
        }

        List<TodoMarker> markers = TodoParser.ParseMarkers(text);
        int end = text.Length;
        while (true)
        {
            while (end > from && char.IsWhiteSpace(text[end - 1]))
            {
                end--;
            }

            if (markers.Find(m => m.End == end && m.Start >= from) is { Type: not (TodoMarkerType.SheetLink or TodoMarkerType.Link) } marker)
            {
                end = marker.Start;
                continue;
            }

            // Badges may touch: "{A}{B}" counts whole, or not at all.
            List<TodoLabel> run = [];
            int at = end;
            while (at > from && text[at - 1] == '}' && text.LastIndexOf('{', at - 1) is var open && open >= from
                && BadgeRegex().Match(text, open) is { Success: true } m && m.Index + m.Length == at)
            {
                run.Insert(0, new TodoLabel(TodoLabelKind.Badge, m.Groups["name"].Value, open, at));
                at = open;
            }

            if (run.Count == 0 || (at > 0 && !char.IsWhiteSpace(text[at - 1])))
            {
                return badges;
            }

            badges.InsertRange(0, run);
            end = at;
        }
    }

    // Every badge, value-less tag and category of a task line, in line order.
    public static IReadOnlyList<TodoLabel> On(string line)
    {
        int start = TextStart(line);
        if (start < 0)
        {
            return [];
        }

        string text = line[start..];
        List<TodoLabel> labels = [.. Badges(text).Select(b => b with { Start = b.Start + start, End = b.End + start })];
        foreach (TodoMarker marker in TodoParser.ParseMarkers(text))
        {
            if (marker is { Type: TodoMarkerType.Tag, Value: null, Name: { } tag })
            {
                labels.Add(new TodoLabel(TodoLabelKind.Tag, tag, marker.Start + start, marker.End + start));
            }
            else if (marker is { Type: TodoMarkerType.Category, Name: { } category })
            {
                labels.Add(new TodoLabel(TodoLabelKind.Category, category, marker.Start + start, marker.End + start));
            }
        }

        return labels.OrderBy(static l => l.Start).ToList();
    }

    // The name the label takes as the other kind, or null when it cannot be one: "{Release notes}" is "release-notes" as a
    // tag, "@release-notes" is "{release-notes}" as a badge.
    public static string? NameAs(TodoLabel label, TodoLabelKind to)
    {
        // A tag with a / (@project/alpha) is a path, which no other kind holds: it does not convert at all.
        if (label.Kind == to || (label.Kind == TodoLabelKind.Tag && label.Name.Contains('/', StringComparison.Ordinal)))
        {
            return null;
        }

        if (to == TodoLabelKind.Badge)
        {
            // The whole badge must read back as one: @_ops or a name past 40 characters would be left as plain text.
            string badge = "{" + label.Name + "}";
            return BadgeRegex().Match(badge) is { Success: true } m && m.Length == badge.Length ? label.Name : null;
        }

        string name = MarkerName(label.Name);
        return TodoParser.IsNameValue(name) ? name : null;
    }

    // Names compare as the marker they would be, without case: "{Release notes}" and "@release-notes" are the same label.
    public static bool SameName(string a, string b) => string.Equals(MarkerName(a), MarkerName(b), StringComparison.Ordinal);

    // The category a task line has, if any: converting a label into a category replaces it.
    public static TodoLabel? CategoryOf(string line) => On(line).FirstOrDefault(static l => l.Kind == TodoLabelKind.Category);

    // Turns one label into the other kind, or returns the line unchanged when it cannot. A task's only category: with
    // replaceCategory the old one becomes a tag, so nothing is lost; without it the label becomes a tag instead.
    public static string Convert(string line, TodoLabel label, TodoLabelKind to, bool replaceCategory = true)
    {
        int textStart = TextStart(line);
        if (textStart < 0 || NameAs(label, to) is not { } name)
        {
            return line;
        }

        string without = Remove(line, label.Start, label.End, textStart);
        IReadOnlyList<TodoLabel> others = On(without);
        if (others.Any(l => l.Kind == to && SameName(l.Name, name)))
        {
            return without;
        }

        if (to == TodoLabelKind.Category && others.FirstOrDefault(static l => l.Kind == TodoLabelKind.Category) is { } existing)
        {
            if (!replaceCategory)
            {
                return label.Kind == TodoLabelKind.Tag ? line : Convert(line, label, TodoLabelKind.Tag);
            }

            // The old category becomes a tag, unless the task has that tag already: then it only goes.
            without = others.Any(l => l.Kind == TodoLabelKind.Tag && SameName(l.Name, existing.Name))
                ? Remove(without, existing.Start, existing.End, textStart)
                : without[..existing.Start] + "@" + without[(existing.Start + 2)..];
        }

        if (to == TodoLabelKind.Badge)
        {
            // After the badges already there, in front of the words.
            List<TodoLabel> badges = Leading(without[textStart..]);
            if (badges.Count > 0)
            {
                int after = textStart + End(badges);
                return without[..after] + " {" + name + "}" + without[after..];
            }

            string rest = without[textStart..];
            return without[..textStart] + "{" + name + "}" + (rest.Length > 0 ? " " + rest : string.Empty);
        }

        // Tags and categories go at the end of the line, where the format puts them.
        string body = without.TrimEnd();
        string marker = (to == TodoLabelKind.Category ? "@@" : "@") + name;
        return body.Length <= textStart ? without[..Math.Min(textStart, without.Length)] + marker : body + " " + marker;
    }

    // Every label of one kind with this name on one line. A task that already has a category gets a tag instead.
    public static string ConvertNamed(string line, TodoLabelKind from, string name, TodoLabelKind to) =>
        ConvertWhere(line, from, to, l => SameName(l.Name, name));

    // Every label of one kind on one line; one whose name cannot be the other kind stays.
    public static string ConvertKind(string line, TodoLabelKind from, TodoLabelKind to) => ConvertWhere(line, from, to, static _ => true);

    // Which conversions make sense for a kind, in menu order.
    public static IReadOnlyList<TodoLabelKind> TargetsOf(TodoLabelKind from) => from switch
    {
        TodoLabelKind.Badge => [TodoLabelKind.Tag, TodoLabelKind.Category],
        TodoLabelKind.Tag => [TodoLabelKind.Category, TodoLabelKind.Badge],
        _ => [TodoLabelKind.Tag, TodoLabelKind.Badge],
    };

    // How a label reads in a menu: {Forum}, @forum, @@forum.
    public static string Display(TodoLabelKind kind, string name) => kind switch
    {
        TodoLabelKind.Badge => "{" + name + "}",
        TodoLabelKind.Tag => "@" + name,
        _ => "@@" + name,
    };

    public static string KindName(TodoLabelKind kind, bool plural = false) => kind switch
    {
        TodoLabelKind.Badge => plural ? "badges" : "badge",
        TodoLabelKind.Tag => plural ? "tags" : "tag",
        _ => plural ? "categories" : "category",
    };

    private static string ConvertWhere(string line, TodoLabelKind from, TodoLabelKind to, Func<TodoLabel, bool> match)
    {
        // One at a time from the first, since each change moves the columns of what follows. A label that cannot change is
        // counted and passed over, so the loop always ends; a converted one is of another kind and leaves the list.
        int skip = 0;
        while (On(line).Where(l => l.Kind == from && match(l)).Skip(skip).FirstOrDefault() is { } label)
        {
            string next = Convert(line, label, to, replaceCategory: false);
            if (next == line)
            {
                skip++;
            }

            line = next;
        }

        return line;
    }

    // The label's span and one space beside it, so no double space or stray space is left; never the box's own space.
    private static string Remove(string line, int start, int end, int textStart)
    {
        if (end < line.Length && line[end] == ' ')
        {
            end++;
        }
        else if (start > textStart && line[start - 1] == ' ')
        {
            start--;
        }

        return line[..start] + line[end..];
    }

    // As a marker name: lower case, letters, digits and _ . - kept, anything else one dash; no dash or dot at either end.
    private static string MarkerName(string text)
    {
        StringBuilder builder = new();
        foreach (char c in text.Trim().ToLower(CultureInfo.InvariantCulture))
        {
            if (char.IsLetterOrDigit(c) || c is '_' or '.' or '-')
            {
                builder.Append(c);
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        return builder.ToString().Trim('-', '.');
    }
}
