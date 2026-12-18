namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Linq;

public sealed record TodoBoardColumn(TodoStatus Status, IReadOnlyList<TodoTask> Tasks);

public sealed record TodoBoardLane(string Name, IReadOnlyList<TodoBoardColumn> Columns);

// A board has one column per status and one lane per value of the header's "lanes" line (section, category or person).
public static class TodoBoard
{
    public static string LaneKind(TodoHeader header)
    {
        return (header.Lanes ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "section" or "sections" => "section",
            "category" or "categories" or "@@" => "category",
            "person" or "people" or "#" => "person",
            _ => "none",
        };
    }

    // Hidden sections: the ones the viewer chose not to see, by name, "No section" included. Whatever the lanes are, their
    // tasks are left out.
    public static List<TodoBoardLane> Build(TodoDocument doc, IReadOnlyCollection<string>? hiddenSections = null)
    {
        string kind = LaneKind(doc.Header);
        HashSet<string> hidden = new(hiddenSections ?? [], StringComparer.OrdinalIgnoreCase);
        List<(string Lane, TodoTask Task)> all = doc.Tasks.Select(t => (LaneOf(t, kind), t)).ToList();
        List<(string Lane, TodoTask Task)> tasks = all.Where(x => !hidden.Contains(x.Task.Section?.Name ?? NoSection)).ToList();

        // By section, a section with no task yet still gets its lane, so a card can be added to it.
        List<string> lanes = kind == "section"
            ? SectionNames(doc).Where(n => !hidden.Contains(n)).ToList()
            : tasks.Select(static x => x.Lane).Distinct().ToList();
        if (lanes.Count == 0 && hidden.Count == 0)
        {
            lanes.Add(string.Empty);
        }

        // Every status the file uses gets a column, plus the first open, active and closed ones (todo, doing, done) so a
        // card always has somewhere to be dragged. Hidden tasks count, so hiding a section doesn't move the columns.
        HashSet<char> main = [.. doc.Statuses.GroupBy(static s => s.Kind).Select(static g => g.First().Char)];
        List<TodoStatus> used = doc.Statuses.Where(s => main.Contains(s.Char) || all.Any(x => x.Task.Status.Char == s.Char)).ToList();
        return lanes.Select(lane => new TodoBoardLane(lane, used
            .Select(s => new TodoBoardColumn(s, tasks.Where(x => x.Lane == lane && x.Task.Status.Char == s.Char).Select(static x => x.Task).ToList()))
            .ToList())).ToList();
    }

    // A card added at the bottom of a column takes that column's status and stays in its lane: under the lane's heading,
    // or with its @@category or #person. A "No section" or "Nobody" lane adds it to the inbox with no marker.
    public static List<string> AddCard(TodoDocument doc, string lane, char status, string text, string who, DateTime now)
    {
        string body = (TodoSettings.IsOn(doc, TodoSettings.TypedDates) ? TodoPlanning.WithTypedDate(text.Trim(), now) : null) ?? text.Trim();
        string? section = null;
        switch (LaneKind(doc.Header))
        {
            case "section" when lane != NoSection:
                section = lane;
                break;
            case "category" when lane != NoCategory:
                body += " @@" + lane;
                break;
            case "person" when lane != Nobody:
                body += " #" + lane;
                break;
        }

        (List<string> lines, int line) = TodoActions.AddToSection(doc, section, body, titles: true);
        if (status == ' ')
        {
            return lines;
        }

        TodoDocument added = TodoParser.Parse(lines, doc.Eol);
        return added.Tasks.FirstOrDefault(t => t.Line == line) is { } task ? TodoActions.SetStatus(added, task, status, who, now) : lines;
    }

    // Several cards at once, in the order given, as one edit: a pasted list becomes one card per line, undone together.
    public static List<string> AddCards(TodoDocument doc, string lane, char status, IEnumerable<string> texts, string who, DateTime now)
    {
        List<string> lines = [.. doc.Lines];
        foreach (string text in texts.Where(static t => t.Trim().Length > 0))
        {
            lines = AddCard(TodoParser.Parse(lines, doc.Eol), lane, status, text, who, now);
        }

        return lines;
    }

    // A card dropped on the board takes the drop column's lane and status, and lands beside a card of that column when one
    // is given. One edit, so one undo. A section lane moves it under the heading; a category or person lane changes the
    // marker. Null when nothing changes.
    public static List<string>? MoveCard(TodoDocument doc, TodoTask task, string fromLane, string toLane, char status, TodoTask? beside, bool after, string who, DateTime now)
    {
        string kind = LaneKind(doc.Header);
        bool otherLane = !string.Equals(fromLane, toLane, StringComparison.Ordinal);
        List<string> lines = [.. doc.Lines];
        int line = task.Line;
        if (beside != null && TodoUpdate.MoveNextToAt(lines, task, beside, after) is { } moved)
        {
            (lines, line) = moved;
        }
        else if (kind == "section" && otherLane && toLane != NoSection)
        {
            (lines, line) = TodoUpdate.MoveToSection(lines, task, toLane);
        }

        TodoUpdateRequest? lane = kind switch
        {
            "category" when otherLane => new TodoUpdateRequest { Category = toLane == NoCategory ? TodoUpdate.None : toLane },
            "person" when otherLane => new TodoUpdateRequest { RemovePeople = fromLane == Nobody ? [] : [fromLane], AddPeople = toLane == Nobody ? [] : [toLane] },
            _ => null,
        };
        if (lane != null && TaskAt(lines, line, doc.Eol) is { } marked)
        {
            lines = TodoUpdate.Apply(marked.Doc, marked.Task, lane).Lines;
        }

        if (status != task.Status.Char && TaskAt(lines, line, doc.Eol) is { } current)
        {
            lines = TodoActions.SetStatus(current.Doc, current.Task, status, who, now);
        }

        return lines.SequenceEqual(doc.Lines) ? null : lines;
    }

    private static (TodoDocument Doc, TodoTask Task)? TaskAt(List<string> lines, int line, string eol)
    {
        TodoDocument doc = TodoParser.Parse(lines, eol);
        return doc.AllTasks().FirstOrDefault(t => t.Line == line) is { } task ? (doc, task) : null;
    }

    // The sections a board can show, in file order: "No section" first when a task is outside every section.
    public static List<string> SectionNames(TodoDocument doc)
    {
        List<string> names = doc.Tasks.Any(static t => t.Section == null) ? [NoSection] : [];
        names.AddRange(doc.Sections.Select(static s => s.Name).Where(static n => n.Trim().Length > 0));
        return names.Distinct(StringComparer.Ordinal).ToList();
    }

    public const string NoSection = "No section";

    private const string NoCategory = "No category";

    private const string Nobody = "Nobody";

    private static string LaneOf(TodoTask task, string kind)
    {
        return kind switch
        {
            "section" => task.Section?.Name ?? NoSection,
            "category" => task.Category ?? NoCategory,
            "person" => task.People.FirstOrDefault()?.Name ?? Nobody,
            _ => string.Empty,
        };
    }
}
