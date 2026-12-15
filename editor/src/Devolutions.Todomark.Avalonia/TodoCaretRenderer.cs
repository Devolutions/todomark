namespace Devolutions.Todomark.Views;

using System;
using global::Avalonia;
using global::Avalonia.Media;
using global::Avalonia.Threading;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;

// The text cursor as tall as the text, not as the row: rows with a box, pills or a heading are taller than the font, and
// AvaloniaEdit's own caret fills the whole row. That caret is made transparent and this one is drawn on the caret layer,
// blinking at the system rate and shown solid right after each move, as a normal caret is.
public sealed class TodoCaretRenderer : IBackgroundRenderer
{
    private readonly TextArea area;

    private readonly DispatcherTimer blink;

    private bool shown = true;

    public TodoCaretRenderer(TextArea area, TimeSpan blinkTime)
    {
        this.area = area;
        this.blink = new DispatcherTimer { Interval = blinkTime };
        this.blink.Tick += (_, _) =>
        {
            this.shown = !this.shown;
            this.Redraw();
        };
        area.Caret.PositionChanged += (_, _) => this.Restart();
        area.GotFocus += (_, _) => this.Restart();
        area.LostFocus += (_, _) =>
        {
            this.blink.Stop();
            this.Redraw();
        };
    }

    public KnownLayer Layer => KnownLayer.Caret;

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        if (!this.shown || !this.area.IsKeyboardFocusWithin || !textView.VisualLinesValid)
        {
            return;
        }

        // Only when the caret's line is on screen: reading Caret.Position for a line scrolled away builds that line during the
        // render pass, its pills join the visual tree, Avalonia throws "Visual was invalidated during the render pass" and
        // never draws the window again.
        if (textView.Document is not { } document || textView.GetVisualLine(document.GetLineByOffset(this.area.Caret.Offset).LineNumber) == null)
        {
            return;
        }

        // TextTop and TextBottom follow the font: the default line height, set on the row's baseline.
        AvaloniaEdit.TextViewPosition position = this.area.Caret.Position;
        Point top = textView.GetVisualPosition(position, VisualYPosition.TextTop) - textView.ScrollOffset;
        Point bottom = textView.GetVisualPosition(position, VisualYPosition.TextBottom) - textView.ScrollOffset;
        double x = Math.Round(top.X);
        // The text colour, so it follows the light and dark themes.
        drawingContext.FillRectangle(this.area.Foreground ?? Brushes.Black,new Rect(x, top.Y, 1.5, Math.Max(1, bottom.Y - top.Y)));
    }

    private void Restart()
    {
        this.shown = true;
        this.blink.Stop();
        this.blink.Start();
        this.Redraw();
    }

    private void Redraw() => this.area.TextView.InvalidateLayer(KnownLayer.Caret);
}
