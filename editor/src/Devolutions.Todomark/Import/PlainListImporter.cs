namespace Devolutions.Todomark.Import;

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

// Tasks copied out of an app with no export file (Microsoft To Do, Apple Reminders, Things, Google Keep): one per line.
// Detection picks it only when no other importer recognises the text.
public sealed partial class PlainListImporter : ITodoImporter
{
    private const string App = "a plain list";

    public string Id => "plain";

    public string Name => "Plain list (Microsoft To Do, Apple Reminders, Things...)";

    public IReadOnlyList<string> Extensions { get; } = [];

    // Bullets, numbers and checkbox glyphs these apps put in front of a copied task; group 1 is a checked one.
    [GeneratedRegex(@"^(?:(☑|☒|✓|✔|✅|\[[xX]\]|-\s\[[xX]\])|☐|□|◻|⬜|○|◯|●|•|◦|▪|▫|·|-\s\[\s\]|\[\s\]|[-*+–—]|\d{1,3}[.)])(?:\s+|$)")]
    private static partial Regex LeadRegex();

    public bool LooksLike(string text) => !string.IsNullOrWhiteSpace(text);

    public TodoImportResult Import(string text, DateTime now)
    {
        ImportNotes notes = new();
        List<string> source = PlanningFormatsKit.SplitLines(text.TrimStart('﻿'));
        List<string> lines = [];
        List<int> indents = [];
        for (int i = 0; i < source.Count; i++)
        {
            string line = source[i];
            int lineNo = i + 1;
            if (string.IsNullOrWhiteSpace(line))
            {
                if (lines.Count > 0 && lines[^1].Length > 0)
                {
                    lines.Add(string.Empty);
                }

                indents.Clear();
                continue;
            }

            int width = Width(line);
            string content = line.Trim();
            int next = i + 1;
            while (next < source.Count && string.IsNullOrWhiteSpace(source[next]))
            {
                next++;
            }

            if (width == 0 && content.EndsWith(':') && content.Length > 1 && next < source.Count && !source[next].Trim().EndsWith(':'))
            {
                string heading = content[..^1].Trim();
                TaskAppsKit.Heading(lines, 1, heading);
                notes.Add(lineNo, "heading", TodoImportFidelity.Approximated, content, "# " + heading, "A line that ends with a colon and has items after it reads as the name of a group, so it becomes a heading.");
                indents.Clear();
                continue;
            }

            char box = ' ';
            Match lead = LeadRegex().Match(content);
            if (lead.Success)
            {
                box = lead.Groups[1].Success ? 'x' : ' ';
                notes.Add(lineNo, box == 'x' ? "checked-glyph" : "bullet", TodoImportFidelity.Exact, lead.Value.Trim(), "[" + box + "]", box == 'x' ? "A ticked box or check mark in front of a copied item is a done task." : "A bullet, number or empty box in front of a copied item is removed; the line is an open task.");
                content = content[lead.Length..].Trim();
            }

            // A line indented deeper than the one above is its subtask, as in the app's own outline. One space more is
            // not: a copy often drops the first line's indent and keeps the others', as Markdown needs two for a sub-item.
            while (indents.Count > 0 && indents[^1] + 1 >= width)
            {
                indents.RemoveAt(indents.Count - 1);
            }

            int depth = indents.Count;
            indents.Add(width);
            if (depth > 0)
            {
                notes.Add(lineNo, "nesting", TodoImportFidelity.Approximated, line.TrimEnd(), "subtask", "An indented line is read as a subtask of the line above it.");
            }

            string title = TaskAppsKit.Title(content, lineNo, App, notes);
            lines.Add(new string(' ', depth * 4) + PlanningFormatsKit.BuildTaskLine(box, title, [], 0, []));
            notes.Add(lineNo, "task", TodoImportFidelity.Exact, line.Trim(), "[" + box + "]", "Each copied line is a task.");
        }

        while (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return new TodoImportResult(lines, notes.All);
    }

    private static int Width(string line)
    {
        int width = 0;
        foreach (char c in line)
        {
            if (c == ' ')
            {
                width++;
            }
            else if (c == '\t')
            {
                width += 4;
            }
            else
            {
                break;
            }
        }

        return width;
    }
}
