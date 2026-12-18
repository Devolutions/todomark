namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Linq;

public enum TodoBulkAction
{
    Tag,
    Category,
    Person,
    Due,
    Status,
    Priority,
    Color,
    Progress,
}

// One change to several tasks at once (selected cards or lines), returned as one new set of lines so one undo reverts it.
public static class TodoBulk
{
    // Null when the value can't be used (a name with no letters, a date that can't be read): nothing changes.
    public static List<string>? Apply(TodoDocument doc, IEnumerable<int> taskLines, TodoBulkAction action, string value, string who, DateTime now)
    {
        List<int> targets = [.. taskLines.Distinct().Where(i => i < doc.LineInfo.Count && doc.LineInfo[i].Kind == TodoLineKind.Task).OrderByDescending(static i => i)];
        if (targets.Count == 0)
        {
            return null;
        }

        if (action == TodoBulkAction.Status)
        {
            return value.Length == 1 ? SetStatus(doc, targets, value[0], who, now) : null;
        }

        if (action == TodoBulkAction.Priority)
        {
            if (value is not ("0" or "1" or "2" or "3"))
            {
                return null;
            }

            List<string> edited = [.. doc.Lines];
            foreach (int i in targets)
            {
                string line = edited[i];
                int start = Math.Min(TodoParser.IndentOf(line).Length + 3, line.Length);
                string text = TodoEdits.SetPriority(line[start..].Trim(), value[0] - '0');
                edited[i] = line[..start] + (text.Length > 0 ? " " + text : string.Empty);
            }

            return edited;
        }

        if (action is TodoBulkAction.Color or TodoBulkAction.Progress)
        {
            // "none" removes it (every colour). A colour is added beside the others; one that every task already has is
            // taken off instead, so its key works as a switch.
            bool none = string.Equals(value, TodoUpdate.None, StringComparison.OrdinalIgnoreCase);
            if (!none && (action == TodoBulkAction.Color ? !TodoTaskStyle.IsColor(value) : TodoTaskStyle.ProgressOf(value) < 0))
            {
                return null;
            }

            List<TodoTask> tasks = [.. TodoEdits.AllTasks(doc).Where(t => targets.Contains(t.Line))];
            bool off = none || (action == TodoBulkAction.Color && tasks.Count > 0 && tasks.All(t => TodoTaskStyle.HasColor(t, value)));
            List<string> styled = [.. doc.Lines];
            foreach (int i in targets)
            {
                string line = styled[i];
                int start = Math.Min(TodoParser.IndentOf(line).Length + 3, line.Length);
                string body = line[start..].Trim();
                body = action == TodoBulkAction.Color
                    ? none ? TodoTaskStyle.RemoveColor(body, null) : off ? TodoTaskStyle.RemoveColor(body, value) : TodoTaskStyle.AddColor(body, value.ToLowerInvariant())
                    : TodoTaskStyle.SetProgress(body, off ? null : TodoTaskStyle.ProgressOf(value));
                styled[i] = line[..start] + (body.Length > 0 ? " " + body : string.Empty);
            }

            return styled;
        }

        string name = TodoCompletion.ToName(value.TrimStart('@', '#'));
        string? due = action == TodoBulkAction.Due ? TodoPlanning.TypedDate("x " + value, now)?.Due : null;
        if ((action == TodoBulkAction.Due && due == null) || (action != TodoBulkAction.Due && name.Length == 0))
        {
            return null;
        }

        List<string> lines = [.. doc.Lines];
        foreach (int i in targets)
        {
            string line = lines[i];
            int head = Math.Min(TodoParser.IndentOf(line).Length + 3, line.Length);
            string body = line[head..].Trim();
            List<TodoMarker> markers = TodoParser.ParseMarkers(body);
            body = action switch
            {
                TodoBulkAction.Tag when !markers.Any(m => m.Type == TodoMarkerType.Tag && string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase)) => Append(body, "@" + name),
                TodoBulkAction.Person when !markers.Any(m => m.Type == TodoMarkerType.Person && string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase)) => Append(body, "#" + name),
                TodoBulkAction.Category => TodoEdits.SetCategory(body, name),
                TodoBulkAction.Due => TodoEdits.SetDue(body, due!),
                _ => body,
            };
            lines[i] = line[..head] + (body.Length > 0 ? " " + body : string.Empty);
        }

        return lines;
    }

    private static string Append(string body, string marker) => body.Length > 0 ? body + " " + marker : marker;

    // The same kind of change on several tasks, each asked of its own task (people and tags differ from one to the
    // next), as one new set of lines. Every edit stays on its task's own line, so the other line numbers hold. Null when
    // nothing changes.
    public static List<string>? Update(TodoDocument doc, IEnumerable<int> taskLines, Func<TodoTask, TodoUpdateRequest> request)
    {
        HashSet<int> targets = [.. taskLines];
        List<string> lines = [.. doc.Lines];
        bool changed = false;
        foreach (TodoTask task in TodoEdits.AllTasks(doc).Where(t => targets.Contains(t.Line)))
        {
            string text = TodoUpdate.ApplyText(task, request(task));
            if (text != task.Text)
            {
                lines[task.Line] = TodoEdits.WithText(lines[task.Line], text);
                changed = true;
            }
        }

        return changed ? lines : null;
    }

    // Puts a person on every task, or takes them off every task, written either way (#ana, @who=ana).
    public static List<string>? SetPerson(TodoDocument doc, IEnumerable<int> taskLines, string person, bool assigned)
    {
        string name = TodoCompletion.ToName(person.TrimStart('#'));
        Dictionary<int, TodoTask> tasks = TodoEdits.AllTasks(doc).ToDictionary(static t => t.Line);
        List<int> targets = [.. taskLines.Distinct().Where(tasks.ContainsKey)];
        if (targets.Count == 0 || !TodoParser.IsPersonValue(name))
        {
            return null;
        }

        List<string> lines = [.. doc.Lines];
        foreach (int i in targets)
        {
            string line = lines[i];
            int head = Math.Min(TodoParser.IndentOf(line).Length + 3, line.Length);
            string body = line[head..].Trim();
            bool has = tasks[i].People.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (assigned && !has)
            {
                body = Append(body, "#" + name);
            }
            else if (!assigned && has)
            {
                foreach (TodoMarker marker in TodoParser.ParseMarkers(body).Where(m => (m.Type == TodoMarkerType.Person && string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase))
                    || (m.Type == TodoMarkerType.Tag && string.Equals(m.Name, "who", StringComparison.OrdinalIgnoreCase) && string.Equals(m.Value, name, StringComparison.OrdinalIgnoreCase))).Reverse())
                {
                    body = TodoEdits.CutMarker(body, marker);
                }
            }

            lines[i] = line[..head] + (body.Length > 0 ? " " + body : string.Empty);
        }

        return lines;
    }

    // Bottom-up, so a task moved to a Done section at the end never shifts the lines of the tasks still to change.
    private static List<string> SetStatus(TodoDocument doc, List<int> targets, char c, string who, DateTime now)
    {
        List<string> lines = [.. doc.Lines];
        foreach (int i in targets)
        {
            TodoDocument current = TodoParser.Parse(lines, doc.Eol);
            if (TodoEdits.AllTasks(current).FirstOrDefault(t => t.Line == i) is { } task && task.Char != c)
            {
                lines = TodoActions.SetStatus(current, task, c, who, now);
            }
        }

        return lines;
    }
}
