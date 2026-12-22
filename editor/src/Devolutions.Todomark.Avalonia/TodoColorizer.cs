namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.Linq;
using global::Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;

// Colours the file in place: the text on screen stays the file itself, so the caret and undo behave like Notepad++.
// Colours come from design-system tokens through brush, so they follow the light or dark theme.
public sealed class TodoColorizer(Func<TodoDocument> document, Func<DateTime> clock, Func<string, IBrush> brush) : DocumentColorizingTransformer
{
    // A free line right above a task reads as plain text, not as a title (the phone's notes: "# " is what makes one).
    public bool PlainTitles { get; set; }

    private IBrush Muted => brush("text-200");

    // Dropped work (won't do) has its own tone, a faded red, so it reads apart from done work without being louder.
    private IBrush Dropped => TodoPreviewGenerator.Fade(brush("accent-danger-500"));

    private IBrush Box => brush("text-brand");

    private IBrush BoxActive => brush("accent-warning-500");

    private IBrush Heading => brush("text-400");

    private IBrush Red => brush("accent-danger-500");

    private (IBrush Fore, IBrush Back) Chip(TodoMarkerType type) => type switch
    {
        TodoMarkerType.Tag => (brush("accent-purple-500"), brush("accent-purple-100")),
        TodoMarkerType.Category => (brush("accent-success-500"), brush("accent-success-100")),
        TodoMarkerType.Person => (brush("text-brand"), brush("accent-brand-100")),
        TodoMarkerType.Priority => (brush("accent-danger-500"), brush("accent-danger-100")),
        TodoMarkerType.Due => (brush("accent-warning-500"), brush("accent-warning-100")),
        TodoMarkerType.Link or TodoMarkerType.SheetLink => (brush("text-brand"), Brushes.Transparent),
        _ => (brush("text-300"), brush("fill-400")),
    };

    // A subsection reads smaller than its section, so "Design" under "Q1 launch" no longer looks like a project.
    public static double HeadingScale(int level) => level <= 1 ? 1.2 : 1.05;

    protected override void ColorizeLine(DocumentLine line)
    {
        TodoDocument doc = document();
        int index = line.LineNumber - 1;
        if (index >= doc.LineInfo.Count || line.Length == 0)
        {
            return;
        }

        // The parse can lag a keystroke or a paste behind the editor: its offsets would point past this line and throw
        // while the editor draws, so a line it has not seen stays plain until the next parse redraws it.
        string text = this.CurrentContext.Document.GetText(line);
        if (index >= doc.Lines.Count || text != doc.Lines[index])
        {
            TodoPerfLog.Note("stale-colour\tline=" + line.LineNumber);
            this.SkippedStaleLine = true;
            return;
        }

        this.lineStart = line.Offset;
        this.lineEnd = line.EndOffset;
        TodoLineInfo info = doc.LineInfo[index];
        switch (info.Kind)
        {
            case TodoLineKind.Header when TodoConflicts.IgnoredHeaderLines(doc).ContainsKey(index):
                this.Paint(line.Offset, line.EndOffset, fore: this.Muted, strike: true);
                break;
            case TodoLineKind.Header:
            case TodoLineKind.Note:
            case TodoLineKind.Description:
                this.Paint(line.Offset, line.EndOffset, fore: this.Muted);
                break;
            case TodoLineKind.Property:
                this.Paint(line.Offset, line.Offset + text.IndexOf("::", StringComparison.Ordinal) + 2, fore: this.Muted);
                break;
            case TodoLineKind.Heading:
                this.Paint(line.Offset, line.EndOffset, fore: this.Heading, bold: true, scale: HeadingScale(info.Heading?.Level ?? 1));
                break;
            case TodoLineKind.Title when !this.PlainTitles:
                this.Paint(line.Offset, line.EndOffset, fore: this.Heading, bold: true, scale: 1.2);
                break;
            case TodoLineKind.Task when info.Task != null:
                this.ColorizeTask(line, text, doc, info.Task);
                break;
        }
    }

    private void ColorizeTask(DocumentLine line, string text, TodoDocument doc, TodoTask task)
    {
        (int _, int indent) = TodoParser.IndentOf(text);
        int boxStart = line.Offset + indent;
        bool blocked = !task.IsClosed && TodoPlanning.BlockedBy(task, doc.TasksById()).Count > 0;
        if (task.IsClosed || blocked)
        {
            this.Paint(boxStart + 3, line.EndOffset, fore: task.IsClosed && !task.IsDone ? this.Dropped : this.Muted, strike: task.IsClosed);
        }

        this.Paint(boxStart, boxStart + 3, fore: task.Status.Kind == TodoStatusKind.Active ? this.BoxActive : task.IsClosed ? (task.IsDone ? this.Muted : this.Dropped) : this.Box, bold: true);
        if (task.IsClosed)
        {
            return;
        }

        int textStart = boxStart + 4;
        string today = TodoPlanning.Today(clock());
        List<(TodoMarker Marker, string Kind)> ignored = TodoConflicts.IgnoredMarkers(task);
        foreach (TodoMarker marker in task.Markers)
        {
            if (ignored.Any(x => ReferenceEquals(x.Marker, marker)))
            {
                this.Paint(textStart + marker.Start, Math.Min(textStart + marker.End, line.EndOffset), fore: this.Muted, strike: true);
                continue;
            }

            (IBrush fore, IBrush back) = this.Chip(marker.Type);
            if (marker.Type == TodoMarkerType.Due && TodoPlanning.ParseIso(marker.Value) != null && string.CompareOrdinal(marker.Value, today) < 0)
            {
                fore = this.Red;
            }

            if (marker.Type == TodoMarkerType.After && blocked)
            {
                fore = this.Red;
            }

            int start = textStart + marker.Start;
            int end = Math.Min(textStart + marker.End, line.EndOffset);
            if (start < end)
            {
                this.Paint(start, end, fore, back, underline: marker.Type is TodoMarkerType.Link or TodoMarkerType.SheetLink);
            }
        }
    }

    // Set when a line was left plain because the parse had not caught up; the view redraws once it has.
    public bool SkippedStaleLine { get; set; }

    private int lineStart;

    private int lineEnd;

    private void Paint(int start, int end, IBrush? fore = null, IBrush? back = null, bool bold = false, bool strike = false, bool underline = false, double scale = 1)
    {
        start = Math.Max(start, this.lineStart);
        end = Math.Min(end, this.lineEnd);
        if (start >= end)
        {
            return;
        }

        this.ChangeLinePart(start, end, element =>
        {
            if (fore != null)
            {
                element.TextRunProperties.SetForegroundBrush(fore);
            }

            if (back != null)
            {
                element.TextRunProperties.SetBackgroundBrush(back);
            }

            if (bold)
            {
                Typeface face = element.TextRunProperties.Typeface;
                element.TextRunProperties.SetTypeface(new Typeface(face.FontFamily, face.Style, FontWeight.Bold));
            }

            if (scale != 1)
            {
                element.TextRunProperties.SetFontRenderingEmSize(element.TextRunProperties.FontRenderingEmSize * scale);
            }

            if (strike || underline)
            {
                element.TextRunProperties.SetTextDecorations(strike ? TextDecorations.Strikethrough : TextDecorations.Underline);
            }
        });
    }
}

// The source view (<>) shows the file plain, header included: only what no rule reads is struck there, as in the list.
public sealed class TodoConflictStriker(Func<TodoDocument> document) : DocumentColorizingTransformer
{
    protected override void ColorizeLine(DocumentLine line)
    {
        TodoDocument doc = document();
        int index = line.LineNumber - 1;
        if (index >= doc.LineInfo.Count || index >= doc.Lines.Count || line.Length == 0 || this.CurrentContext.Document.GetText(line) != doc.Lines[index])
        {
            return;
        }

        if (doc.LineInfo[index].Kind == TodoLineKind.Header && TodoConflicts.IgnoredHeaderLines(doc).ContainsKey(index))
        {
            this.Strike(line.Offset, line.EndOffset);
        }
        else if (doc.LineInfo[index] is { Kind: TodoLineKind.Task, Task: { } task } && TodoConflicts.IgnoredMarkers(task) is { Count: > 0 } ignored)
        {
            int textStart = line.Offset + (TodoLabels.TextStart(doc.Lines[index]) is >= 0 and var at ? at : TodoParser.IndentOf(doc.Lines[index]).Length + 4);
            foreach ((TodoMarker marker, _) in ignored)
            {
                this.Strike(textStart + marker.Start, Math.Min(textStart + marker.End, line.EndOffset));
            }
        }
    }

    private void Strike(int start, int end)
    {
        if (start < end)
        {
            this.ChangeLinePart(start, end, static element => element.TextRunProperties.SetTextDecorations(TextDecorations.Strikethrough));
        }
    }
}
