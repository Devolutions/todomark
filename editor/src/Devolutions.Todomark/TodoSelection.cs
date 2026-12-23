namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Linq;

public enum TodoSelectionAction
{
    Category,
    Tag,
    Person,
    Due,
    Literal,
    Link,
    Subtask,
    Tasks,
    Heading,
}

// Turns selected words of one line into a marker, or selected lines into tasks. Each returns the new lines and only
// rewrites the lines the selection is on.
public static class TodoSelection
{
    // What makes sense for this selection: single-line actions need words inside one task's text.
    public static IReadOnlyList<TodoSelectionAction> Available(TodoDocument doc, int line, int start, int end, int endLine, DateTime now)
    {
        if (endLine != line)
        {
            return ConvertibleLines(doc, line, endLine) > 0 ? [TodoSelectionAction.Tasks, TodoSelectionAction.Heading] : [];
        }

        if (doc.LineInfo[line] is not { Kind: TodoLineKind.Task, Task: { } task } || Words(doc.Lines[line], task, start, end) is not { Length: > 0 } words)
        {
            return HeadingLines(doc, line, line) > 0 ? [TodoSelectionAction.Tasks, TodoSelectionAction.Heading] : [];
        }

        List<TodoSelectionAction> actions = [];
        if (TodoCompletion.ToName(words).Length > 0)
        {
            actions.AddRange([TodoSelectionAction.Category, TodoSelectionAction.Tag, TodoSelectionAction.Person]);
        }

        if (TodoPlanning.TypedDate("x " + words, now)?.Due != null)
        {
            actions.Add(TodoSelectionAction.Due);
        }

        actions.AddRange([TodoSelectionAction.Link, TodoSelectionAction.Literal, TodoSelectionAction.Subtask]);
        return actions;
    }

    // How many selected lines "Convert to tasks" would change: plain text and title lines that are not blank.
    public static int ConvertibleLines(TodoDocument doc, int first, int last)
    {
        int count = 0;
        for (int i = first; i <= last && i < doc.Lines.Count; i++)
        {
            if (doc.LineInfo[i].Kind is TodoLineKind.Text or TodoLineKind.Title && doc.Lines[i].Trim().Length > 0)
            {
                count++;
            }
        }

        return count;
    }

    // How many selected lines "Make a heading" would change: plain text and title lines that are not blank.
    public static int HeadingLines(TodoDocument doc, int first, int last)
    {
        int count = 0;
        for (int i = first; i <= last && i < doc.Lines.Count; i++)
        {
            if (doc.LineInfo[i].Kind is TodoLineKind.Text or TodoLineKind.Title && doc.Lines[i].Trim().Length > 0)
            {
                count++;
            }
        }

        return count;
    }

    // Plain lines become section headings, without a list bullet or a trailing colon ("- Fun stuff:" gives "# Fun stuff").
    private static List<string> ToHeadings(TodoDocument doc, List<string> lines, int first, int last)
    {
        for (int i = first; i <= last; i++)
        {
            string trimmed = lines[i].Trim();
            if (doc.LineInfo[i].Kind is TodoLineKind.Text or TodoLineKind.Title && trimmed.Length > 0)
            {
                lines[i] = "# " + (BulletBody(trimmed) ?? trimmed).TrimEnd(':').TrimEnd();
            }
        }

        return lines;
    }

    // A pasted list: bullet lines (-, *, •, +, 1.) become tasks without their bullet, and when the selection has bullets
    // the plain lines between them ("Fun stuff") become section headings. Without any bullet, every line becomes a task.
    private static List<string> ToTasks(TodoDocument doc, List<string> lines, int first, int last)
    {
        List<int> convertible = [.. Enumerable.Range(first, last - first + 1).Where(i => doc.LineInfo[i].Kind is TodoLineKind.Text or TodoLineKind.Title && lines[i].Trim().Length > 0)];
        bool hasBullets = convertible.Any(i => BulletBody(lines[i].Trim()) != null);

        // The list's own left margin goes away; deeper bullets keep their extra indent and become subtasks.
        int margin = convertible.Count == 0 ? 0 : convertible.Where(i => !hasBullets || BulletBody(lines[i].Trim()) != null).Min(i => TodoParser.IndentOf(lines[i]).Item2);
        foreach (int i in convertible)
        {
            string trimmed = lines[i].Trim();
            int indent = TodoParser.IndentOf(lines[i]).Item2;
            if (BulletBody(trimmed) is { } body)
            {
                lines[i] = new string(' ', Math.Max(0, indent - margin)) + (BoxStart(body) ? body : "[ ] " + body);
            }
            else if (hasBullets)
            {
                lines[i] = "# " + trimmed.TrimEnd(':').TrimEnd();
            }
            else
            {
                lines[i] = new string(' ', Math.Max(0, indent - margin)) + "[ ] " + trimmed;
            }
        }

        return lines;
    }

    internal static string? BulletBody(string trimmed)
    {
        if (trimmed.Length > 1 && trimmed[0] is '-' or '*' or '•' or '+' or '–' && trimmed[1] == ' ')
        {
            return trimmed[2..].TrimStart();
        }

        int digits = 0;
        while (digits < trimmed.Length && char.IsAsciiDigit(trimmed[digits]))
        {
            digits++;
        }

        return digits is > 0 and < 4 && digits + 1 < trimmed.Length && trimmed[digits] is '.' or ')' && trimmed[digits + 1] == ' '
            ? trimmed[(digits + 2)..].TrimStart()
            : null;
    }

    // "- [ ] x" and "- [x] x" from Markdown already carry their box.
    internal static bool BoxStart(string body) => body.Length >= 4 && body[0] == '[' && body[2] == ']' && body[3] == ' ';

    public static List<string> Apply(TodoDocument doc, TodoSelectionAction action, int line, int start, int end, int endLine, DateTime now)
    {
        List<string> lines = [.. doc.Lines];
        if (action == TodoSelectionAction.Tasks)
        {
            return ToTasks(doc, lines, line, Math.Min(endLine, lines.Count - 1));
        }

        if (action == TodoSelectionAction.Heading)
        {
            return ToHeadings(doc, lines, line, Math.Min(endLine, lines.Count - 1));
        }

        if (doc.LineInfo[line] is not { Kind: TodoLineKind.Task, Task: { } task })
        {
            return lines;
        }

        string text = lines[line];
        (int from, int to) = Trim(text, Math.Max(start, TextStart(text)), Math.Min(end, text.Length));
        if (from >= to)
        {
            return lines;
        }

        string words = text[from..to];
        string name = TodoCompletion.ToName(words);
        string left = text[..from];
        string right = text[to..];
        switch (action)
        {
            case TodoSelectionAction.Tag:
                lines[line] = left + "@" + name + right;
                break;

            case TodoSelectionAction.Person:
                lines[line] = left + "#" + name + right;
                break;

            case TodoSelectionAction.Link:
            {
                // Words naming a heading link to it; anything else becomes a sheet link with that name.
                TodoHeading? heading = doc.Sections.FirstOrDefault(h => string.Equals(h.Name.Trim(), words.Trim(), StringComparison.OrdinalIgnoreCase));
                // "[ ]" then "[[": a task needs something other than [ after its box, so a space goes in when the box is bare.
                string gap = left.TrimStart() is ['[', _, ']'] ? " " : string.Empty;
                lines[line] = left + gap + "[[" + (heading != null ? "#" + heading.Name.Trim() : words.Trim()) + "]]" + right;
                break;
            }

            case TodoSelectionAction.Literal:
                lines[line] = left + "`" + words + "`" + right;
                break;

            case TodoSelectionAction.Category:
            {
                // One category per task: the words leave the title and replace any category it had.
                string rest = Tidy(left + right);
                (int _, int indent) = TodoParser.IndentOf(rest);
                lines[line] = rest[..(indent + 3)] + " " + TodoEdits.SetCategory(rest[TextStart(rest)..], name).Trim();
                break;
            }

            case TodoSelectionAction.Due:
            {
                string? due = TodoPlanning.TypedDate("x " + words, now)?.Due;
                if (due == null)
                {
                    return lines;
                }

                string rest = Tidy(left + right);
                (int _, int indent) = TodoParser.IndentOf(rest);
                lines[line] = rest[..(indent + 3)] + " " + TodoEdits.SetDue(rest[TextStart(rest)..], due).Trim();
                break;
            }

            case TodoSelectionAction.Subtask:
            {
                // The words become a new subtask right after the task's own line, before its other children.
                lines[line] = Tidy(left + right);
                lines.Insert(line + 1, new string(' ', task.Indent + 4) + "[ ] " + words.Trim());
                break;
            }
        }

        return lines;
    }

    private static string? Words(string text, TodoTask task, int start, int end)
    {
        (int from, int to) = Trim(text, Math.Max(start, TextStart(text)), Math.Min(end, text.Length));
        return from < to ? text[from..to] : null;
    }

    // After the box and what follows it: one space as written, but a tab, more spaces or none are read as tasks too.
    private static int TextStart(string text) => TodoLabels.TextStart(text) is >= 0 and var at ? at : Math.Min(TodoParser.IndentOf(text).Length + 4, text.Length);

    private static (int From, int To) Trim(string text, int from, int to)
    {
        while (from < to && char.IsWhiteSpace(text[from]))
        {
            from++;
        }

        while (to > from && char.IsWhiteSpace(text[to - 1]))
        {
            to--;
        }

        return (from, to);
    }

    // Removing words leaves double spaces or a trailing space; the indent and the box stay as they were.
    private static string Tidy(string line)
    {
        (int _, int indent) = TodoParser.IndentOf(line);
        int head = Math.Min(indent + 3, line.Length);
        string body = string.Join(' ', line[head..].Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return line[..head] + (body.Length > 0 ? " " + body : string.Empty);
    }
}
