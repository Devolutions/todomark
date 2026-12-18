namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Linq;

// What to change on one task. Null leaves a field as it is; "none" (or 0 for priority) removes it.
public sealed class TodoUpdateRequest
{
    public string? Title { get; init; }

    public string? Due { get; init; }

    public int? Priority { get; init; }

    public string? Category { get; init; }

    // 2h, 1.5d, 30m.
    public string? Estimate { get; init; }

    public IReadOnlyList<string> AddTags { get; init; } = [];

    public IReadOnlyList<string> RemoveTags { get; init; } = [];

    public IReadOnlyList<string> AddPeople { get; init; } = [];

    public IReadOnlyList<string> RemovePeople { get; init; } = [];

    public string? Section { get; init; }
}

// Changes the fields of one task by editing its own line, and moves its block when a section is given: every other line
// stays byte for byte, so an agent's update merges with an editor that has the file open.
public static class TodoUpdate
{
    public const string None = "none";

    public static (List<string> Lines, int Line) Apply(TodoDocument doc, TodoTask task, TodoUpdateRequest request)
    {
        string text = ApplyText(task, request);
        List<string> lines = text == task.Text ? [.. doc.Lines] : TodoEdits.SetText(doc.Lines, task.Line, text);
        return request.Section is { } section ? MoveToSection(lines, task, section) : (lines, task.Line);
    }

    // The task's new text after its box; Section is not applied here.
    public static string ApplyText(TodoTask task, TodoUpdateRequest request)
    {
        string text = task.Text;
        if (request.Title is { } title)
        {
            // The words change; every marker the user wrote (dates, tags, links, ids) is kept, in its order.
            string markers = string.Join(" ", task.Markers.Select(static m => m.Raw));
            text = markers.Length > 0 ? title.Trim() + " " + markers : title.Trim();
        }

        if (request.Due is { } due)
        {
            text = string.Equals(due, None, StringComparison.OrdinalIgnoreCase)
                ? TodoEdits.RemoveMarkers(text, static m => m.Type == TodoMarkerType.Due || IsTag(m, "due"))
                : TodoEdits.SetDue(text, due);
        }

        if (request.Priority is { } priority)
        {
            text = TodoEdits.RemoveMarkers(text, static m => m.Type == TodoMarkerType.Priority || IsTag(m, "priority"));
            text = priority > 0 ? Append(text, new string('!', Math.Min(priority, 3))) : text;
        }

        if (request.Category is { } category)
        {
            // @@ops and its twin @category=ops both go; a new one is written in the short form.
            text = TodoEdits.RemoveMarkers(text, static m => IsTag(m, "category"));
            text = TodoEdits.SetCategory(text, string.Equals(category, None, StringComparison.OrdinalIgnoreCase) ? null : category.TrimStart('@'));
        }

        // Empty removes it; a value that is not an estimate changes nothing.
        if (request.Estimate is { } estimate && (estimate.Trim().TrimStart('~') is not { Length: > 0 } typed || TodoParser.IsEstimateValue(typed)))
        {
            // ~2h and its twin @estimate=2h both go; a new one is written in the short form.
            string value = estimate.Trim().TrimStart('~');
            text = TodoEdits.RemoveMarkers(text, static m => m.Type == TodoMarkerType.Estimate || IsTag(m, "estimate"));
            text = TodoParser.IsEstimateValue(value) ? Append(text, "~" + value.ToLowerInvariant()) : text;
        }

        foreach (string tag in request.RemoveTags)
        {
            string name = tag.TrimStart('@').Split('=')[0];
            text = TodoEdits.RemoveMarkers(text, m => IsTag(m, name));
        }

        foreach (string tag in request.AddTags)
        {
            string[] parts = tag.TrimStart('@').Split('=', 2);
            text = parts.Length == 2 ? TodoEdits.SetTag(text, parts[0], parts[1]) : HasTag(text, parts[0]) ? text : Append(text, "@" + parts[0]);
        }

        foreach (string person in request.RemovePeople)
        {
            // Both ways to write a person: #ana and @who=ana.
            string name = person.TrimStart('#');
            text = TodoEdits.RemoveMarkers(text, m => (m.Type == TodoMarkerType.Person && string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase))
                || (IsTag(m, "who") && string.Equals(m.Value, name, StringComparison.OrdinalIgnoreCase)));
        }

        foreach (string person in request.AddPeople)
        {
            string name = person.TrimStart('#');
            bool present = TodoParser.ParseMarkers(text).Any(m => m.Type == TodoMarkerType.Person && string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase));
            text = present ? text : Append(text, "#" + name);
        }

        return text;
    }

    // Moves a top-level task's block just before (or after) another top-level task, into that task's section. Null when
    // either is a subtask or they are the same task: nothing to reorder.
    public static List<string>? MoveNextTo(IReadOnlyList<string> lines, TodoTask task, TodoTask target, bool after) =>
        MoveNextToAt(lines, task, target, after)?.Lines;

    // The same, with the line the task is on afterwards.
    public static (List<string> Lines, int Line)? MoveNextToAt(IReadOnlyList<string> lines, TodoTask task, TodoTask target, bool after)
    {
        if (task.Parent != null || target.Parent != null || task.Line == target.Line)
        {
            return null;
        }

        // The block takes the target's indent, so it lands as a sibling whatever it had before.
        string pad = new(' ', target.Indent);
        List<string> block = [.. lines.Skip(task.Line).Take(task.End - task.Line)
            .Select(l => TodoParser.IndentOf(l).Length >= task.Indent ? pad + l[Math.Min(task.Indent, l.Length)..] : l)];
        int point = after ? target.End : target.Line;
        List<string> output = [.. lines];
        output.RemoveRange(task.Line, task.End - task.Line);
        if (point > task.Line)
        {
            point -= task.End - task.Line;
        }

        output.InsertRange(point, block);

        // A neighbour of an indented block, or a missing blank line, can turn a top-level task into a subtask: then the
        // move is refused rather than changing the tree.
        int Top(IReadOnlyList<string> l) => TodoParser.Parse(string.Join("\n", l)).AllTasks().Count(static t => t.Parent == null);
        return Top(output) == Top(lines) ? (output, point) : null;
    }

    // Moves the task's block to the end of a section, created at the end of the file when missing. A subtask moved out
    // of its parent becomes a top-level task.
    public static (List<string> Lines, int Line) MoveToSection(IReadOnlyList<string> lines, TodoTask task, string sectionName)
    {
        string name = sectionName.Trim().TrimStart('#').Trim();
        List<string> block = lines.Skip(task.Line).Take(task.End - task.Line)
            .Select(l => TodoParser.IndentOf(l).Length >= task.Indent ? l[Math.Min(task.Indent, l.Length)..] : l.TrimStart())
            .ToList();
        if (task.Section != null && task.Parent == null && string.Equals(task.Section.Name.Trim(), name, StringComparison.OrdinalIgnoreCase))
        {
            return ([.. lines], task.Line);
        }

        List<string> output = TodoEdits.RemoveBlock(lines, task.Line, task.End);
        TodoDocument after = TodoParser.Parse(string.Join("\n", output));
        TodoHeading? target = after.Sections.FirstOrDefault(s => string.Equals(s.Name.Trim(), name, StringComparison.OrdinalIgnoreCase));
        if (target != null)
        {
            int point = TodoEdits.SectionInsertPoint(after, target);
            output.InsertRange(point, block);
            return (output, point);
        }

        while (output.Count > 0 && TodoParser.IsBlank(output[^1]))
        {
            output.RemoveAt(output.Count - 1);
        }

        if (output.Count > 0)
        {
            output.Add(string.Empty);
        }

        output.Add("# " + name);
        int line = output.Count;
        output.AddRange(block);
        output.Add(string.Empty);
        return (output, line);
    }

    private static bool IsTag(TodoMarker marker, string name) =>
        marker.Type == TodoMarkerType.Tag && string.Equals(marker.Name, name, StringComparison.OrdinalIgnoreCase);

    private static bool HasTag(string text, string name) => TodoParser.ParseMarkers(text).Any(m => IsTag(m, name));

    private static string Append(string text, string marker) => text.Length > 0 ? text + " " + marker : marker;
}
