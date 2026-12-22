namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using global::Avalonia;
using global::Avalonia.Media;
using global::Avalonia.Media.TextFormatting;
using AvaloniaEdit.Rendering;

// A wrapped line's second row starts under its first word, not under its box. AvaloniaEdit has an option for it that never
// takes effect, and Avalonia's formatter knows no indent: this one formats the row narrower and moves it to the right.
internal sealed class TodoHangingFormatter(TextFormatter inner, Func<bool> isOn) : TextFormatter
{
    // The line being laid out, row after row, and where its words start.
    private (ITextSource? Line, double Indent) current;

    // Puts itself in the view, which takes a new formatter with each document.
    public static void Install(TextView view, Func<bool> isOn)
    {
        ref TextFormatter? formatter = ref FormatterOf(view);
        if (formatter is not null and not TodoHangingFormatter)
        {
            formatter = new TodoHangingFormatter(formatter, isOn);
        }
    }

    public override TextLine? FormatLine(ITextSource textSource, int firstTextSourceIndex, double paragraphWidth, TextParagraphProperties paragraphProperties, TextLineBreak? previousLineBreak = null)
    {
        if (firstTextSourceIndex > 0 && ReferenceEquals(this.current.Line, textSource) && this.current.Indent is > 0 and var indent)
        {
            TextLine? row = inner.FormatLine(textSource, firstTextSourceIndex, paragraphWidth - indent, paragraphProperties, previousLineBreak);
            return row == null ? null : new HangingLine(row, indent);
        }

        TextLine? line = inner.FormatLine(textSource, firstTextSourceIndex, paragraphWidth, paragraphProperties, previousLineBreak);
        if (firstTextSourceIndex == 0)
        {
            // On a narrow page, a deep indent would leave no room for the words: such a line wraps to the margin.
            double words = line != null && isOn() && textSource is ITextRunConstructionContext { VisualLine: { } whole } ? WordsStart(whole, line) : 0;
            this.current = (textSource, words * 2 < paragraphWidth ? words : 0);
        }

        return line;
    }

    private static double WordsStart(VisualLine whole, TextLine firstRow)
    {
        int column = 0;
        foreach (VisualLineElement element in whole.Elements)
        {
            int end = element.VisualColumn + element.VisualLength;
            while (column < end && element.IsWhitespace(column))
            {
                column++;
            }

            if (column < end)
            {
                break;
            }
        }

        return column > 0 && column < firstRow.Length ? firstRow.GetDistanceFromCharacterHit(new CharacterHit(column)) : 0;
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_formatter")]
    private static extern ref TextFormatter? FormatterOf(TextView view);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Rectangle")]
    private static extern void SetRectangle(TextBounds bounds, Rect value);

    private sealed class HangingLine(TextLine line, double indent) : TextLine
    {
        public override IReadOnlyList<TextRun> TextRuns => line.TextRuns;

        public override int FirstTextSourceIndex => line.FirstTextSourceIndex;

        public override int Length => line.Length;

        public override TextLineBreak? TextLineBreak => line.TextLineBreak;

        public override double Baseline => line.Baseline;

        public override double Extent => line.Extent;

        public override bool HasCollapsed => line.HasCollapsed;

        public override bool HasOverflowed => line.HasOverflowed;

        public override double Height => line.Height;

        public override int NewLineLength => line.NewLineLength;

        public override double OverhangAfter => line.OverhangAfter;

        public override double OverhangLeading => line.OverhangLeading;

        public override double OverhangTrailing => line.OverhangTrailing;

        public override double Start => line.Start + indent;

        public override int TrailingWhitespaceLength => line.TrailingWhitespaceLength;

        public override double Width => line.Width + indent;

        public override double WidthIncludingTrailingWhitespace => line.WidthIncludingTrailingWhitespace + indent;

        public override void Draw(DrawingContext drawingContext, Point lineOrigin) => line.Draw(drawingContext, lineOrigin + new Point(indent, 0));

        public override TextLine Collapse(params TextCollapsingProperties?[] collapsingPropertiesList) => new HangingLine(line.Collapse(collapsingPropertiesList), indent);

        public override void Justify(JustificationProperties justificationProperties) => line.Justify(justificationProperties);

        public override CharacterHit GetCharacterHitFromDistance(double distance) => line.GetCharacterHitFromDistance(Math.Max(0, distance - indent));

        public override double GetDistanceFromCharacterHit(CharacterHit characterHit) => line.GetDistanceFromCharacterHit(characterHit) + indent;

        public override CharacterHit GetNextCaretCharacterHit(CharacterHit characterHit) => line.GetNextCaretCharacterHit(characterHit);

        public override CharacterHit GetPreviousCaretCharacterHit(CharacterHit characterHit) => line.GetPreviousCaretCharacterHit(characterHit);

        public override CharacterHit GetBackspaceCaretCharacterHit(CharacterHit characterHit) => line.GetBackspaceCaretCharacterHit(characterHit);

        public override IReadOnlyList<TextBounds> GetTextBounds(int firstTextSourceCharacterIndex, int textLength)
        {
            IReadOnlyList<TextBounds> all = line.GetTextBounds(firstTextSourceCharacterIndex, textLength);
            foreach (TextBounds bounds in all)
            {
                SetRectangle(bounds, bounds.Rectangle.Translate(new Vector(indent, 0)));
            }

            return all;
        }

        public override void Dispose() => line.Dispose();
    }
}
