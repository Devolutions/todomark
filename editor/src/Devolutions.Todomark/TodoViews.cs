namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

public sealed record TodoSavedView(string Name, string Query);

// One heading of a view and the tasks under it. Total is the estimate of its open tasks, in minutes.
public sealed record TodoViewGroup(string Name, IReadOnlyList<TodoTask> Tasks, int Total, bool IsSuggestion = false);

// A compiled query. Matches ignores the unsupported terms (filters this tool does not know), which a viewer reports.
public sealed record TodoViewQuery(Func<TodoTask, bool> Matches, IReadOnlyList<string> Unsupported);

public static partial class TodoViews
{
    public const string Today = "Today";

    public const string Planned = "Planned";

    public const string Important = "Important";

    [GeneratedRegex(@"^([A-Za-z][\w.-]*)(:|<=|>=|<|>|=)(.+)$")]
    private static partial Regex FilterShapeRegex();

    [GeneratedRegex(@"^[+-]\d+$")]
    private static partial Regex DayOffsetRegex();

    [GeneratedRegex(@"^\d{4}-\d{2}(?:-\d{2})?$")]
    private static partial Regex DueReferenceRegex();

    public static List<TodoSavedView> SavedViews(TodoHeader header) => [.. header.Views];

    // Groups separated by spaces must all match; terms inside a group, separated by " | ", match when any does.
    public static Func<TodoTask, bool> CompileQuery(string query, DateTime now, bool weekStartsSunday = false, bool prefixNames = false) => Compile(query, now, weekStartsSunday, prefixNames).Matches;

    // prefixNames: @op, @@ho and #an also match the names they start, for a search box that filters while typing.
    public static TodoViewQuery Compile(string query, DateTime now, bool weekStartsSunday = false, bool prefixNames = false)
    {
        List<string> unsupported = [];
        List<List<Func<TodoTask, bool>>> groups = [];
        bool joinPrevious = false;
        foreach (string token in Tokenize(query))
        {
            if (token == "|")
            {
                joinPrevious = groups.Count > 0;
                continue;
            }

            Func<TodoTask, bool>? predicate = CompileTerm(token, now, weekStartsSunday, prefixNames);
            if (predicate == null)
            {
                unsupported.Add(token);
            }

            if (!joinPrevious)
            {
                groups.Add([]);
            }

            joinPrevious = false;
            if (predicate != null)
            {
                groups[^1].Add(predicate);
            }
        }

        // A group made only of unsupported terms says nothing, so it is left out.
        List<List<Func<TodoTask, bool>>> active = groups.Where(static g => g.Count > 0).ToList();
        return new TodoViewQuery(task => active.All(g => g.Exists(p => p(task))), unsupported);
    }

    private static bool NameMatches(string? name, string wanted, bool prefix) =>
        name != null && (prefix ? name.StartsWith(wanted, StringComparison.OrdinalIgnoreCase) : string.Equals(name, wanted, StringComparison.OrdinalIgnoreCase));

    // Splits at spaces outside double quotes, so in:"Next week" and "exact phrase" stay one token.
    private static List<string> Tokenize(string query)
    {
        List<string> tokens = [];
        System.Text.StringBuilder current = new();
        bool quoted = false;
        for (int i = 0; i < query.Length; i++)
        {
            char c = query[i];

            // The todo box holds a space: "[ ]" is one term, alone or after the "-" of "not".
            if (c == '[' && !quoted && current.ToString() is "" or "-" && i + 2 < query.Length && query.AsSpan(i, 3) is "[ ]" && (i + 3 == query.Length || char.IsWhiteSpace(query[i + 3])))
            {
                current.Append("[ ]");
                i += 2;
                continue;
            }

            if (c == '"')
            {
                quoted = !quoted;
            }

            if (char.IsWhiteSpace(c) && !quoted)
            {
                if (current.Length > 0)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                }

                continue;
            }

            current.Append(c);
        }

        if (current.Length > 0)
        {
            tokens.Add(current.ToString());
        }

        return tokens;
    }

    private static string Unquote(string value)
    {
        string inner = value.StartsWith('"') ? value[1..] : value;
        return value.StartsWith('"') && inner.EndsWith('"') ? inner[..^1] : inner;
    }

    // Null when the term is a filter this tool does not know.
    private static Func<TodoTask, bool>? CompileTerm(string term, DateTime now, bool weekStartsSunday, bool prefixNames)
    {
        bool negated = term.Length > 1 && term[0] == '-' && !char.IsDigit(term[1]);
        Func<TodoTask, bool>? predicate = CompileFilter(negated ? term[1..] : term, now, weekStartsSunday, prefixNames);
        if (predicate == null || !negated)
        {
            return predicate;
        }

        return task => !predicate(task);
    }

    private static Func<TodoTask, bool>? CompileFilter(string term, DateTime now, bool weekStartsSunday, bool prefixNames)
    {
        string t = term.ToLowerInvariant();
        if (term.Length == 3 && term[0] == '[' && term[2] == ']')
        {
            return task => task.Char == term[1] || task.Status.Char == term[1];
        }

        if (t is "open" or "active" or "closed")
        {
            return task => task.Status.Kind.ToString().Equals(t, StringComparison.OrdinalIgnoreCase);
        }

        if (t.StartsWith("@@", StringComparison.Ordinal))
        {
            string category = Unquote(t[2..]);
            return task => NameMatches(task.Category, category, prefixNames);
        }

        if (t.StartsWith('@'))
        {
            int eq = t.IndexOf('=');
            string name = eq > 0 ? t[1..eq] : t[1..];
            string? value = eq > 0 ? Unquote(t[(eq + 1)..]) : null;
            return task => task.Tags.Any(x => NameMatches(x.Name, name, prefixNames && value == null)
                && (value == null || string.Equals(x.Value ?? string.Empty, value, StringComparison.OrdinalIgnoreCase)));
        }

        if (t.StartsWith('#'))
        {
            return task => task.People.Any(p => NameMatches(p.Name, t[1..], prefixNames));
        }

        if (t == "!")
        {
            return static task => task.Priority > 0;
        }

        if (t.StartsWith('"'))
        {
            string phrase = Unquote(t);
            return task => Has(task.Text, phrase);
        }

        if (FilterShapeRegex().Match(t) is { Success: true } shape)
        {
            string word = shape.Groups[1].Value;
            string op = shape.Groups[2].Value;
            string value = Unquote(shape.Groups[3].Value);
            if (word == "in" && op == ":")
            {
                return task =>
                {
                    for (TodoHeading? s = task.Section; s != null; s = s.Parent)
                    {
                        if (string.Equals(s.Name, value, StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }

                    return false;
                };
            }

            return word == "due" && op != ":" ? DueFilter(op, value, now, weekStartsSunday) : null;
        }

        return task => Has(task.Text, t);
    }

    // Case and accents do not count: "resume" finds "résumé".
    private static bool Has(string text, string word) =>
        CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, word, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    // A due value compares by its last day (a week, a month or a year is not due before it ends); a yyyy-mm reference
    // is that month's last day.
    private static Func<TodoTask, bool>? DueFilter(string op, string value, DateTime now, bool weekStartsSunday)
    {
        DateOnly reference;
        if (value == "today")
        {
            reference = DateOnly.FromDateTime(now);
        }
        else if (DayOffsetRegex().IsMatch(value))
        {
            DateOnly today = DateOnly.FromDateTime(now);
            if (!int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int offset)
                || (long)today.DayNumber + offset < DateOnly.MinValue.DayNumber
                || (long)today.DayNumber + offset > DateOnly.MaxValue.DayNumber)
            {
                return null;
            }

            reference = today.AddDays(offset);
        }
        else if (DueReferenceRegex().IsMatch(value) && TodoPlanning.DueEnd(value) is { } end)
        {
            reference = end;
        }
        else
        {
            return null;
        }

        return task =>
        {
            if (TodoPlanning.DueEnd(task.Due, weekStartsSunday) is not { } due)
            {
                return false;
            }

            int c = due.CompareTo(reference);
            return op switch
            {
                "<=" => c <= 0,
                ">=" => c >= 0,
                "<" => c < 0,
                ">" => c > 0,
                _ => c == 0,
            };
        };
    }

    // The terms of a saved view this tool could not apply, for a notice; empty for a built-in or unknown view.
    public static IReadOnlyList<string> UnsupportedTerms(TodoDocument doc, string view, DateTime now)
    {
        TodoSavedView? saved = SavedViews(doc.Header).FirstOrDefault(v => v.Name == view);
        return saved == null ? [] : Compile(saved.Query, now).Unsupported;
    }

    // A parent's own estimate replaces its children's; closed tasks count for nothing.
    public static int TotalMinutes(IEnumerable<TodoTask> tasks)
    {
        HashSet<TodoTask> set = [.. tasks];
        int total = 0;
        foreach (TodoTask task in set)
        {
            if (task.IsClosed)
            {
                continue;
            }

            bool coveredByParent = false;
            for (TodoTask? p = task.Parent; p != null; p = p.Parent)
            {
                if (set.Contains(p) && p.Estimate > 0)
                {
                    coveredByParent = true;
                }
            }

            if (!coveredByParent)
            {
                total += task.Estimate;
            }
        }

        return total;
    }

    private static readonly string[] PlannedBuckets = ["Overdue", "Today", "Tomorrow", "Next 7 days", "Later"];

    private static readonly string[] TodayGroups = ["Overdue", "Today", "Plan my day"];

    // Where a group goes among a built-in view's groups, for merging the groups of several sheets: Build's own order.
    // Groups the view doesn't name (a saved view's single group) all rank last, in the order they come.
    public static int GroupOrder(string view, string name)
    {
        string[] order = view switch
        {
            Today => TodayGroups,
            Planned => PlannedBuckets,
            _ => [],
        };
        int index = Array.IndexOf(order, name);
        return index >= 0 ? index : int.MaxValue;
    }

    // Rows of several sheets merged into one group, ordered as Build orders one sheet's: Planned by date, Important by
    // priority; the rest keep their order. The tasks' own sheets give the week start (Planned).
    public static List<T> OrderInGroup<T>(string view, IEnumerable<T> rows, Func<T, TodoTask> task, Func<T, TodoDocument> sheet, DateTime now) => view switch
    {
        Planned => [.. rows.OrderBy(r => TodoPlanning.PlannedDate(task(r), now, TodoPlanning.WeekStartsSunday(sheet(r))))],
        Important => [.. rows.OrderByDescending(r => task(r).Priority)],
        _ => [.. rows],
    };

    public static List<TodoViewGroup> Build(TodoDocument doc, string view, DateTime now)
    {
        List<TodoTask> all = doc.AllTasks().ToList();
        Dictionary<string, TodoTask> byId = doc.TasksById();
        bool weekStartsSunday = TodoPlanning.WeekStartsSunday(doc);
        List<TodoViewGroup> groups = [];

        void AddGroup(string name, List<TodoTask> tasks, bool suggestion = false, bool keepEmpty = false)
        {
            if (tasks.Count > 0 || keepEmpty)
            {
                groups.Add(new TodoViewGroup(name, tasks, TotalMinutes(tasks), suggestion));
            }
        }

        switch (view)
        {
            case Today:
            {
                DateOnly t = DateOnly.FromDateTime(now);
                string todayIso = TodoPlanning.Iso(t);
                bool IsOverdue(TodoTask x) => TodoPlanning.DueEnd(x.Due, weekStartsSunday) is { } end && end < t && TodoPlanning.DayOf(TodoPlanning.Tag(x, "day")) != todayIso;
                List<TodoTask> today = all.Where(x => TodoPlanning.IsToday(x, now, weekStartsSunday)).ToList();
                AddGroup("Overdue", today.Where(IsOverdue).ToList());
                AddGroup("Today", today.Where(x => !IsOverdue(x)).ToList(), keepEmpty: true);
                AddGroup("Plan my day", all.Where(x => TodoPlanning.Suggestion(x, now, byId, weekStartsSunday) != null).ToList(), suggestion: true);
                break;
            }

            case Planned:
                foreach (string bucket in PlannedBuckets)
                {
                    AddGroup(bucket, all.Where(x => TodoPlanning.PlannedBucket(x, now, weekStartsSunday) == bucket).OrderBy(x => TodoPlanning.PlannedDate(x, now, weekStartsSunday)).ToList());
                }

                break;
            case Important:
                AddGroup(Important, all.Where(static x => x.Priority > 0 && !x.IsClosed).OrderByDescending(static x => x.Priority).ToList(), keepEmpty: true);
                break;
            default:
                TodoSavedView? saved = SavedViews(doc.Header).FirstOrDefault(v => v.Name == view);
                if (saved != null)
                {
                    Func<TodoTask, bool> match = Compile(saved.Query, now, weekStartsSunday).Matches;
                    AddGroup(saved.Name, all.Where(match).ToList(), keepEmpty: true);
                }

                break;
        }

        return groups;
    }
}
