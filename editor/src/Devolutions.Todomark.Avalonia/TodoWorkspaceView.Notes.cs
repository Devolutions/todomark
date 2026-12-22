namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.Linq;
using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Input;
using global::Avalonia.Input.TextInput;
using global::Avalonia.Interactivity;
using global::Avalonia.Media;
using global::Avalonia.Threading;
using global::Avalonia.VisualTree;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;

// The list as a page of notes, for a phone: the same editor and the same file as the desktop's list, in the phone's own
// font, with nothing that opens by itself while one types. "- " starts a task, "# " a heading, the rest is free text. The
// host puts its bar of keys over the keyboard and asks for a line's date, priority and colour through the calls below.
public partial class TodoWorkspaceView
{
    public static readonly StyledProperty<bool> IsNotesProperty = AvaloniaProperty.Register<TodoWorkspaceView, bool>(nameof(IsNotes));

    // Slightly larger than the desktop's text, as a phone's notes are, and growing with the same setting.
    private const double NotesFontSize = 17;

    private TodoKeyboardClient? keyboard;

    private bool notesReady;

    // A finger down on a box: ticked when it lifts in place, left alone when it scrolls.
    private (Point At, Action Click)? notesPress;

    // A finger held on a word, and the word: moving it extends the selection.
    private (int From, int To)? notesHeld;

    public bool IsNotes
    {
        get => this.GetValue(IsNotesProperty);
        set => this.SetValue(IsNotesProperty, value);
    }

    // The caret came to another line, or its line changed.
    public event Action? NotesLineChanged;

    private void ApplyNotes()
    {
        TextArea area = this.Editor.TextArea;
        if (!this.notesReady)
        {
            this.notesReady = true;
            this.InitializeNotes(area);
        }

        TodoHangingFormatter.Install(area.TextView, () => this.IsNotes);
        this.Editor.Options.LineHeightFactor = this.IsNotes ? 1.5f : 1f;
        this.Editor.Padding = this.IsNotes ? new Thickness(16, 4, 12, 4) : this.IsCompact ? new Thickness(10, 8, 10, 8) : new Thickness(20, 10, 20, 10);
        TextInputOptions.SetMultiline(area, true);
        TextInputOptions.SetAutoCapitalization(area, this.IsNotes);
        TextInputOptions.SetReturnKeyType(area, TextInputReturnKeyType.Return);
        if (this.preview != null)
        {
            this.preview.FilterBy = this.PillFilter();
            this.preview.PlainTitles = this.IsNotes;
            this.preview.HangingBoxes = this.IsNotes;
        }

        if (this.colorizer != null)
        {
            this.colorizer.PlainTitles = this.IsNotes;
        }

        this.Editor.TextArea.TextView.Redraw();

        this.HideSelectionBar();
        this.ApplyAppearance();
    }

    // A pill that filters would take the tap that puts the caret in its line.
    private Action<string>? PillFilter() => this.IsNotes || this.viewModel is not { } vm ? null : query => vm.SearchText = query;

    private void InitializeNotes(TextArea area)
    {
        this.keyboard = new TodoKeyboardClient(area);
        area.AddHandler(TextInputMethodClientRequestedEvent, (_, e) =>
        {
            if (this.IsNotes && !area.IsReadOnly)
            {
                e.Client = this.keyboard;
            }
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        area.TextEntering += this.OnNotesEntering;
        area.AddHandler(KeyDownEvent, this.OnNotesKeyDown, RoutingStrategies.Tunnel);
        area.LostFocus += (_, _) => this.FinishNotesLine();
        area.TextView.DocumentChanged += (_, _) =>
        {
            // The sheet was read again: what was remembered of the text before is not about this one.
            this.notesUnder = null;
            this.notesPress = null;
            TodoHangingFormatter.Install(area.TextView, () => this.IsNotes);
        };
        this.InitializeHandles(area);
        area.AddHandler(PointerReleasedEvent, this.OnNotesReleased, RoutingStrategies.Tunnel);
        area.AddHandler(PointerMovedEvent, this.OnNotesMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        area.AddHandler(ContextRequestedEvent, this.OnNotesHeld, RoutingStrategies.Tunnel);
        this.Editor.AddHandler(TappedEvent, this.OnNotesTapped, RoutingStrategies.Bubble, handledEventsToo: true);
        area.Caret.PositionChanged += (_, _) =>
        {
            if (this.IsNotes)
            {
                this.KeepCaretInWords();
                if (this.notesUnder != null)
                {
                    Dispatcher.UIThread.Post(this.DropEmptyNotesLine);
                }

                this.NotesLineChanged?.Invoke();
            }
        };
    }

    // Android's keyboard sends Return as text, not as a key: the same next task, bullet or split as the key gives.
    private void OnNotesEntering(object? sender, TextInputEventArgs e)
    {
        if (this.IsNotes && e.Text is ("\n" or "\r\n") && this.viewModel != null && this.Editor.SelectionLength == 0)
        {
            this.viewModel.SetText(this.Editor.Text);
            (int index, string text, TodoLineInfo info) = this.CurrentLine();
            e.Handled = this.OnEnter(index, text, info, info.Kind == TodoLineKind.Task ? info.Task : null);
        }
    }

    // The box is one thing to tap, not four characters to step through: the caret goes to the words after it.
    private void KeepCaretInWords()
    {
        TextDocument document = this.Editor.Document;
        if (this.Editor.SelectionLength > 0 || document.IsInUpdate)
        {
            return;
        }

        DocumentLine line = document.GetLineByOffset(this.Editor.CaretOffset);
        if (TodoLabels.TextStart(document.GetText(line)) is > 0 and var start && this.Editor.CaretOffset < line.Offset + Math.Min(start, line.Length))
        {
            this.Editor.CaretOffset = line.Offset + Math.Min(start, line.Length);
        }
    }

    // ---------- fingers ----------

    private void OnNotesReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (this.notesHeld != null)
        {
            // Lifted after selecting: not a tap, which would drop the selection.
            this.notesHeld = null;
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }

        if (this.notesPress is not { } press)
        {
            return;
        }

        this.notesPress = null;
        Point now = e.GetPosition(this.Editor);
        if (Math.Abs(now.X - press.At.X) < 10 && Math.Abs(now.Y - press.At.Y) < 10)
        {
            e.Handled = true;
            press.Click();
        }
    }

    private void OnNotesMoved(object? sender, PointerEventArgs e)
    {
        if (this.notesHeld is not { } word || this.Editor.GetPositionFromPoint(e.GetPosition(this.Editor)) is not { } position)
        {
            return;
        }

        e.Handled = true;
        int at = this.Editor.Document.GetOffset(position.Location);
        this.SelectNotes(Math.Min(word.From, at), Math.Max(word.To, at));
    }

    // Held (or right-clicked): the word under the finger is selected.
    private void OnNotesHeld(object? sender, ContextRequestedEventArgs e)
    {
        if (!this.IsNotes)
        {
            return;
        }

        e.Handled = true;
        this.notesPress = null;
        if (!e.TryGetPosition(this.Editor, out Point point) || this.Editor.GetPositionFromPoint(point) is not { } position)
        {
            return;
        }

        this.Editor.TextArea.Focus();
        this.notesHeld = this.SelectNotesWord(this.Editor.Document.GetOffset(position.Location));
    }

    // A tap puts the caret there and starts typing. On the way up, not down: a scroll leaves the caret and the selection.
    private void PlaceNotesCaret(int offset)
    {
        this.Editor.TextArea.ClearSelection();
        this.Editor.CaretOffset = Math.Min(offset, this.Editor.Document.TextLength);
        this.StartNotesTyping();
    }

    // Where the caret is, to come back to; past the end, the end.
    public int NotesCaret
    {
        get => this.Editor.CaretOffset;
        set => this.Editor.CaretOffset = Math.Clamp(value, 0, this.Editor.Document.TextLength);
    }

    public void StartNotesTyping()
    {
        this.Editor.TextArea.Focus();
        this.keyboard?.ShowKeyboard();
        this.Editor.TextArea.Caret.BringCaretToView();
    }

    private (int From, int To) SelectNotesWord(int at)
    {
        TextDocument document = this.Editor.Document;
        DocumentLine line = document.GetLineByOffset(at);
        int first = line.Offset + TodoKeyboardClient.PrefixLength(document.GetText(line));
        int from = Math.Max(at, first);
        int to = from;
        while (from > first && !char.IsWhiteSpace(document.GetCharAt(from - 1)))
        {
            from--;
        }

        while (to < line.EndOffset && !char.IsWhiteSpace(document.GetCharAt(to)))
        {
            to++;
        }

        this.SelectNotes(from, to);
        return (from, to);
    }

    private void SelectNotes(int from, int to)
    {
        this.Editor.TextArea.Caret.Offset = to;
        this.Editor.TextArea.Selection = from == to ? this.Editor.TextArea.Selection : Selection.Create(this.Editor.TextArea, from, to);
        this.Editor.TextArea.TextView.Redraw();
    }

    // A tap in the empty space under the text goes on writing there, on a line of its own.
    private void OnNotesTapped(object? sender, TappedEventArgs e)
    {
        if (!this.IsNotes)
        {
            return;
        }

        TextView view = this.Editor.TextArea.TextView;
        if (e.GetPosition(view).Y + view.ScrollOffset.Y <= view.DocumentHeight)
        {
            return;
        }

        TextDocument document = this.Editor.Document;
        if (document.GetText(document.GetLineByNumber(document.LineCount)).Trim().Length > 0)
        {
            document.Insert(document.TextLength, this.viewModel?.Document.Eol ?? "\n");
        }

        this.Editor.CaretOffset = document.TextLength;
        this.Editor.TextArea.Focus();
        this.Editor.TextArea.Caret.BringCaretToView();
    }

    // ---------- the bar of keys and the line's properties ----------

    public int NotesLine => this.Editor.TextArea.Caret.Line - 1;

    public TodoLineInfo? NotesLineInfo
    {
        get
        {
            if (this.viewModel == null)
            {
                return null;
            }

            this.viewModel.SetText(this.Editor.Text);
            return this.NotesLine < this.viewModel.Document.LineInfo.Count ? this.viewModel.Document.LineInfo[this.NotesLine] : null;
        }
    }

    // A change to the words of the caret's task: its date, its priority, its colour.
    public void EditNotesTask(Func<string, string> change)
    {
        if (this.NotesLineInfo is { Kind: TodoLineKind.Task, Task: { } task } && task.Line == this.NotesLine)
        {
            this.ReplaceNotesLine(TodoEdits.SetText(this.viewModel!.Document.Lines, task.Line, change(task.Text))[task.Line]);
        }
    }

    // The box key: a line becomes a task, a task becomes plain text again.
    public void ToggleNotesTask()
    {
        (string indent, string words, bool isTask, bool _) = this.NotesParts();
        this.ReplaceNotesLine(isTask ? indent + words : indent + "[ ] " + words);
    }

    // The # key: a line becomes a heading, a heading becomes plain text again.
    public void ToggleNotesHeading()
    {
        (string _, string words, bool _, bool isHeading) = this.NotesParts();
        this.ReplaceNotesLine(isHeading ? words : "# " + words);
    }

    public void IndentNotes(bool outdent)
    {
        if (this.NotesLineInfo is not { } info || this.viewModel == null)
        {
            return;
        }

        TodoDocument doc = this.viewModel.Document;
        if (info is { Kind: TodoLineKind.Task, Task: { } task })
        {
            this.Indent(doc, task, outdent);
        }
        else if (info.Kind == TodoLineKind.Heading)
        {
            this.ChangeHeadingLevel(doc, this.NotesLine, outdent ? -1 : 1);
        }
        else
        {
            this.IndentNotesText(doc, this.NotesLine, outdent);
        }

        this.NotesLineChanged?.Invoke();
    }

    public string? NotesHeadingColor => this.NotesHeading is { } heading ? TodoSections.OwnColor(this.viewModel!.Document.Header, heading) : null;

    public void SetNotesHeadingColor(string? color)
    {
        if (this.NotesHeading != null)
        {
            this.ApplySectionColor(this.NotesLine, color);
            this.NotesLineChanged?.Invoke();
        }
    }

    // One character left or right. From the first word of a line, left goes to the end of the line before: the box and the
    // indent are not steps of their own.
    public void MoveNotesCaret(int by)
    {
        TextDocument document = this.Editor.Document;
        DocumentLine line = document.GetLineByOffset(this.Editor.CaretOffset);
        int inWords = this.Editor.CaretOffset - line.Offset - TodoKeyboardClient.PrefixLength(document.GetText(line));
        if (by < 0 && inWords <= 0 && this.Editor.SelectionLength == 0)
        {
            if (line.PreviousLine is { } before)
            {
                this.Editor.CaretOffset = before.EndOffset;
            }
        }
        else
        {
            (by < 0 ? AvaloniaEdit.EditingCommands.MoveLeftByCharacter : AvaloniaEdit.EditingCommands.MoveRightByCharacter).Execute(null, this.Editor.TextArea);
        }

        this.Editor.TextArea.Caret.BringCaretToView();
    }

    public void MoveNotesCaretToEnd()
    {
        AvaloniaEdit.EditingCommands.MoveToLineEnd.Execute(null, this.Editor.TextArea);
        this.Editor.TextArea.Caret.BringCaretToView();
    }

    private TodoHeading? NotesHeading => this.NotesLineInfo is { Kind: TodoLineKind.Heading } ? this.viewModel!.Document.Sections.FirstOrDefault(s => s.Line == this.NotesLine) : null;

    private (string Indent, string Words, bool IsTask, bool IsHeading) NotesParts()
    {
        TextDocument document = this.Editor.Document;
        string text = document.GetText(document.GetLineByOffset(this.Editor.CaretOffset));
        int prefix = TodoKeyboardClient.PrefixLength(text);
        return (text[..(text.Length - text.TrimStart().Length)], text[prefix..].TrimStart(), TodoLabels.TextStart(text) >= 0, prefix > 0 && text[0] == '#');
    }

    // Writes the caret's line, as one undo step, with the caret at the same place in its words.
    private void ReplaceNotesLine(string text)
    {
        TextDocument document = this.Editor.Document;
        DocumentLine line = document.GetLineByOffset(this.Editor.CaretOffset);
        string before = document.GetText(line);
        if (before == text)
        {
            return;
        }

        int inWords = Math.Max(0, this.Editor.CaretOffset - line.Offset - TodoKeyboardClient.PrefixLength(before));
        int start = line.Offset;
        document.Replace(line.Offset, line.Length, text);
        this.Editor.CaretOffset = start + Math.Min(text.Length, TodoKeyboardClient.PrefixLength(text) + inWords);
        this.NotesLineChanged?.Invoke();
    }
}
