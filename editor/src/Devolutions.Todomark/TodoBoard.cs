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
        // A parent with only subsections under it gets no lane: its lane could only ever be empty.
        List<string> lanes = kind == "section"
            ? SectionNames(doc).Where(n => !hidden.Contains(n) && !IsOnlyParent(doc, n)).ToList()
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
        string kind = LaneKind(doc.Header);

        // The one lane of an empty board has no name: like "No section", it adds no heading and no marker.
        bool named = lane.Length > 0;
        switch (kind)
        {
            case "category" when named && lane != NoCategory:
                body += " @@" + lane;
                break;
            case "person" when named && lane != Nobody:
                body += " #" + lane;
                break;
        }

        // By section the card goes into the lane's own lines, not where quick add would put it (the inbox, or the end of
        // a heading's subsections), so it shows in the lane it was added to.
        (List<string> lines, int line) = kind == "section" && LaneInsertPoint(doc, named ? lane : NoSection) is { } point
            ? (TodoEdits.Insert(doc.Lines, point, "[ ] " + body), point)
            : TodoActions.AddToSection(doc, kind == "section" && named ? lane : null, body, titles: true);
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
        else if (kind == "section" && otherLane)
        {
            (lines, line) = MoveToLane(doc, task, toLane);
        }

        if (kind == "category" && otherLane && TaskAt(lines, line, doc.Eol) is { } categorized)
        {
            lines = TodoUpdate.Apply(categorized.Doc, categorized.Task, new TodoUpdateRequest { Category = toLane == NoCategory ? TodoUpdate.None : toLane }).Lines;
        }
        else if (kind == "person" && otherLane && TaskAt(lines, line, doc.Eol) is { } assigned)
        {
            lines = ToPerson(assigned.Doc, assigned.Task, fromLane, toLane);
        }

        if (status != task.Status.Char && TaskAt(lines, line, doc.Eol) is { } current)
        {
            lines = TodoActions.SetStatus(current.Doc, current.Task, status, who, now);
        }

        return lines.SequenceEqual(doc.Lines) ? null : lines;
    }

    // Where a new or moved card of a section lane goes: after the last line of the lane's own part of the file, which ends
    // at the next heading of any level (a subsection is a lane of its own). "No section" is the part above the first
    // heading. Null for a section the file doesn't have.
    private static int? LaneInsertPoint(TodoDocument doc, string lane)
    {
        if (lane == NoSection)
        {
            return TodoEdits.SectionInsertPoint(doc, null);
        }

        if (doc.Sections.FirstOrDefault(s => string.Equals(s.Name.Trim(), lane.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } heading)
        {
            return null;
        }

        int stop = doc.Sections.FirstOrDefault(s => s.Line > heading.Line)?.Line ?? doc.Lines.Count;
        int point = heading.Line + 1;
        for (int i = heading.Line + 1; i < stop; i++)
        {
            if (!TodoParser.IsBlank(doc.Lines[i]))
            {
                point = i + 1;
            }
        }

        return point;
    }

    // The card's block, subtasks and notes with it, to the end of another section lane; a subtask moved out of its parent
    // becomes a top-level task. A section the file doesn't have is made, as the list's "Move to section" does.
    private static (List<string> Lines, int Line) MoveToLane(TodoDocument doc, TodoTask task, string lane)
    {
        if (lane != NoSection && doc.Sections.All(s => !string.Equals(s.Name.Trim(), lane.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            return TodoUpdate.MoveToSection(doc.Lines, task, lane);
        }

        List<string> block = doc.Lines.Skip(task.Line).Take(task.End - task.Line)
            .Select(l => TodoParser.IndentOf(l).Length >= task.Indent ? l[Math.Min(task.Indent, l.Length)..] : l.TrimStart())
            .ToList();
        List<string> output = TodoEdits.RemoveBlock(doc.Lines, task.Line, task.End);
        TodoDocument after = TodoParser.Parse(output, doc.Eol);
        int point = LaneInsertPoint(after, lane) ?? output.Count;
        output.InsertRange(point, block);
        return (output, point);
    }

    // The person lanes go by a card's first person: the target person is written in front of the others, so the card
    // lands in that lane and keeps its other people. "Nobody" takes every person off, the only way to be in that lane.
    private static List<string> ToPerson(TodoDocument doc, TodoTask task, string from, string person)
    {
        List<string> names = [.. task.People.Select(static p => p.Name!).Where(n => person == Nobody || string.Equals(n, person, StringComparison.OrdinalIgnoreCase) || string.Equals(n, from, StringComparison.OrdinalIgnoreCase))];
        List<string> lines = names.Count > 0 ? TodoUpdate.Apply(doc, task, new TodoUpdateRequest { RemovePeople = names }).Lines : [.. doc.Lines];
        if (person == Nobody || TaskAt(lines, task.Line, doc.Eol) is not { } current)
        {
            return lines;
        }

        string line = lines[task.Line];
        int textStart = line.Length - current.Task.Text.Length;
        if (current.Task.People.FirstOrDefault() is { } first && textStart >= 0 && line[textStart..] == current.Task.Text)
        {
            lines[task.Line] = line.Insert(textStart + first.Start, "#" + person + " ");
            return lines;
        }

        return TodoUpdate.Apply(current.Doc, current.Task, new TodoUpdateRequest { AddPeople = [person] }).Lines;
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

    // Every section of that name has subsections and no task of its own.
    public static bool IsOnlyParent(TodoDocument doc, string name)
    {
        // "No section" also names the lane of the tasks above the first heading: it stays while there are any.
        if (name == NoSection && doc.Tasks.Any(static t => t.Section == null))
        {
            return false;
        }

        List<TodoHeading> named = doc.Sections.Where(s => string.Equals(s.Name, name, StringComparison.Ordinal)).ToList();
        return named.Count > 0 && named.All(h => doc.Sections.Any(c => ReferenceEquals(c.Parent, h)) && !doc.Tasks.Any(t => ReferenceEquals(t.Section, h)));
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
