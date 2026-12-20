namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.Linq;
using Devolutions.Todomark.Views.Resources;
using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Input;
using global::Avalonia.Layout;
using global::Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;

// A run of closed tasks next to each other, their notes and subtasks included: lines First to End (exclusive).
public sealed record TodoClosedRun(int First, int End, int Count);

// `set hide-done = on` in the list: each run of closed tasks folds into one line that says how many it hides, so they
// are out of the way but never out of sight; a click on that line shows them again. The lines stay in the file.
public sealed class TodoClosedHider(Func<TodoDocument> document, Func<bool> active, Func<string, IBrush?> brush, Action showAll) : VisualLineElementGenerator
{
    private readonly List<CollapsedLineSection> collapsed = [];

    private List<TodoClosedRun> runs = [];

    // The runs of a sheet: a closed task whose subtasks are all closed starts one (an open parent, or a closed one with an
    // open subtask, keeps its closed subtasks as runs of their own), and the closed tasks right after it join it.
    public static List<TodoClosedRun> Runs(TodoDocument doc)
    {
        List<TodoClosedRun> runs = [];
        int i = 0;
        while (i < doc.LineInfo.Count)
        {
            if (doc.LineInfo[i] is { Kind: TodoLineKind.Task, Task: { IsClosed: true } task } && task.Line == i && AllClosed(task))
            {
                int first = i;
                int count = 0;
                while (i < doc.LineInfo.Count && doc.LineInfo[i] is { Kind: TodoLineKind.Task, Task: { IsClosed: true } next } && next.Line == i && AllClosed(next))
                {
                    count += 1 + Descendants(next);
                    i = Math.Max(next.End, i + 1);
                }

                runs.Add(new TodoClosedRun(first, i, count));
                continue;
            }

            i++;
        }

        return runs;

        // A closed task with an open one under it stays in sight: its open subtasks are work still to do.
        static bool AllClosed(TodoTask task) => task.IsClosed && task.Children.All(AllClosed);

        static int Descendants(TodoTask task)
        {
            int n = 0;
            foreach (TodoTask child in task.Children)
            {
                n += 1 + Descendants(child);
            }

            return n;
        }
    }

    public IReadOnlyList<TodoClosedRun> Hidden => this.runs;

    public int HiddenCount { get; private set; }

    // After a parse: the runs of the new text. True when they changed, and the editor must be drawn again.
    public bool Refresh()
    {
        List<TodoClosedRun> fresh = active() ? Runs(document()) : [];
        if (fresh.SequenceEqual(this.runs))
        {
            return false;
        }

        this.Release();
        this.runs = fresh;
        int total = 0;
        foreach (TodoClosedRun run in fresh)
        {
            total += run.Count;
        }

        this.HiddenCount = total;
        return true;
    }

    // A change from offset over length characters touches a run, from its first character to the end of its last line:
    // one that starts above a run and reaches into it counts too.
    public bool Covers(TextDocument text, int offset, int length)
    {
        foreach (TodoClosedRun run in this.runs)
        {
            if (Span(text, run) is { } span && offset <= span.End && offset + length >= span.Start)
            {
                return true;
            }
        }

        return false;
    }

    // The text the run's element replaces: the start of its first line to the end of its last, the line break after it
    // left out so the next line keeps its own row. Null when the parse lags behind the text.
    private static (int Start, int End)? Span(TextDocument text, TodoClosedRun run)
    {
        if (run.End > text.LineCount || run.End <= run.First)
        {
            return null;
        }

        DocumentLine first = text.GetLineByNumber(run.First + 1);
        DocumentLine last = text.GetLineByNumber(run.End);
        string line = text.GetText(first).TrimStart();
        return line.Length >= 3 && line[0] == '[' && line[2] == ']' ? (first.Offset, last.EndOffset) : null;
    }

    public override int GetFirstInterestedOffset(int startOffset)
    {
        TextDocument text = this.CurrentContext.Document;
        if (!active() || text.LineCount != document().Lines.Count)
        {
            return -1;
        }

        foreach (TodoClosedRun run in this.runs)
        {
            if (Span(text, run) is { } span && span.Start >= startOffset)
            {
                return span.Start;
            }
        }

        return -1;
    }

    public override VisualLineElement? ConstructElement(int offset)
    {
        TextDocument text = this.CurrentContext.Document;
        foreach (TodoClosedRun run in this.runs)
        {
            if (Span(text, run) is not { } span || span.Start != offset)
            {
                continue;
            }

            // Every line the element swallows after the first is collapsed, as AvaloniaEdit's folding does.
            DocumentLine first = text.GetLineByOffset(span.Start);
            DocumentLine last = text.GetLineByOffset(span.End);
            if (last.LineNumber > first.LineNumber && first.NextLine is { } from
                && !this.collapsed.Exists(c => c.IsCollapsed && c.Start == from && c.End == last))
            {
                this.collapsed.Add(this.CurrentContext.TextView.CollapseLines(from, last));
            }

            return new InlineObjectElement(span.End - span.Start, this.Pill(run.Count));
        }

        return null;
    }

    private Border Pill(int count)
    {
        Border pill = new()
        {
            Background = brush("fill-300"),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new TextBlock
            {
                Text = "✓ " + Plural.Pick(count, WorkspaceStrings.Closed_Hidden_One, WorkspaceStrings.Closed_Hidden_Other),
                FontSize = 12,
                Foreground = brush("text-200"),
            },
            [ToolTip.TipProperty] = WorkspaceStrings.Closed_Hidden_Tip,
        };
        pill.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            showAll();
        };
        return pill;
    }

    // Shows every line again (hiding turned off, an edit inside a run, raw text).
    public void Release()
    {
        foreach (CollapsedLineSection section in this.collapsed)
        {
            section.Uncollapse();
        }

        this.collapsed.Clear();
    }
}
