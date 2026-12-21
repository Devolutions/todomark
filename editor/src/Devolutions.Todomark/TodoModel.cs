namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;

public enum TodoStatusKind
{
    Open,
    Active,
    Closed,
}

public sealed record TodoStatus(char Char, string Name, TodoStatusKind Kind, bool Unknown = false);

public enum TodoMarkerType
{
    Link,
    Category,
    Tag,
    Person,
    Priority,
    After,
    Start,
    Estimate,
    Due,
    Id,
    SheetLink,
}

// Start and End are offsets in the task text (the part after "[x] ").
public sealed record TodoMarker(TodoMarkerType Type, string Raw, int Start, int End)
{
    public string? Name { get; init; }

    public string? Value { get; init; }

    public int Level { get; init; }

    public int Minutes { get; init; }
}

public sealed record TodoNote(int Line, string Text, string? Date, string? Who, string Body);

public sealed record TodoProperty(int Line, string Name, string Value);

public sealed record TodoDescription(int Line, string Text);

public sealed class TodoHeading
{
    public required int Line { get; init; }

    public required int Level { get; init; }

    public required string Name { get; init; }

    public string? Id { get; init; }

    public TodoHeading? Parent { get; init; }

    public IReadOnlyList<string> Path { get; set; } = [];
}

public sealed class TodoTitleGroup
{
    public required int Line { get; init; }

    public required string Name { get; init; }

    public TodoHeading? Section { get; init; }
}

public sealed class TodoHeader
{
    public int Start { get; set; } = -1;

    // First line after the header (0 when there is none).
    public int End { get; set; }

    // The draft named by a "todomark <draft>" line.
    public string? Version { get; set; }

    public List<TodoStatus> Statuses { get; } = [];

    public List<TodoSavedView> Views { get; } = [];

    // Every "set name = value" line plus the older bare lanes, archive and weekstart lines, under those names.
    public Dictionary<string, string> Settings { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string? Lanes { get; set; }

    public string? Archive { get; set; }

    public string? WeekStart { get; set; }

    // "section <name> = <markers>" lines: what a section carries without touching its heading, such as @color=blue.
    public Dictionary<string, string> SectionProps { get; } = new(StringComparer.OrdinalIgnoreCase);

    // Header lines other than status, todomark, lanes, archive and weekstart: set, view and unknown keys.
    public List<string> Extra { get; } = [];
}

public sealed class TodoTask
{
    public required int Line { get; init; }

    // Line after the task's last child line.
    public int End { get; set; }

    public required int Indent { get; init; }

    public required char Char { get; init; }

    public required TodoStatus Status { get; init; }

    public required string Text { get; init; }

    public required string Title { get; init; }

    public required IReadOnlyList<TodoMarker> Markers { get; init; }

    // Every tag marker, twins included, so a viewer can draw a chip for each.
    public List<TodoMarker> Tags { get; } = [];

    // The tags that are not twins of a shorthand: what the data model lists as tags.
    public List<TodoMarker> NonTwinTags { get; } = [];

    // Shorthand people and @who twins, in line order; a twin is a Person marker at the tag's position.
    public List<TodoMarker> People { get; } = [];

    public List<TodoMarker> Links { get; } = [];

    public string? Category { get; init; }

    public string? Due { get; init; }

    public int Priority { get; init; }

    public string? Id { get; init; }

    public string? Start { get; init; }

    public List<string> After { get; } = [];

    // Minutes; several estimates add up.
    public int Estimate { get; init; }

    public List<TodoProperty> Properties { get; } = [];

    public List<TodoTask> Children { get; } = [];

    public List<TodoNote> Notes { get; } = [];

    public List<TodoDescription> Description { get; } = [];

    public TodoTask? Parent { get; set; }

    public TodoHeading? Section { get; set; }

    public TodoTitleGroup? TitleGroup { get; set; }

    public bool IsClosed => this.Status.Kind == TodoStatusKind.Closed;

    // Closed by finishing it ([x] or [X]); dropped ([~]) and other closed statuses were closed without doing the work.
    public bool IsDone => this.IsClosed && this.Char is 'x' or 'X';

    // What a box shows on screen: a tick when done, a cross when dropped, the character itself for any other status.
    public string BoxGlyph => this.IsDone ? "✓" : this.Char == '~' && this.IsClosed ? "×" : this.Char == ' ' ? string.Empty : this.Char.ToString();
}

public enum TodoLineKind
{
    Header,
    Blank,
    Heading,
    Title,
    Text,
    Task,
    Note,
    Property,
    Description,
}

// What one line of the file is, for the editor.
public sealed record TodoLineInfo(TodoLineKind Kind, TodoTask? Task = null, TodoHeading? Heading = null);

public sealed class TodoDocument
{
    public required IReadOnlyList<string> Lines { get; init; }

    public required string Eol { get; init; }

    public required TodoHeader Header { get; init; }

    public required IReadOnlyList<TodoStatus> Statuses { get; init; }

    public required IReadOnlyList<TodoHeading> Sections { get; init; }

    // Top-level tasks; subtasks are in Children.
    public required IReadOnlyList<TodoTask> Tasks { get; init; }

    public required IReadOnlyList<TodoLineInfo> LineInfo { get; init; }

    public IEnumerable<TodoTask> AllTasks()
    {
        Stack<TodoTask> stack = new();
        for (int i = this.Tasks.Count - 1; i >= 0; i--)
        {
            stack.Push(this.Tasks[i]);
        }

        while (stack.Count > 0)
        {
            TodoTask task = stack.Pop();
            yield return task;
            for (int i = task.Children.Count - 1; i >= 0; i--)
            {
                stack.Push(task.Children[i]);
            }
        }
    }

    // Ids compare without case and the first task in file order owns a duplicate.
    public Dictionary<string, TodoTask> TasksById()
    {
        Dictionary<string, TodoTask> map = new(StringComparer.OrdinalIgnoreCase);
        foreach (TodoTask task in this.AllTasks())
        {
            if (task.Id != null)
            {
                map.TryAdd(task.Id, task);
            }
        }

        return map;
    }

    // Ids used on more than one line (tasks, headings, text lines), without case; the first line owns the id.
    public List<TodoDuplicateId> DuplicateIds() => TodoLinks.DuplicateIds(this);

    public string Text => string.Join(this.Eol, this.Lines);
}

// Lines are 0-based, in file order; the first one is the owner of the id.
public sealed record TodoDuplicateId(string Id, IReadOnlyList<int> Lines);
