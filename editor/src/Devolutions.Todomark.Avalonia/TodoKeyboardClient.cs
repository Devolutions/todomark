namespace Devolutions.Todomark.Views;

using System;
using global::Avalonia;
using global::Avalonia.Input;
using global::Avalonia.Input.TextInput;
using global::Avalonia.Interactivity;
using global::Avalonia.Threading;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;

// What a phone's keyboard sees of the text. AvaloniaEdit's own answer gives the caret one character too far and ignores
// the range a keyboard asks to replace, so an autocorrected word is added beside the typed one instead of taking its
// place. This one gives the words of the caret's line without the "[ ] " or "# " before them: the keyboard then starts a
// sentence there, with its capital and its suggestions, and Backspace before the first word reaches the editor as a key.
public sealed class TodoKeyboardClient : TextInputMethodClient
{
    private readonly TextArea area;

    private (int Line, int Prefix) last;

    // The caret's line and its prefix just before the keyboard's text goes in.
    private (int Line, int Prefix)? entering;

    private const int Longest = 4000;

    private (TextAnchor From, TextAnchor To)? held;

    public TodoKeyboardClient(TextArea area)
    {
        this.area = area;
        area.Caret.PositionChanged += (_, _) => this.OnCaretMoved();
        area.SelectionChanged += (_, _) => this.OnCaretMoved();
        area.AddHandler(
            InputElement.TextInputEvent,
            (_, _) =>
            {
                (DocumentLine line, int prefix) = this.CaretLine();
                this.entering = (line.LineNumber, prefix);
                Dispatcher.UIThread.Post(() => this.entering = null, DispatcherPriority.Send);
            },
            RoutingStrategies.Tunnel);
    }

    public override Visual TextViewVisual => this.area;

    public override bool SupportsPreedit => false;

    public override bool SupportsSurroundingText => true;

    public override string SurroundingText
    {
        get
        {
            (int from, int to) = this.Shown();
            return this.area.Document.GetText(from, Math.Min(to - from, Longest));
        }
    }

    public override Rect CursorRectangle
    {
        get
        {
            if (this.area.TextView.TransformToVisual(this.area) is not { } transform)
            {
                return default;
            }

            Rect caret = this.area.Caret.CalculateCaretRectangle().TransformToAABB(transform);
            Vector scroll = this.area.TextView.ScrollOffset;
            return new Rect(caret.X - scroll.X, caret.Y - scroll.Y, caret.Width, caret.Height);
        }
    }

    public override TextSelection Selection
    {
        get
        {
            (int from, int to) = this.Shown();
            int start = this.area.Caret.Offset;
            int end = start;
            if (!this.area.Selection.IsEmpty)
            {
                ISegment selected = this.area.Selection.SurroundingSegment;
                (start, end) = (selected.Offset, selected.EndOffset);
            }

            return new TextSelection(ToShown(start, from, to), ToShown(end, from, to));
        }

        set
        {
            // A long selection shows here cut short: given back as it was, it stays whole, so what is typed replaces all of it.
            if (!this.area.Selection.IsEmpty && value == this.Selection)
            {
                return;
            }

            // After its text went in, Android puts the caret where it counts it to be, on the line as it was before. Return and
            // "- " change that line: the caret is already right, and its count is not.
            (DocumentLine line, int prefix) = this.CaretLine();
            if (this.entering is { } before && value.Start == value.End && before != (line.LineNumber, prefix))
            {
                this.entering = null;
                return;
            }

            (int from, int to) = this.Shown();
            this.Hold();
            int start = FromShown(Math.Min(value.Start, value.End), from, to);
            int end = FromShown(Math.Max(value.Start, value.End), from, to);
            if (start == end)
            {
                this.area.ClearSelection();
            }
            else
            {
                this.area.Selection = AvaloniaEdit.Editing.Selection.Create(this.area, start, end);
            }

            this.area.Caret.Offset = end;
        }
    }

    // Asks for the keyboard when it is down although the text has the focus.
    public void ShowKeyboard() => this.RaiseInputPaneActivationRequested();

    // Where a line's words start: after its indent, its box, its # or its bullet.
    public static int PrefixLength(string line)
    {
        if (TodoLabels.TextStart(line) is >= 0 and var text)
        {
            return Math.Min(text, line.Length);
        }

        int marks = 0;
        while (marks < line.Length && line[marks] == '#')
        {
            marks++;
        }

        if (marks is > 0 and <= 6 && marks < line.Length && line[marks] == ' ')
        {
            return marks + 1;
        }

        int indent = line.Length - line.TrimStart().Length;
        return line.AsSpan(indent).StartsWith("* ") || (indent > 0 && line.AsSpan(indent).StartsWith("> ")) ? indent + 2 : indent;
    }

    public override void SetPreeditText(string? preeditText)
    {
    }

    // What the keyboard is shown: the words of the caret's line, or of all the lines selected.
    private (int From, int To) Shown()
    {
        if (this.held is var (heldFrom, heldTo) && !heldFrom.IsDeleted && !heldTo.IsDeleted)
        {
            return (heldFrom.Offset, heldTo.Offset);
        }

        (DocumentLine line, int prefix) = this.CaretLine();
        if (this.area.Selection.IsEmpty)
        {
            int caret = Math.Clamp(this.area.Caret.Offset, line.Offset + prefix, line.EndOffset);
            return Window(line.Offset + prefix, line.EndOffset, caret, caret);
        }

        TextDocument document = this.area.Document;
        ISegment selected = this.area.Selection.SurroundingSegment;
        DocumentLine first = document.GetLineByOffset(selected.Offset);
        int from = Math.Min(selected.Offset, first.Offset + PrefixLength(document.GetText(first)));
        return Window(from, document.GetLineByOffset(selected.EndOffset).EndOffset, selected.Offset, selected.EndOffset);
    }

    // Android limits what goes to another app: of a longer text, the part around the caret or the selection. A selection
    // longer than that is the whole part, shown cut short.
    public static (int From, int To) Window(int from, int to, int start, int end)
    {
        if (to - from <= Longest)
        {
            return (from, to);
        }

        if (end - start > Longest)
        {
            return (start, end);
        }

        int first = Math.Clamp(((start + end) / 2) - (Longest / 2), Math.Max(from, end - Longest), Math.Min(start, to - Longest));
        return (first, first + Longest);
    }

    // Typing over a selection comes in steps: the caret to its end, as many characters deleted before it, then the text.
    // The keyboard counts them all from the selection's first line, so that is what it is shown until they are done.
    private void Hold()
    {
        if (this.held != null)
        {
            return;
        }

        // In a line too long to show whole, the part shown moves with the caret: kept still too while it counts from it.
        (int from, int to) = this.Shown();
        if (this.area.Selection.IsEmpty && to - from < Longest)
        {
            return;
        }

        TextAnchor start = this.area.Document.CreateAnchor(from);
        start.MovementType = AnchorMovementType.BeforeInsertion;
        start.SurviveDeletion = true;
        TextAnchor end = this.area.Document.CreateAnchor(to);
        end.MovementType = AnchorMovementType.AfterInsertion;
        end.SurviveDeletion = true;
        this.held = (start, end);
        Dispatcher.UIThread.Post(
            () =>
            {
                this.held = null;
                this.OnCaretMoved();
            },
            DispatcherPriority.Send);
    }

    // Of a selection too long to show, the last place stands for its end.
    private static int ToShown(int offset, int from, int to) => Math.Min(Math.Clamp(offset, from, to) - from, Longest);

    private static int FromShown(int index, int from, int to) => index >= Longest ? to : Math.Clamp(from + index, from, to);

    private (DocumentLine Line, int Prefix) CaretLine()
    {
        TextDocument document = this.area.Document;
        DocumentLine line = document.GetLineByOffset(Math.Min(this.area.Caret.Offset, document.TextLength));
        return (line, PrefixLength(document.GetText(line)));
    }

    private void OnCaretMoved()
    {
        if (this.area.Document == null)
        {
            return;
        }

        this.RaiseCursorRectangleChanged();
        this.RaiseSurroundingTextChanged();
        this.RaiseSelectionChanged();

        // Return and "- " change the line under the keyboard while it waits for its own key to be handled, when it does not
        // listen: told again once that is over, or it would go on correcting the line before.
        // The same for a selection, set just before or after its caret.
        (DocumentLine line, int prefix) = this.CaretLine();
        (int, int) now = this.area.Selection.IsEmpty ? (line.LineNumber, prefix) : (-1, this.area.Selection.GetHashCode());
        if (now != this.last)
        {
            this.last = now;
            Dispatcher.UIThread.Post(() =>
            {
                this.RaiseSurroundingTextChanged();
                this.RaiseSelectionChanged();
            });
        }
    }
}
