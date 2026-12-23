namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Devolutions.Todomark.Views.Resources;
using static Devolutions.Todomark.Views.ViewText;
using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Controls.Shapes;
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
        HeadingTail,
        NoteGap,
        Pill,
        Badge,
    }

    private readonly record struct Span(int Offset, int Length, SpanKind Kind, TodoTask? Task, TodoMarker? Marker, string? Badge = null);

    [GeneratedRegex(@"^#+\s*")]
    private static partial Regex HeadingPrefixRegex();

    // Set by the host: whether a [[link]] points to a sheet, heading or id that does not exist.
    public Func<TodoSheetLink, bool>? IsBroken { get; set; }

    // The file an image link shows, when it exists: its chip's tooltip is the picture.
    public Func<TodoSheetLink, string?>? ImagePath { get; set; }

    // Clicking a tag, category or person pill filters by it, with its text as the search query.
    public Action<string>? FilterBy { get; set; }

    // A free line right above a task is drawn as plain text (see TodoColorizer.PlainTitles).
    public bool PlainTitles { get; set; }

    // For the phone's notes. A wrapped task goes on under its words: its box counts as the line's indent. And a row with a
    // box or a pill is as tall as the others.
    public bool HangingBoxes { get; set; }

    private sealed class MarginElement(int length, Control element) : InlineObjectElement(length, element)
    {
        public override bool IsWhitespace(int visualColumn) => true;
    }

    private TodoDocument? duplicatesFor;

    private Dictionary<string, IReadOnlyList<int>> duplicates = new(StringComparer.OrdinalIgnoreCase);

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
        VisualLineElement? element = this.ElementAt(offset, out bool inRow);
        if (this.HangingBoxes && inRow && element is InlineObjectElement drawn)
        {
            // Without a baseline, what is drawn counts as hanging whole below the text.
            TextBlock.SetBaselineOffset(drawn.Element, fontSize() * 0.9);
        }

        return element;
    }

    private VisualLineElement? ElementAt(int offset, out bool inRow)
    {
        inRow = false;
        Span? span = this.SpansAt(offset).Where(s => s.Offset == offset).Cast<Span?>().FirstOrDefault();
        if (span is not { } s)
        {
            return null;
        }

        inRow = s.Kind is not (SpanKind.Hide or SpanKind.HeadingGap or SpanKind.HeadingTail or SpanKind.NoteGap or SpanKind.Badge);
        return s.Kind switch
        {
            SpanKind.Box when this.HangingBoxes => new MarginElement(s.Length, this.Indented(this.BoxFor(s.Task!, this.TextTouchesBox(s.Offset + s.Length)), DepthOf(s.Task!.Section))),
            SpanKind.Box => new InlineObjectElement(s.Length, this.Indented(this.BoxFor(s.Task!, this.TextTouchesBox(s.Offset + s.Length)), DepthOf(s.Task!.Section))),
            SpanKind.Hide => new InlineObjectElement(s.Length, new Border { Width = 0, Height = 1 }),
            SpanKind.HeadingGap => new InlineObjectElement(s.Length, this.HeadingGap(s.Length == 1 ? this.CurrentContext.Document.GetText(s.Offset, 1) : null, s.Badge)),
            SpanKind.HeadingTail => new InlineObjectElement(s.Length, this.HeadingTail(this.CurrentContext.Document.GetText(s.Offset, s.Length), s.Badge!)),
            SpanKind.NoteGap => new InlineObjectElement(s.Length, this.NoteGap(this.CurrentContext.Document.GetText(s.Offset, s.Length))),
            SpanKind.Badge => new InlineObjectElement(s.Length, this.BadgeFor(s.Badge!)),
            _ => new InlineObjectElement(s.Length, DrawnAs(s.Marker!) == TodoMarkerType.Priority && !s.Task!.IsClosed && !IsIgnored(s.Task!, s.Marker!) ? this.FlagFor(s.Marker!) : this.PillFor(s.Marker!, s.Task)),
        };
    }

    // Hangs below the baseline, which makes the heading's line taller at the bottom only.
    // Set when a line was drawn as plain text because the parse had not caught up; the view redraws once it has.
    public bool SkippedStaleLine { get; set; }

    // A note under a task ("    > ...") keeps a little room below it: the next task's pills overhang their line, and touched it.
    // The room hangs on its last character, so a note that wraps gets it under its last row, not in the middle.
    // The length of the last character as shown: an emoji or an accent written as two parts stays whole.
    private static int LastElement(string text)
    {
        int[] starts = System.Globalization.StringInfo.ParseCombiningCharacters(text);
        return starts.Length == 0 ? 1 : text.Length - starts[^1];
    }

    private Control NoteGap(string shown)
    {
        double gap = Math.Round(fontSize() * 0.3);
        return new TextBlock { Text = shown, Padding = new Thickness(0, 0, 0, gap) };
    }

    // Badge carries the heading's level and colour, "2|blue" or "2|blue~" for one taken from its parent.
    private Control HeadingGap(string? shown, string? style) => this.Indented(this.HeadingGapCore(shown, style), HeadingStyle(style).Depth);

    private Control HeadingGapCore(string? shown, string? style)
    {
        double gap = Math.Round(fontSize() * 0.6);
        (int level, _, string? color, bool inherited) = HeadingStyle(style);
        if (shown == null)
        {
            Border room = new() { Width = 0, Height = fontSize() + gap, Margin = new Thickness(0, 0, 0, -gap) };
            if (TodoRowViewModel.BrushOf(color) is not { } fill)
            {
                return room;
            }

            // The section's colour, as a dot before its name: the same dot as in the side panel.
            // It sits in the room's upper part, the text's height, centred on the heading's letters.
            double size = Math.Round(fontSize() * 0.55);
            return new Border
            {
                Height = fontSize() + gap,
                Margin = new Thickness(0, 0, 0, -gap),
                Padding = new Thickness(0, 0, 0, gap),
                Child = new Ellipse
                {
                    Width = size,
                    Height = size,
                    Fill = fill,
                    Opacity = inherited ? 0.45 : 1,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, Math.Round(fontSize() * 0.5), 0),
                },
            };
        }

        return new TextBlock
        {
            Text = shown,
            FontSize = fontSize() * (style?.StartsWith('T') == true ? TodoColorizer.HeadingScale(1) : TodoColorizer.HeadingScale(level)),
            FontWeight = FontWeight.Bold,
            Foreground = brush("text-400"),
            Margin = new Thickness(0, 0, 0, -gap),
            Padding = new Thickness(0, 0, 0, gap),
        };
    }

    // A subsection and its tasks sit a little to the right of their parent: 0.8 of a character per level below the
    // sheet's top heading level. Display only; a sheet without subsections draws as before.
    private Control Indented(Control element, int depth)
    {
        if (depth > 0)
        {
            Thickness m = element.Margin;
            element.Margin = new Thickness(m.Left + (depth * Math.Round(fontSize() * 0.8)), m.Top, m.Right, m.Bottom);
        }

        return element;
    }

    // How deep a section sits: one step per parent, whatever their # count, so "#" then "###" is one step, not two.
    private static int DepthOf(TodoHeading? section) => section == null ? 0 : Math.Max(0, section.Path.Count - 1);

    // "2.1|blue": level 2 (its size), depth 1 (its indent), its colour.
    private static string LevelText(TodoHeading heading) =>
        heading.Level.ToString(CultureInfo.InvariantCulture) + "." + DepthOf(heading).ToString(CultureInfo.InvariantCulture);

    // The heading levels of the sheet, in order: when they change, every line under them moves in or out.
    private string levelLook = string.Empty;

    // Set by HeadingsToRedraw when the levels changed: the whole view needs redrawing, not only the heading lines.
    public bool LevelsChanged { get; private set; }

    private static (int Level, int Depth, string? Color, bool Inherited) HeadingStyle(string? style)
    {
        if (style == null)
        {
            return (1, 0, null, false);
        }

        // "T2.1": a title line in a level-2 section, indented with it but drawn at the title's own size.
        string[] parts = style.TrimStart('T').Split('|');
        string[] numbers = parts[0].Split('.');
        int level = int.TryParse(numbers[0], NumberStyles.None, CultureInfo.InvariantCulture, out int l) ? l : 1;
        int depth = numbers.Length > 1 && int.TryParse(numbers[1], NumberStyles.None, CultureInfo.InvariantCulture, out int d) ? d : 0;
        string? color = parts.Length > 1 && parts[1].Length > 0 ? parts[1].TrimEnd('~') : null;
        return (level, depth, color, parts.Length > 1 && parts[1].EndsWith('~'));
    }

    // A title line moves in with the tasks of the subsection it sits in. It takes no colour dot, which belongs to the
    // heading.
    private static string? TitleStyle(TodoDocument doc, int index) =>
        doc.Sections.LastOrDefault(s => s.Line < index) is { } section && DepthOf(section) > 0 ? "T" + LevelText(section) : null;

    private static string StyleOf(TodoDocument doc, TodoHeading heading)
    {
        (string? color, bool inherited) = TodoSections.ColorOf(doc.Header, heading);
        return LevelText(heading) + "|" + color + (inherited ? "~" : string.Empty);
    }

    // The heading's last character, drawn as the heading draws it, then "1 of 3 done" in quiet text.
    // One text, not a panel: the editor lines a text up on its baseline, so the letter stays level with the name.
    private Control HeadingTail(string shown, string progress)
    {
        return new TextBlock
        {
            Inlines =
            {
                new global::Avalonia.Controls.Documents.Run(shown) { FontSize = fontSize() * TodoColorizer.HeadingScale(2), FontWeight = FontWeight.Bold, Foreground = brush("text-400") },
                new global::Avalonia.Controls.Documents.Run("  " + progress) { FontSize = fontSize() * 0.8, Foreground = brush("text-200") },
            },
        };
    }

    private TodoDocument? outlineFor;

    private Dictionary<int, TodoOutlineEntry> outlineByLine = [];

    // "1 of 3 done" for a subsection once something under it is closed and something still open; null otherwise. A top
    // section never shows it, so a sheet of # headings looks as it always did.
    private string? ProgressOf(TodoDocument doc, int line)
    {
        if (!ReferenceEquals(doc, this.outlineFor))
        {
            this.outlineFor = doc;
            this.outlineByLine = TodoOutline.Build(doc).ToDictionary(static e => e.Line);
        }

        return this.outlineByLine.TryGetValue(line, out TodoOutlineEntry? entry) && entry.Level >= 2 && entry.TotalClosed > 0 && entry.TotalOpen > 0
            ? Fmt(ViewStrings.Heading_Progress, entry.TotalClosed, entry.TotalOpen + entry.TotalClosed)
            : null;
    }

    private string headingLook = string.Empty;

    // The heading lines whose look depends on other lines (a colour from the header, "1 of 3 done" from the tasks under
    // them) when that changed since the last parse; the editor redraws only the lines it edits. Empty on a sheet with
    // no subsections and no colours, without building anything.
    public List<int> HeadingsToRedraw(TodoDocument doc)
    {
        string levels = string.Join(",", doc.Sections.Select(static s => s.Level));
        this.LevelsChanged = levels != this.levelLook && (this.levelLook.Length > 0 || doc.Sections.Any(static s => s.Level >= 2));
        this.levelLook = levels;
        if (doc.Header.SectionProps.Count == 0 && !doc.Sections.Any(static s => s.Level >= 2))
        {
            bool had = this.headingLook.Length > 0;
            this.headingLook = string.Empty;
            return had ? [.. doc.Sections.Select(static s => s.Line)] : [];
        }

        System.Text.StringBuilder look = new();
        foreach (TodoHeading heading in doc.Sections)
        {
            look.Append(heading.Line).Append(StyleOf(doc, heading)).Append(this.ProgressOf(doc, heading.Line)).Append('\n');
        }

        string now = look.ToString();
        if (now == this.headingLook)
        {
            return [];
        }

        this.headingLook = now;
        return [.. doc.Sections.Select(static s => s.Line)];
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
            if (text == doc.Lines[index] && (doc.LineInfo[index].Kind is TodoLineKind.Heading || (doc.LineInfo[index].Kind is TodoLineKind.Title && !this.PlainTitles)) && text.Length > 0 && !char.IsWhiteSpace(text[0]))
            {
                string? style = doc.LineInfo[index].Heading is { } edited ? LevelText(edited) : TitleStyle(doc, index);
                spans.Add(new Span(line.Offset, 1, SpanKind.HeadingGap, null, null, style));
            }

            // A note keeps its room below too, for the same reason.
            if (!this.HangingBoxes && text == doc.Lines[index] && doc.LineInfo[index].Kind is TodoLineKind.Note or TodoLineKind.Description or TodoLineKind.Property && text.Length > 0 && text[0] == ' ')
            {
                spans.Add(new Span(line.EndOffset - LastElement(text), LastElement(text), SpanKind.NoteGap, null, null));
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
                spans.Add(new Span(line.Offset + indent, prefix.Length, SpanKind.HeadingGap, null, null, info.Heading is { } heading ? StyleOf(doc, heading) : null));
                int last = LastElement(text);
                if (ProgressOf(doc, index) is { } progress && text.Length - last >= indent + prefix.Length)
                {
                    spans.Add(new Span(line.EndOffset - last, last, SpanKind.HeadingTail, null, null, progress));
                }
            }
        }
        else if (info.Kind is TodoLineKind.Title && !this.PlainTitles && text.Length > 0 && !char.IsWhiteSpace(text[0]))
        {
            // A plain title line ("OUTILS INTERNES" above its tasks) gets the same breathing room as a # heading.
            spans.Add(new Span(line.Offset, 1, SpanKind.HeadingGap, null, null, TitleStyle(doc, index)));
        }
        else if (!this.HangingBoxes && info.Kind is TodoLineKind.Note or TodoLineKind.Description or TodoLineKind.Property && text.Length > 0 && text[0] == ' ')
        {
            spans.Add(new Span(line.EndOffset - LastElement(text), LastElement(text), SpanKind.NoteGap, null, null));
        }
        else if (info is { Kind: TodoLineKind.Task, Task: { } task })
        {
            (int _, int indent) = TodoParser.IndentOf(text);
            spans.Add(new Span(line.Offset + indent, 3, SpanKind.Box, task, null));
            // A closed task stays plain struck text, except for the Done stamps, which would read as noise.
            {
                int textStart = line.Offset + (TodoLabels.TextStart(text) is >= 0 and var at ? at : indent + 4);
                bool closed = task.IsClosed;
                foreach ((int open, int close) in TodoParser.LiteralSpans(task.Text))
                {
                    spans.Add(new Span(textStart + open, 1, SpanKind.Hide, null, null));
                    spans.Add(new Span(textStart + close, 1, SpanKind.Hide, null, null));
                }

                // "{Group}" at the start or the end of the words: plain text to the format, a badge on screen.
                if (!closed)
                {
                    foreach (TodoLabel badge in TodoLabels.Badges(task.Text))
                    {
                        spans.Add(new Span(textStart + badge.Start, badge.End - badge.Start, SpanKind.Badge, task, null, badge.Name));
                    }
                }

                // Every detail is drawn where it is typed, read with the words, so the line looks the same while edited.
                foreach (TodoMarker marker in task.Markers.Where(m => !closed || IsDoneStamp(m) || m.Type is TodoMarkerType.SheetLink or TodoMarkerType.Link).OrderBy(static m => m.Start))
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

    // A token's colour at reduced strength, for the faded tone of dropped work.
    internal static IBrush Fade(IBrush brush) => brush is ISolidColorBrush solid ? new SolidColorBrush(solid.Color, 0.6) : brush;

    // "[x]text": nothing between the box and the words, so the box keeps a little room of its own (less than a space).
    private bool TextTouchesBox(int after) => after < this.CurrentContext.Document.TextLength && !char.IsWhiteSpace(this.CurrentContext.Document.GetCharAt(after));

    private Control BoxFor(TodoTask task, bool tight = false)
    {
        double size = Math.Round(fontSize() * 1.05);
        bool closed = task.IsClosed;
        bool active = task.Status.Kind == TodoStatusKind.Active;
        // Open boxes stay quiet (grey in the light theme) so the colour of an active or prioritised task stands out.
        IBrush accent = active ? brush("accent-warning-500") : brush("box-open");
        IBrush fill = Brushes.Transparent;
        string tip = task.Status.Name;
        if (!closed && task.Priority > 0)
        {
            // Priority shows on the box itself: its colour on the border over a faint wash of it.
            accent = brush(PriorityColor(task.Priority));
            fill = accent is ISolidColorBrush solid ? new SolidColorBrush(solid.Color, 0.14) : Brushes.Transparent;
            tip += " · " + PriorityNameInline(task.Priority);
        }

        // Every closed status fills the box with its mark in white: grey for done, the faded red of dropped work otherwise,
        // the same tone as the struck-through words beside it.
        string glyph = task.BoxGlyph;
        IBrush closedFill = task.IsDone ? brush("text-200") : Fade(brush("accent-danger-500"));

        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1.5),
            BorderBrush = closed ? closedFill : accent,
            Background = closed ? closedFill : fill,
            Margin = new Thickness(0, 0, tight ? Math.Round(fontSize() * 0.4) : 0, -2),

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
            [ToolTip.TipProperty] = Fmt(this.HangingBoxes ? ViewStrings.Box_TipTouch : ViewStrings.Box_Tip, tip),

            // Shown left of the box, so it never covers the next line of the sheet.
            [ToolTip.PlacementProperty] = PlacementMode.Left,
            [ToolTip.HorizontalOffsetProperty] = -6.0,
        };
    }

    private static bool IsDoneStamp(TodoMarker marker) => marker.Type == TodoMarkerType.Tag && marker.Name is "done" or "from";

    private static int PriorityOf(TodoMarker marker) => marker.Type == TodoMarkerType.Priority ? marker.Raw.Count(static c => c == '!') : marker.Value is { Length: > 0 } v ? v[0] - '0' : 0;

    private static string PriorityColor(int level) => level switch
    {
        >= 3 => "accent-danger-500",
        2 => "accent-warning-500",
        _ => "text-brand",
    };

    private static string PriorityName(int level) => level switch
    {
        >= 3 => ViewStrings.Priority_High,
        2 => ViewStrings.Priority_Medium,
        _ => ViewStrings.Priority_Low,
    };

    // For the middle of a tooltip: written lower case in the tables, since German capitalises nouns.
    private static string PriorityNameInline(int level) => level switch
    {
        >= 3 => ViewStrings.Priority_High_Inline,
        2 => ViewStrings.Priority_Medium_Inline,
        _ => ViewStrings.Priority_Low_Inline,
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

    private static bool IsIgnored(TodoTask task, TodoMarker marker) => TodoConflicts.IgnoredMarkers(task).Any(x => ReferenceEquals(x.Marker, marker));

    private Control PillFor(TodoMarker marker, TodoTask? task = null)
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
            // Where a task came from only matters to reopen it: it goes in the tooltip of the date, not on every line.
            if (marker.Name == "from")
            {
                return new Border { Width = 0 };
            }

            string value = marker.Value ?? string.Empty;
            string date = FriendlyDate(value.Length >= 10 ? value[..10] : value, today);
            // Any closed status that is not done (dropped, or a custom one like cancelled) reads and colours as dropped,
            // in the tone of the struck-through words beside it (TodoColorizer).
            bool dropped = task is { IsClosed: true, IsDone: false };
            string text = Fmt(dropped ? ViewStrings.Stamp_Dropped : ViewStrings.Stamp_Done, date);
            string? from = task?.Markers.FirstOrDefault(static m => m.Type == TodoMarkerType.Tag && m.Name == "from")?.Value;
            string stampTip = from == null ? marker.Raw : marker.Raw + "\n" + Fmt(ViewStrings.Stamp_From, from.Replace('_', ' '));
            return new TextBlock { Text = text, FontSize = fontSize() * 0.86, Foreground = dropped ? Fade(brush("accent-danger-500")) : brush("text-200"), Margin = new Thickness(4, 0), VerticalAlignment = VerticalAlignment.Center, [ToolTip.TipProperty] = stampTip };
        }

        // A marker another one beats (a second due date): faint and struck, so it reads as not counting.
        if (task != null && TodoConflicts.IgnoredMarkers(task).FirstOrDefault(x => ReferenceEquals(x.Marker, marker)) is { Marker: not null } lost)
        {
            Border faded = this.PillShape(Label(marker, drawn, today), "text-200", "fill-100", ViewStrings.Ignored(lost.Kind), 8);
            ((TextBlock)faded.Child!).TextDecorations = TextDecorations.Strikethrough;
            return faded;
        }

        object tip = marker.Raw;
        if (marker.Type == TodoMarkerType.SheetLink)
        {
            TodoSheetLink link = TodoLinks.Parse(marker.Value!);
            bool broken = this.IsBroken?.Invoke(link) == true;
            (fore, back) = broken ? ("accent-danger-500", "accent-danger-100") : (fore, back);
            tip = Fmt(broken ? ViewStrings.Pill_NotFound : ViewStrings.Pill_OpenHint, marker.Raw);
            if (!broken && TodoImages.ImageTarget(link) != null && this.ImagePath?.Invoke(link) is { } image)
            {
                tip = ImageTip(image, marker.Raw);
            }
        }
        else if (marker.Type == TodoMarkerType.Link)
        {
            tip = Fmt(ViewStrings.Pill_OpenHint, marker.Value ?? string.Empty);
        }
        else if (marker.Type == TodoMarkerType.Id && this.DuplicateLines(marker) is { } lines)
        {
            (fore, back) = ("accent-danger-500", "accent-danger-100");
            tip = Fmt(ViewStrings.Pill_DuplicateId, marker.Raw, string.Join(", ", lines.Select(static l => l + 1)));
        }

        bool filters = this.FilterBy != null && drawn is TodoMarkerType.Tag or TodoMarkerType.Category or TodoMarkerType.Person;
        if (filters)
        {
            tip = Fmt(ViewStrings.Pill_FilterTip, marker.Raw);
        }

        bool late = drawn == TodoMarkerType.Due && marker.Value != null && TodoPlanning.ParseIso(marker.Value) != null && string.CompareOrdinal(marker.Value, today) < 0;
        if (late)
        {
            (fore, back) = ("accent-danger-500", "accent-danger-100");
        }

        if (drawn == TodoMarkerType.Tag && this.StylePill(marker) is { } styled)
        {
            if (filters)
            {
                ToolTip.SetTip(styled, tip);
                this.FilterOnClick(styled, marker.Raw);
            }

            return styled;
        }

        Border pill = this.PillShape(Label(marker, drawn, today), fore, back, tip, 8);
        if (filters)
        {
            this.FilterOnClick(pill, marker.Raw);
        }

        return pill;
    }

    // @color and @progress drawn as what they mean, as on a board card: a dot of the colour with its name, a small bar
    // with the percent. Null for any other tag, or a value the board would not show either.
    private Border? StylePill(TodoMarker marker)
    {
        if (string.Equals(marker.Name, "color", StringComparison.OrdinalIgnoreCase) && TodoTaskStyle.IsColor(marker.Value))
        {
            string color = marker.Value!.ToLowerInvariant();
            Border pill = this.PillShape(TodoWorkspaceView.ColorName(color), "text-300", "fill-100", marker.Raw, 8);
            TextBlock name = (TextBlock)pill.Child!;
            pill.Child = null;
            pill.Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 4,
                Children =
                {
                    new Ellipse { Width = Math.Round(fontSize() * 0.6), Height = Math.Round(fontSize() * 0.6), Fill = TodoRowViewModel.BrushOf(color), VerticalAlignment = VerticalAlignment.Center },
                    name,
                },
            };
            return pill;
        }

        if (string.Equals(marker.Name, "progress", StringComparison.OrdinalIgnoreCase) && TodoTaskStyle.ProgressOf(marker.Value) is >= 0 and int percent)
        {
            Border pill = this.PillShape(percent.ToString(CultureInfo.InvariantCulture) + "%", "text-300", "fill-100", Fmt(ViewStrings.Pill_ProgressTip, percent), 8);
            TextBlock label = (TextBlock)pill.Child!;
            pill.Child = null;
            double width = Math.Round(fontSize() * 2.2);
            double height = Math.Max(3, Math.Round(fontSize() * 0.3));
            pill.Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                Children =
                {
                    new Grid
                    {
                        Width = width,
                        Height = height,
                        VerticalAlignment = VerticalAlignment.Center,
                        Children =
                        {
                            new Border { CornerRadius = new CornerRadius(height / 2), Background = brush("fill-400") },
                            new Border { CornerRadius = new CornerRadius(height / 2), Background = brush(percent == 100 ? "accent-success-500" : "accent-brand-500"), Width = width * percent / 100, HorizontalAlignment = HorizontalAlignment.Left },
                        },
                    },
                    label,
                },
            };
            return pill;
        }

        return null;
    }

    // Squarer than a tag's pill, so a badge reads as a group label rather than one more marker.
    private Border BadgeFor(string name)
    {
        (string fore, string back) = ("text-400", "fill-400");
        if (TodoAppearance.ColorFor("Badge") is { } custom)
        {
            (fore, back) = ("#" + custom.ToUInt32().ToString("X8"), "#2E" + (custom.ToUInt32() & 0xFFFFFF).ToString("X6"));
        }

        bool filters = this.FilterBy != null;
        Border badge = this.PillShape(name, fore, back, filters ? Fmt(ViewStrings.Badge_FilterTip, "{" + name + "}") : "{" + name + "}", 4);
        if (filters)
        {
            // Quoted, so a name with a space is one search term.
            this.FilterOnClick(badge, "\"{" + name + "}\"");
        }

        return badge;
    }

    // The pill overhangs its slot: a line with pills is no taller than the raw text, so clicking it does not move it.
    private Border PillShape(string label, string fore, string back, object tip, double radius)
    {
        double height = Math.Round(fontSize() * 1.35);
        double overhang = Math.Round(fontSize() * 0.25);
        return new Border
        {
            CornerRadius = new CornerRadius(radius),
            Padding = new Thickness(6, 0),
            Height = height,
            Margin = new Thickness(1, -overhang, 1, -overhang),
            // Centres the pill on the text's x-height rather than on the line box.
            RenderTransform = new TranslateTransform(0, Math.Round(fontSize() * 0.18) - overhang),
            Background = brush(back),
            Child = new TextBlock { Text = label, FontSize = fontSize() * 0.86, Foreground = brush(fore), VerticalAlignment = VerticalAlignment.Center },
            [ToolTip.TipProperty] = tip,
        };
    }

    // The label stays editable: the caret line shows the raw text, reached by clicking the task's words.
    private void FilterOnClick(Border pill, string query)
    {
        pill.Cursor = new global::Avalonia.Input.Cursor(global::Avalonia.Input.StandardCursorType.Hand);
        pill.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(pill).Properties.IsLeftButtonPressed)
            {
                e.Handled = true;
                this.FilterBy?.Invoke(query);
            }
        };
    }

    // Decoded only when the tooltip opens, so a sheet full of screenshots costs nothing until one is hovered.
    private static Control ImageTip(string path, string raw)
    {
        StackPanel panel = new() { Spacing = 4 };
        panel.Children.Add(new TextBlock { Text = Fmt(ViewStrings.Pill_ImageOpen, raw), FontSize = 11 });
        panel.AttachedToVisualTree += (_, _) =>
        {
            if (panel.Children.Count == 1 && TodoWorkspaceView.ImageControl(path, 360, 260) is { } image)
            {
                panel.Children.Insert(0, image);
            }
        };
        return panel;
    }

    // A tag in words, as the list's pill shows it ("at 09:30", "day today"), for the board's cards.
    internal static string TagText(TodoMarker marker, string today) => Label(marker, marker.Type, today);

    private static string Label(TodoMarker marker, TodoMarkerType drawn, string today)
    {
        if (drawn != marker.Type)
        {
            string value = marker.Value!;
            return drawn switch
            {
                TodoMarkerType.Due => "→ " + FriendlyDate(value, today),
                TodoMarkerType.Start => Fmt(ViewStrings.Pill_Starts, FriendlyDate(value, today)),
                TodoMarkerType.Priority => new string('!', value[0] - '0'),
                TodoMarkerType.After => Fmt(ViewStrings.Waits_For, "^" + value),
                TodoMarkerType.Estimate => "~" + value,
                _ => value,
            };
        }

        return marker.Type switch
        {
            TodoMarkerType.Due => "→ " + FriendlyDate(marker.Value, today),
            TodoMarkerType.Start => Fmt(ViewStrings.Pill_Starts, FriendlyDate(marker.Value, today)),
            TodoMarkerType.Category => marker.Name ?? marker.Raw.TrimStart('@'),
            TodoMarkerType.Person => marker.Name ?? marker.Raw.TrimStart('#'),
            TodoMarkerType.Tag => marker.Value is { Length: > 0 } v ? (marker.Name ?? string.Empty) + " " + (marker.Name == "day" ? FriendlyDate(v, today) : v) : marker.Name ?? marker.Raw,
            // An image shows its file name, or its | text, not the folder it sits in.
            TodoMarkerType.SheetLink when TodoLinks.Parse(marker.Value!) is { Label: null } image && TodoImages.ImageTarget(image) is { } target
                => "🖼 " + System.IO.Path.GetFileName(target),
            TodoMarkerType.SheetLink => "↗ " + TodoLinks.Parse(marker.Value!).DisplayLabel,
            TodoMarkerType.Link => "↗ " + TodoUrls.ShortLabel(marker.Value ?? marker.Raw),
            TodoMarkerType.After => Fmt(ViewStrings.Waits_For, marker.Raw.Replace("<<", string.Empty, StringComparison.Ordinal).Trim()),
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
            0 => ViewStrings.Date_Today,
            1 => ViewStrings.Date_Tomorrow,
            -1 => ViewStrings.Date_Yesterday,
            > 1 and < 7 => date.ToString("dddd", DateCulture),
            _ => date.ToString(date.Year == now.Year ? ViewStrings.Date_Short : ViewStrings.Date_ShortYear, DateCulture),
        };
    }
}
