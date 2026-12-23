namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.Linq;
using global::Avalonia.Threading;
using AvaloniaEdit.Document;

// What the phone's bar of keys adds to a line without its syntax being typed: a status, a tag, a person, a photo.
public partial class TodoWorkspaceView
{
    private const int MostNotesSuggestions = 12;

    // The names that finish the @tag or #person being typed; empty once it is written, or the caret left it.
    public event Action<IReadOnlyList<string>>? NotesSuggested;

    // A finger held on a task's box, with its line.
    public event Action<int>? NotesBoxHeld;

    private bool notesTextChanged;

    private int notesTypedAt = -1;

    private bool notesSuggestionsQueued;

    // Names are offered for what was just typed, not wherever the caret goes: a tap at the end of a tag changes nothing.
    private void QueueNotesSuggestions(bool typed)
    {
        this.notesTextChanged |= typed;
        if (!this.IsNotes || this.notesSuggestionsQueued)
        {
            return;
        }

        this.notesSuggestionsQueued = true;
        Dispatcher.UIThread.Post(
            () =>
            {
                this.notesSuggestionsQueued = false;
                int caret = this.Editor.CaretOffset;
                if (this.notesTextChanged)
                {
                    this.notesTextChanged = false;
                    this.notesTypedAt = caret;
                    this.NotesSuggested?.Invoke(this.NotesSuggestions());
                }
                else if (caret != this.notesTypedAt)
                {
                    this.NotesSuggested?.Invoke([]);
                }
            },
            DispatcherPriority.Background);
    }

    private IReadOnlyList<string> NotesSuggestions()
    {
        if (!this.IsNotes || this.viewModel == null || this.Editor.SelectionLength > 0 || this.NotesMark() is not { } mark)
        {
            return [];
        }

        this.viewModel.SetText(this.Editor.Text);
        DocumentLine line = this.Editor.Document.GetLineByOffset(mark.Offset);
        // The tags that wait for a value (@every=) are left to those who type them: the common ones are in the properties.
        // Those the line already has are not offered again.
        string text = this.Editor.Document.GetText(line);
        // "@work," is the tag @work: the punctuation after a name is not part of it.
        HashSet<string> there = new(text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(static w => w.TrimEnd(',', '.', ';', ':', '!', '?', ')')), StringComparer.OrdinalIgnoreCase);
        return TodoCompletion.Suggest(this.viewModel.Document, text, mark.EndOffset - line.Offset, this.viewModel.Now) is { } offer
            ? [.. offer.Items.Select(static i => i.Insert).Where(i => !i.EndsWith('=') && !there.Contains(i)).Take(MostNotesSuggestions)]
            : [];
    }

    // The word that starts with @ or #, when the caret is at its end.
    private ISegment? NotesMark()
    {
        TextDocument document = this.Editor.Document;
        int caret = this.Editor.CaretOffset;
        DocumentLine line = document.GetLineByOffset(caret);
        if (caret < line.EndOffset && !char.IsWhiteSpace(document.GetCharAt(caret)))
        {
            return null;
        }

        int start = caret;
        while (start > line.Offset && !char.IsWhiteSpace(document.GetCharAt(start - 1)))
        {
            start--;
        }

        return start < caret && document.GetCharAt(start) is '@' or '#' ? new TextSegment { StartOffset = start, EndOffset = caret } : null;
    }

    // The tag and person keys: their mark, apart from the word before it.
    public void StartNotesMark(char mark)
    {
        TextDocument document = this.Editor.Document;
        int caret = this.Editor.CaretOffset;
        if (this.NotesMark() is { Length: 1 } open)
        {
            // Another mark just started, or the same key tapped again: not two in a row.
            document.Replace(open, mark.ToString());
            this.QueueNotesSuggestions(typed: true);
            return;
        }

        DocumentLine line = document.GetLineByOffset(caret);
        bool apart = caret == line.Offset || char.IsWhiteSpace(document.GetCharAt(caret - 1));
        string text = (apart ? string.Empty : " ") + mark;

        // Before a word, a space keeps the name being typed apart from it; the caret stays before that space.
        bool before = caret < line.EndOffset && !char.IsWhiteSpace(document.GetCharAt(caret));
        document.Insert(caret, before ? text + " " : text);
        this.Editor.CaretOffset = caret + text.Length;
        this.Editor.TextArea.Caret.BringCaretToView();
    }

    public void PickNotesSuggestion(string name)
    {
        if (this.NotesMark() is not { } mark)
        {
            return;
        }

        TextDocument document = this.Editor.Document;
        int start = mark.Offset;
        bool spaced = mark.EndOffset < document.TextLength && document.GetCharAt(mark.EndOffset) == ' ';
        document.Replace(mark, spaced ? name : name + " ");
        this.Editor.CaretOffset = start + name.Length + 1;
        this.Editor.TextArea.Caret.BringCaretToView();
    }

    // Closed without a pick: a mark with nothing after it goes too, with the space put before it at the end of a line.
    public void DropNotesMark()
    {
        if (this.NotesMark() is not { Length: 1 } mark)
        {
            return;
        }

        TextDocument document = this.Editor.Document;
        DocumentLine line = document.GetLineByOffset(mark.Offset);
        bool space = mark.EndOffset == line.EndOffset && mark.Offset - line.Offset > TodoKeyboardClient.PrefixLength(document.GetText(line)) && document.GetCharAt(mark.Offset - 1) == ' ';
        document.Remove(mark.Offset - (space ? 1 : 0), space ? 2 : 1);
    }

    // A photo's link where the caret is, with a space on each side of it.
    public void InsertNotesLink(string link)
    {
        TextDocument document = this.Editor.Document;
        int caret = this.Editor.CaretOffset;
        DocumentLine line = document.GetLineByOffset(caret);
        string before = caret > line.Offset && !char.IsWhiteSpace(document.GetCharAt(caret - 1)) ? " " : string.Empty;
        string after = caret < line.EndOffset && !char.IsWhiteSpace(document.GetCharAt(caret)) ? " " : string.Empty;
        document.Insert(caret, before + link + after);
        this.Editor.CaretOffset = caret + before.Length + link.Length + after.Length;
        this.Editor.TextArea.Caret.BringCaretToView();
    }

    // The caret's line one place up or down, as Alt+Up and Alt+Down move it on a desktop: a task goes with its notes and
    // its subtasks, among the tasks of its level; a heading with its whole section.
    public void MoveNotesLine(bool up)
    {
        if (this.NotesLineInfo is not { } info || this.viewModel is not { } vm)
        {
            return;
        }

        TodoDocument doc = vm.Document;
        int index = this.NotesLine;
        if (info is { Kind: TodoLineKind.Task, Task: { } task })
        {
            this.MoveTask(doc, task, up);
        }
        else if (!this.MoveSection(doc, index, up) && doc.Lines[index].Trim().Length > 0)
        {
            this.MoveLine(doc, index, up);
        }

        this.Editor.TextArea.Caret.BringCaretToView();
        this.NotesLineChanged?.Invoke();
    }

    public bool RedoLast()
    {
        if (!this.Editor.CanRedo)
        {
            return false;
        }

        this.Editor.Redo();
        return true;
    }

    // The task written on a line, read from the text as it is now; null when the line is not a task's first.
    public TodoTask? NotesTaskAt(int index)
    {
        if (this.viewModel is not { } vm)
        {
            return null;
        }

        vm.SetText(this.Editor.Text);
        return index >= 0 && index < vm.Document.LineInfo.Count && vm.Document.LineInfo[index] is { Kind: TodoLineKind.Task, Task: { } task } && task.Line == index ? task : null;
    }

    // Sets a line's status. False when the task is no longer on that line: closed, it may have gone to Done.
    public bool SetNotesStatus(int index, char status)
    {
        if (this.viewModel is not { } vm)
        {
            return false;
        }

        vm.SetText(this.Editor.Text);
        TodoDocument now = vm.Document;
        if (index >= now.LineInfo.Count || now.LineInfo[index] is not { Kind: TodoLineKind.Task, Task: { } task })
        {
            return false;
        }

        List<string> changed = TodoActions.SetStatus(now, task, status, vm.Me, vm.Now);
        this.ApplyLines(changed, index, CaretAfterRewrite(now.Lines[index], changed, index, TaskTextStart(now.Lines[index])));

        // In place when every other line is as it was: a task of the same words may have taken the place of one that left.
        return changed.Count == now.Lines.Count && Enumerable.Range(0, changed.Count).All(i => i == index || changed[i] == now.Lines[i]);
    }
}
