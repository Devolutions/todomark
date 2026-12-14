namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Layout;
using global::Avalonia.Media;
using global::Avalonia.VisualTree;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;

// Live preview, like the web prototype: every line except the one being edited shows a real box, pills instead of
// marker syntax and headings without their #. The text stays the file, so the caret line is always the raw source.
public sealed partial class TodoPreviewGenerator(Func<TodoDocument> document, Func<int> caretLine, Func<string, IBrush> brush, Func<DateTime> clock, Func<double> fontSize)
    : VisualLineElementGenerator
{
    private enum SpanKind
    {
        Box,
        Hide,
        HeadingGap,
        Pill,
        Column,
    }

    private readonly record struct Span(int Offset, int Length, SpanKind Kind, TodoTask? Task, TodoMarker? Marker, IReadOnlyList<TodoMarker>? Column = null);

    [GeneratedRegex(@"^#+\s*")]
    private static partial Regex HeadingPrefixRegex();

    // Set by the host: whether a [[link]] points to a sheet, heading or id that does not exist.
    public Func<TodoSheetLink, bool>? IsBroken { get; set; }

    private TodoDocument? duplicatesFor;

    private Dictionary<string, IReadOnlyList<int>> duplicates = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<int, double> columnShifts = [];

    private int cachedLine = -1;

    private List<Span> cachedSpans = [];

    public override void StartGeneration(ITextRunConstructionContext context)
    {
        base.StartGeneration(context);
        this.cachedLine = -1;
    }

    public override int GetFirstInterestedOffset(int startOffset)
    {
        foreach (Span span in this.SpansAt(startOffset))
        {
            if (span.Offset >= startOffset)
            {
                return span.Offset;
            }
        }

        return -1;
    }

    public override VisualLineElement? ConstructElement(int offset)
    {
        Span? span = this.SpansAt(offset).Where(s => s.Offset == offset).Cast<Span?>().FirstOrDefault();
        if (span is not { } s)
        {
            return null;
        }

        return s.Kind switch
        {
            SpanKind.Box => new InlineObjectElement(s.Length, this.BoxFor(s.Task!)),
            SpanKind.Hide => new InlineObjectElement(s.Length, new Border { Width = 0, Height = 1 }),
            SpanKind.HeadingGap => new InlineObjectElement(s.Length, this.HeadingGap(s.Length == 1 ? this.CurrentContext.Document.GetText(s.Offset, 1) : null)),
            SpanKind.Column => new InlineObjectElement(s.Length, this.ColumnFor(s.Column!)),
            _ => new InlineObjectElement(s.Length, DrawnAs(s.Marker!) == TodoMarkerType.Priority && !s.Task!.IsClosed ? this.FlagFor(s.Marker!) : this.PillFor(s.Marker!)),
        };
    }

    // Hangs below the baseline, which makes the heading's line taller at the bottom only.
    // Set when a line was drawn as plain text because the parse had not caught up; the view redraws once it has.
    public bool SkippedStaleLine { get; set; }

    private Control HeadingGap(string? shown)
    {
        double gap = Math.Round(fontSize() * 0.6);
        if (shown == null)
        {
            return new Border { Width = 0, Height = fontSize() + gap, Margin = new Thickness(0, 0, 0, -gap) };
        }

        return new TextBlock
        {
            Text = shown,
            FontSize = fontSize() * 1.2,
            FontWeight = FontWeight.Bold,
            Foreground = brush("text-400"),
            Margin = new Thickness(0, 0, 0, -gap),
            Padding = new Thickness(0, 0, 0, gap),
        };
    }

    private List<Span> SpansAt(int offset)
    {
        TextDocument textDocument = this.CurrentContext.Document;
        DocumentLine line = textDocument.GetLineByOffset(offset);
        if (line.LineNumber == this.cachedLine)
        {
            return this.cachedSpans;
        }

        this.cachedLine = line.LineNumber;
        this.cachedSpans = this.ComputeSpans(textDocument, line);
        return this.cachedSpans;
    }

    private List<Span> ComputeSpans(TextDocument textDocument, DocumentLine line)
    {
        List<Span> spans = [];
        TodoDocument doc = document();
        int index = line.LineNumber - 1;
        if (index >= doc.LineInfo.Count || index >= doc.Lines.Count)
        {
            this.SkippedStaleLine = true;
            return spans;
        }

        string text = textDocument.GetText(line);
        if (line.LineNumber == caretLine())
        {
            // The line being edited shows its raw text, but keeps the space under a heading so the lines below don't jump.
            if (text == doc.Lines[index] && doc.LineInfo[index].Kind is TodoLineKind.Heading or TodoLineKind.Title && text.Length > 0 && !char.IsWhiteSpace(text[0]))
            {
                spans.Add(new Span(line.Offset, 1, SpanKind.HeadingGap, null, null));
            }

            // The box stays drawn while its text is edited: raw brackets made the line jump and look lopsided.
            if (text == doc.Lines[index] && doc.LineInfo[index] is { Kind: TodoLineKind.Task, Task: { } editing })
            {
                (int _, int boxIndent) = TodoParser.IndentOf(text);
                spans.Add(new Span(line.Offset + boxIndent, 3, SpanKind.Box, editing, null));
            }

            return spans;
        }

        // The parse can lag one keystroke behind the editor: never draw over text it did not see.
        if (text != doc.Lines[index])
        {
            TodoPerfLog.Note("stale-preview\tline=" + line.LineNumber);
            this.SkippedStaleLine = true;
            return spans;
        }

        TodoLineInfo info = doc.LineInfo[index];
        if (info.Kind is TodoLineKind.Heading)
        {
            Match prefix = HeadingPrefixRegex().Match(text.TrimStart());
            int indent = text.Length - text.TrimStart().Length;
            if (prefix.Success && prefix.Length > 0 && prefix.Length < text.Length - indent)
            {
                spans.Add(new Span(line.Offset + indent, prefix.Length, SpanKind.HeadingGap, null, null));
            }
        }
        else if (info.Kind is TodoLineKind.Title && text.Length > 0 && !char.IsWhiteSpace(text[0]))
        {
            // A plain title line ("OUTILS INTERNES" above its tasks) gets the same breathing room as a # heading.
            spans.Add(new Span(line.Offset, 1, SpanKind.HeadingGap, null, null));
        }
        else if (info is { Kind: TodoLineKind.Task, Task: { } task })
        {
            (int _, int indent) = TodoParser.IndentOf(text);
            spans.Add(new Span(line.Offset + indent, 3, SpanKind.Box, task, null));
            // A closed task stays plain struck text, except for the Done stamps, which would read as noise.
            {
                int textStart = line.Offset + indent + 4;
                bool closed = task.IsClosed;
                foreach ((int open, int close) in TodoParser.LiteralSpans(task.Text))
                {
                    spans.Add(new Span(textStart + open, 1, SpanKind.Hide, null, null));
                    spans.Add(new Span(textStart + close, 1, SpanKind.Hide, null, null));
                }

                // An open task's details go to a right-aligned column: hidden where typed, drawn together at the
                // last one, which reserves their width so the words never run under them.
                List<TodoMarker> moved = closed ? [] : TrailingDetails(task);
                int taken = textStart;
                for (int i = 0; i < moved.Count; i++)
                {
                    TodoMarker marker = moved[i];
                    int start = textStart + marker.Start;
                    int end = Math.Min(textStart + marker.End, line.EndOffset);
                    if (start >= end)
                    {
                        continue;
                    }

                    if (i == moved.Count - 1)
                    {
                        spans.Add(new Span(start, end - start, SpanKind.Column, task, null, moved));
                    }
                    else
                    {
                        // The space before a hidden detail goes too, so the words close up.
                        bool space = start - 1 >= taken && start - 1 >= textStart && textDocument.GetCharAt(start - 1) == ' ';
                        spans.Add(new Span(space ? start - 1 : start, end - start + (space ? 1 : 0), SpanKind.Hide, null, null));
                    }

                    taken = end;
                }

                foreach (TodoMarker marker in task.Markers.Where(m => !moved.Contains(m) && (!closed || IsDoneStamp(m) || m.Type is TodoMarkerType.SheetLink or TodoMarkerType.Link)).OrderBy(static m => m.Start))
                {
                    int end = Math.Min(textStart + marker.End, line.EndOffset);
                    if (textStart + marker.Start < end)
                    {
                        spans.Add(new Span(textStart + marker.Start, end - textStart - marker.Start, SpanKind.Pill, task, marker));
                    }
                }
            }
        }

        return spans.OrderBy(static s => s.Offset).ToList();
    }

    private Control BoxFor(TodoTask task)
    {
        double size = Math.Round(fontSize() * 1.05);
        bool closed = task.IsClosed;
        bool active = task.Status.Kind == TodoStatusKind.Active;
        IBrush accent = active ? brush("accent-warning-500") : brush("text-brand");
        IBrush fill = Brushes.Transparent;
        string tip = task.Status.Name;
        if (!closed && task.Priority > 0)
        {
            // Priority shows on the box itself: its colour on the border over a faint wash of it.
            accent = brush(PriorityColor(task.Priority));
            fill = accent is ISolidColorBrush solid ? new SolidColorBrush(solid.Color, 0.14) : Brushes.Transparent;
            tip += " · " + PriorityName(task.Priority).ToLowerInvariant();
        }

        string glyph = closed ? "✓" : task.Char == ' ' ? string.Empty : task.Char.ToString();
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1.5),
            BorderBrush = closed ? brush("text-200") : accent,
            Background = closed ? brush("text-200") : fill,
            Margin = new Thickness(0, 0, 0, -2),

            // An inline object sits on the line's descent; lift it to the middle of the capitals without making the line taller.
            RenderTransform = new TranslateTransform(0, -Math.Round(fontSize() * 0.18)),
            Cursor = new global::Avalonia.Input.Cursor(global::Avalonia.Input.StandardCursorType.Hand),
            Child = new TextBlock
            {
                Text = glyph,
                FontSize = size * 0.75,
                FontWeight = FontWeight.Bold,
                Foreground = closed ? brush("fill-100") : accent,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
            [ToolTip.TipProperty] = tip + " · click: done · right-click: choose a status",

            // Shown left of the box, so it never covers the next line of the sheet.
            [ToolTip.PlacementProperty] = PlacementMode.Left,
            [ToolTip.HorizontalOffsetProperty] = -6.0,
        };
    }

    private static bool IsDoneStamp(TodoMarker marker) => marker.Type == TodoMarkerType.Tag && marker.Name is "done" or "from";

    private static bool InColumn(TodoMarker marker) => !IsDoneStamp(marker) && DrawnAs(marker) is TodoMarkerType.Tag or TodoMarkerType.Category or TodoMarkerType.Person
        or TodoMarkerType.Priority or TodoMarkerType.Due or TodoMarkerType.Start or TodoMarkerType.Estimate;

    private static int PriorityOf(TodoMarker marker) => marker.Type == TodoMarkerType.Priority ? marker.Raw.Count(static c => c == '!') : marker.Value is { Length: > 0 } v ? v[0] - '0' : 0;

    private static string PriorityColor(int level) => level switch
    {
        >= 3 => "accent-danger-500",
        2 => "accent-warning-500",
        _ => "text-brand",
    };

    private static string PriorityName(int level) => level switch
    {
        >= 3 => "High priority",
        2 => "Medium priority",
        _ => "Low priority",
    };

    // The flag stands for the !, !! or !!! typed in the line; its colour matches the box.
    private Control FlagFor(TodoMarker marker)
    {
        int level = PriorityOf(marker);
        IBrush color = brush(PriorityColor(level));
        double size = Math.Round(fontSize() * 0.95);
        return new Border
        {
            Background = Brushes.Transparent,
            Margin = new Thickness(3, 0, 1, 0),
            VerticalAlignment = VerticalAlignment.Center,
            RenderTransform = new TranslateTransform(0, Math.Round(fontSize() * 0.05)),
            [ToolTip.TipProperty] = PriorityName(level) + " · " + marker.Raw,
            Child = new Viewbox
            {
                Width = size,
                Height = size,
                Child = new Canvas
            {
                Width = 16,
                Height = 16,
                Children =
                {
                    new global::Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M3 1v14"), Stroke = color, StrokeThickness = 2 },
                    new global::Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M4 2h9l-2 3.5 2 3.5H4z"), Fill = color },
                },
                },
            },
        };
    }

    // Only the details after the last word move: one typed mid-sentence ("Ping #ana about it") is part of the words.
    private static List<TodoMarker> TrailingDetails(TodoTask task)
    {
        List<TodoMarker> trailing = [];
        int after = task.Text.TrimEnd().Length;
        foreach (TodoMarker marker in task.Markers.OrderByDescending(static m => m.Start))
        {
            if (marker.End > after || !InColumn(marker) || !string.IsNullOrWhiteSpace(task.Text[marker.End..after]))
            {
                break;
            }

            trailing.Insert(0, marker);
            after = marker.Start;
        }

        return trailing;
    }

    private Control ColumnFor(IReadOnlyList<TodoMarker> markers)
    {
        StackPanel row = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (TodoMarker marker in markers.Where(static m => DrawnAs(m) != TodoMarkerType.Priority))
        {
            row.Children.Add(this.PillFor(marker));
        }

        // The flag comes last, so flags line up in their own column.
        if (markers.FirstOrDefault(static m => DrawnAs(m) == TodoMarkerType.Priority) is { } priority)
        {
            row.Children.Add(this.FlagFor(priority));
        }
        else
        {
            // Keeps the flag's slot, so pills line up whether or not a task has a priority.
            row.Children.Add(new Border { Width = Math.Round(fontSize() * 0.95) + 4 });
        }

        // A redrawn line starts its column where it was, so it doesn't flash at the typed position first.
        int lineNumber = this.CurrentContext.VisualLine.FirstDocumentLine.LineNumber;
        EndColumn column = new() { Child = row, Margin = new Thickness(8, 0, 0, 0) };
        column.Shifted += shift => this.columnShifts[lineNumber] = shift;
        if (this.columnShifts.TryGetValue(lineNumber, out double last))
        {
            column.RenderTransform = new TranslateTransform(last, 0);
        }

        return column;
    }

    // Takes its width where the text ends, then draws itself shifted to the right edge of the editor.
    private sealed class EndColumn : Decorator
    {
        public event Action<double>? Shifted;

        public EndColumn()
        {
            this.LayoutUpdated += (_, _) => this.ShiftToRightEdge();
        }

        private void ShiftToRightEdge()
        {
            // Bounds is the laid-out place in the editor; TranslatePoint would include the shift and undo it.
            double right = this.Bounds.Right;
            Visual? view = this.GetVisualParent();
            while (view is not null and not TextView)
            {
                right += view.Bounds.X;
                view = view.GetVisualParent();
            }

            if (view == null)
            {
                return;
            }

            double shift = Math.Max(0, Math.Floor(view.Bounds.Width - right - 4));
            if (this.RenderTransform is not TranslateTransform current || Math.Abs(current.X - shift) > 0.5)
            {
                TodoPerfLog.Note("column-move\tto=" + shift);
                this.RenderTransform = new TranslateTransform(shift, 0);
            }

            this.Shifted?.Invoke(shift);
        }
    }

    // A twin tag (@due=, @priority=, @who= ...) is drawn like its shorthand, so both spellings look the same.
    private static TodoMarkerType DrawnAs(TodoMarker marker)
    {
        if (marker.Type != TodoMarkerType.Tag || marker.Value is not { Length: > 0 } value)
        {
            return marker.Type;
        }

        return marker.Name?.ToLowerInvariant() switch
        {
            "due" when TodoParser.IsDueValue(value) => TodoMarkerType.Due,
            "start" when TodoParser.IsDueValue(value) => TodoMarkerType.Start,
            "priority" when value is "1" or "2" or "3" => TodoMarkerType.Priority,
            "who" => TodoMarkerType.Person,
            "category" => TodoMarkerType.Category,
            "after" => TodoMarkerType.After,
            "estimate" => TodoMarkerType.Estimate,
            _ => TodoMarkerType.Tag,
        };
    }

    private IReadOnlyList<int>? DuplicateLines(TodoMarker marker)
    {
        TodoDocument doc = document();
        if (!ReferenceEquals(doc, this.duplicatesFor))
        {
            this.duplicatesFor = doc;
            this.duplicates = doc.DuplicateIds().ToDictionary(static d => d.Id, static d => d.Lines, StringComparer.OrdinalIgnoreCase);
        }

        return marker.Name != null && this.duplicates.TryGetValue(marker.Name, out IReadOnlyList<int>? lines) ? lines : null;
    }

    private Control PillFor(TodoMarker marker)
    {
        TodoMarkerType drawn = DrawnAs(marker);
        (string fore, string back) = drawn switch
        {
            TodoMarkerType.Tag => ("accent-purple-500", "accent-purple-100"),
            TodoMarkerType.Category => ("accent-success-500", "accent-success-100"),
            TodoMarkerType.Person => ("text-brand", "accent-brand-100"),
            TodoMarkerType.Priority => ("accent-danger-500", "accent-danger-100"),
            TodoMarkerType.Due => ("accent-warning-500", "accent-warning-100"),
            TodoMarkerType.SheetLink or TodoMarkerType.Link => ("text-brand", "accent-brand-100"),
            _ => ("text-300", "fill-400"),
        };

        // A colour picked in Appearance > Badge colours: the text in that colour on a faint wash of it.
        string kind = drawn switch
        {
            TodoMarkerType.Tag or TodoMarkerType.Category or TodoMarkerType.Person or TodoMarkerType.Priority or TodoMarkerType.Due => drawn.ToString(),
            TodoMarkerType.SheetLink or TodoMarkerType.Link => "Link",
            _ => "Other",
        };
        if (TodoAppearance.ColorFor(kind) is { } custom)
        {
            (fore, back) = ("#" + custom.ToUInt32().ToString("X8"), "#2E" + (custom.ToUInt32() & 0xFFFFFF).ToString("X6"));
        }

        string today = TodoPlanning.Today(clock());

        // The stamps "set done = bottom" adds are bookkeeping: faint text, not a coloured pill.
        if (IsDoneStamp(marker))
        {
            string value = marker.Value ?? string.Empty;
            string text = marker.Name == "done" ? "done " + FriendlyDate(value.Length >= 10 ? value[..10] : value, today) : "from " + value.Replace('_', ' ');
            return new TextBlock { Text = text, FontSize = fontSize() * 0.86, Foreground = brush("text-300"), Margin = new Thickness(4, 0), VerticalAlignment = VerticalAlignment.Center, [ToolTip.TipProperty] = marker.Raw };
        }

        string tip = marker.Raw;
        if (marker.Type == TodoMarkerType.SheetLink)
        {
            bool broken = this.IsBroken?.Invoke(TodoLinks.Parse(marker.Value!)) == true;
            (fore, back) = broken ? ("accent-danger-500", "accent-danger-100") : (fore, back);
            tip = marker.Raw + (broken ? " · not found" : " · Ctrl+click or right-click to open");
        }
        else if (marker.Type == TodoMarkerType.Link)
        {
            tip = marker.Value + " · Ctrl+click or right-click to open";
        }
        else if (marker.Type == TodoMarkerType.Id && this.DuplicateLines(marker) is { } lines)
        {
            (fore, back) = ("accent-danger-500", "accent-danger-100");
            tip = marker.Raw + " is also on line " + string.Join(", ", lines.Select(static l => l + 1)) + "; links go to the first";
        }

        bool late = drawn == TodoMarkerType.Due && marker.Value != null && TodoPlanning.ParseIso(marker.Value) != null && string.CompareOrdinal(marker.Value, today) < 0;
        if (late)
        {
            (fore, back) = ("accent-danger-500", "accent-danger-100");
        }

        // The pill overhangs its slot: a line with pills is no taller than the raw text, so clicking it does not move it.
        double height = Math.Round(fontSize() * 1.35);
        double overhang = Math.Round(fontSize() * 0.25);
        return new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(6, 0),
            Height = height,
            Margin = new Thickness(1, -overhang, 1, -overhang),
            // Centres the pill on the text's x-height rather than on the line box.
            RenderTransform = new TranslateTransform(0, Math.Round(fontSize() * 0.18) - overhang),
            Background = brush(back),
            Child = new TextBlock { Text = Label(marker, drawn, today), FontSize = fontSize() * 0.86, Foreground = brush(fore), VerticalAlignment = VerticalAlignment.Center },
            [ToolTip.TipProperty] = tip,
        };
    }

    private static string Label(TodoMarker marker, TodoMarkerType drawn, string today)
    {
        if (drawn != marker.Type)
        {
            string value = marker.Value!;
            return drawn switch
            {
                TodoMarkerType.Due => "→ " + FriendlyDate(value, today),
                TodoMarkerType.Start => "starts " + FriendlyDate(value, today),
                TodoMarkerType.Priority => new string('!', value[0] - '0'),
                TodoMarkerType.After => "waits for ^" + value,
                TodoMarkerType.Estimate => "~" + value,
                _ => value,
            };
        }

        return marker.Type switch
        {
            TodoMarkerType.Due => "→ " + FriendlyDate(marker.Value, today),
            TodoMarkerType.Start => "starts " + FriendlyDate(marker.Value, today),
            TodoMarkerType.Category => marker.Name ?? marker.Raw.TrimStart('@'),
            TodoMarkerType.Person => marker.Name ?? marker.Raw.TrimStart('#'),
            TodoMarkerType.Tag => marker.Value is { Length: > 0 } v ? (marker.Name ?? string.Empty) + " " + (marker.Name == "day" ? FriendlyDate(v, today) : v) : marker.Name ?? marker.Raw,
            TodoMarkerType.SheetLink => "↗ " + TodoLinks.Parse(marker.Value!).DisplayLabel,
            TodoMarkerType.Link => "↗ " + TodoUrls.ShortLabel(marker.Value ?? marker.Raw),
            TodoMarkerType.After => "waits for " + marker.Raw.Replace("<<", string.Empty, StringComparison.Ordinal).Trim(),
            _ => marker.Raw,
        };
    }

    private static string FriendlyDate(string? iso, string today)
    {
        if (iso == null || !DateTime.TryParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date))
        {
            return iso ?? string.Empty;
        }

        DateTime now = DateTime.ParseExact(today, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        int days = (date - now).Days;
        return days switch
        {
            0 => "today",
            1 => "tomorrow",
            -1 => "yesterday",
            > 1 and < 7 => date.ToString("dddd", CultureInfo.InvariantCulture),
            _ => date.ToString(date.Year == now.Year ? "MMM d" : "MMM d, yyyy", CultureInfo.InvariantCulture),
        };
    }
}
