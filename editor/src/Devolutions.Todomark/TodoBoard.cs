namespace Devolutions.Todomark;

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

    public static List<TodoBoardLane> Build(TodoDocument doc)
    {
        string kind = LaneKind(doc.Header);
        List<(string Lane, TodoTask Task)> tasks = doc.Tasks.Select(t => (LaneOf(t, kind), t)).ToList();
        List<string> lanes = tasks.Select(static x => x.Lane).Distinct().ToList();
        if (lanes.Count == 0)
        {
            lanes.Add(string.Empty);
        }

        // Every status the file uses gets a column, plus the first open, active and closed ones (todo, doing, done) so a
        // card always has somewhere to be dragged.
        HashSet<char> main = [.. doc.Statuses.GroupBy(static s => s.Kind).Select(static g => g.First().Char)];
        List<TodoStatus> used = doc.Statuses.Where(s => main.Contains(s.Char) || tasks.Any(x => x.Task.Status.Char == s.Char)).ToList();
        return lanes.Select(lane => new TodoBoardLane(lane, used
            .Select(s => new TodoBoardColumn(s, tasks.Where(x => x.Lane == lane && x.Task.Status.Char == s.Char).Select(static x => x.Task).ToList()))
            .ToList())).ToList();
    }

    private static string LaneOf(TodoTask task, string kind)
    {
        return kind switch
        {
            "section" => task.Section?.Name ?? "No section",
            "category" => task.Category ?? "No category",
            "person" => task.People.FirstOrDefault()?.Name ?? "Nobody",
            _ => string.Empty,
        };
    }
}
