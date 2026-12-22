namespace Devolutions.Todomark.Views;

using System;
using global::Avalonia;
using global::Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;

// The line the list was opened on (a search result, a link, "show in the list"), tinted until the caret moves: among
// hundreds of lines alike, a caret alone doesn't say which one was asked for.
public sealed class TodoFoundLineRenderer : IBackgroundRenderer
{
    private readonly TextArea area;

    private readonly Func<IBrush?> brush;

    private DocumentLine? line;

    public TodoFoundLineRenderer(TextArea area, Func<IBrush?> brush)
    {
        this.area = area;
        this.brush = brush;
        area.Caret.PositionChanged += (_, _) => this.Show(null);
    }

    public KnownLayer Layer => KnownLayer.Background;

    // After the caret was put on the line: moving it there clears the one before.
    public void Show(DocumentLine? found)
    {
        if (!ReferenceEquals(this.line, found))
        {
            this.line = found;
            this.area.TextView.InvalidateLayer(KnownLayer.Background);
        }
    }

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        // Only a line already on screen, and still of this text: GetVisualLine builds nothing while drawing.
        if (this.line is not { IsDeleted: false } found || !textView.VisualLinesValid || this.brush() is not { } fill
            || textView.GetVisualLine(found.LineNumber) is not { } visual || !ReferenceEquals(visual.FirstDocumentLine, found))
        {
            return;
        }

        // Around the words, wrapped rows included: a row's extra height is all under its text, so the row itself looks low.
        double top = visual.GetTextLineVisualYPosition(visual.TextLines[0], VisualYPosition.TextTop) - textView.ScrollOffset.Y - 3;
        double bottom = visual.GetTextLineVisualYPosition(visual.TextLines[^1], VisualYPosition.TextBottom) - textView.ScrollOffset.Y + 3;
        drawingContext.DrawRectangle(fill, null, new Rect(0, top, textView.Bounds.Width, Math.Max(0, bottom - top)), 4, 4);
    }
}
