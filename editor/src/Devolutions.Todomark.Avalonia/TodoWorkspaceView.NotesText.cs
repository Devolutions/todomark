namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using global::Avalonia.Input;
using AvaloniaEdit.Document;

// Free text under a task in the phone's notes: an indented line, which the format reads as the task's description.
public partial class TodoWorkspaceView
{
    // A line started under a task and still empty. Left that way it is taken out again: a blank line ends the task's block,
    // and would cut the subtasks after it from their task.
    private TextAnchor? notesUnder;

    // The text key: a line under the caret's task to write on; on a line not started yet, that line itself.
    public void WriteUnderNotesTask()
    {
        if (this.NotesLineInfo is not { } info || this.viewModel is not { } vm)
        {
            return;
        }

        TodoDocument doc = vm.Document;
        int index = this.NotesLine;
        if (info is not { Kind: TodoLineKind.Task, Task: { } task })
        {
            this.IndentNotes(outdent: LeadingSpace(doc.Lines[index]).Length > 0);
            return;
        }

        List<string> lines = [.. doc.Lines];
        if (task.Text.Trim().Length == 0)
        {
            string? under = this.IndentUnderTask(doc, index);
            lines[index] = under ?? string.Empty;
            this.ApplyLines(lines, index);
            if (under != null)
            {
                this.WatchEmptyNotesLine(index, lines.Count);
            }

            return;
        }

        int at = index + 1;
        while (at < task.End && doc.LineInfo[at].Kind is TodoLineKind.Note or TodoLineKind.Property or TodoLineKind.Description)
        {
            at++;
        }

        lines.Insert(at, LeadingSpace(doc.Lines[index]) + TodoSettings.IndentUnit(doc));
        this.ApplyLines(lines, at);
        this.WatchEmptyNotesLine(at, lines.Count);
    }

    private void WatchEmptyNotesLine(int index, int lineCount)
    {
        TextDocument document = this.Editor.Document;
        if (document.LineCount != lineCount || document.GetText(document.GetLineByNumber(index + 1)).Trim().Length > 0)
        {
            // Refused (the text changed since it was last read), or not empty.
            return;
        }

        this.notesUnder = document.CreateAnchor(document.GetLineByNumber(index + 1).Offset);
        this.notesUnder.MovementType = AnchorMovementType.BeforeInsertion;
    }

    private static string LeadingSpace(string line) => line[..(line.Length - line.TrimStart().Length)];

    // The indent of a line that belongs to the task above; null with no task right above.
    private string? IndentUnderTask(TodoDocument doc, int index)
    {
        for (int i = index - 1; i >= 0; i--)
        {
            switch (doc.LineInfo[i].Kind)
            {
                case TodoLineKind.Task:
                    return LeadingSpace(doc.Lines[i]) + TodoSettings.IndentUnit(doc);
                case TodoLineKind.Note or TodoLineKind.Property or TodoLineKind.Description:
                    continue;
                default:
                    return null;
            }
        }

        return null;
    }

    // The indent keys on a line that is neither a task nor a heading: under the task above, or back out.
    private void IndentNotesText(TodoDocument doc, int index, bool outdent)
    {
        string text = doc.Lines[index];
        string indent = LeadingSpace(text);
        if (outdent)
        {
            this.ReplaceNotesLine(text[Math.Min(TodoSettings.IndentUnit(doc).Length, indent.Length)..]);
        }
        else if (this.IndentUnderTask(doc, index) is { } under && indent.Length < under.Length)
        {
            this.ReplaceNotesLine(under + text.TrimStart());
        }
    }

    // Return in text under a task goes on at the same place; on an empty line it goes back to the margin.
    private bool OnNotesTextEnter(int index, string text, List<string> lines)
    {
        string indent = LeadingSpace(text);
        if (indent.Length == 0)
        {
            return false;
        }

        if (text.Trim().Length == 0)
        {
            this.notesUnder = null;
            if (index > 0 && index + 1 < lines.Count && lines[index + 1].Trim().Length > 0 && LeadingSpace(lines[index + 1]).Length > 0)
            {
                // Subtasks follow: a blank line here would cut them from their task.
                lines.RemoveAt(index);
                this.ApplyLines(lines, index - 1);
                return true;
            }

            lines[index] = string.Empty;
            this.ApplyLines(lines, index, 0);
            return true;
        }

        int column = Math.Max(indent.Length, this.ColumnInLine());
        lines[index] = text[..column].TrimEnd();
        if (lines[index].Length == 0)
        {
            return false;
        }

        lines.Insert(index + 1, indent + text[column..].TrimStart());
        this.ApplyLines(lines, index + 1, indent.Length);
        this.WatchEmptyNotesLine(index + 1, lines.Count);
        return true;
    }

    // Backspace before the first word takes the line's mark off, then its indent, as it takes a task's box off.
    private void OnNotesKeyDown(object? sender, KeyEventArgs e)
    {
        if (!this.IsNotes || e.Handled || e.Key != Key.Back || e.KeyModifiers != KeyModifiers.None || this.Editor.SelectionLength > 0 || this.viewModel is not { } vm)
        {
            return;
        }

        string text = this.Editor.Document.GetText(this.Editor.Document.GetLineByOffset(this.Editor.CaretOffset));
        int prefix = TodoKeyboardClient.PrefixLength(text);
        if (prefix == 0 || TodoLabels.TextStart(text) >= 0 || this.ColumnInLine() != prefix)
        {
            return;
        }

        e.Handled = true;
        string indent = LeadingSpace(text);
        this.ReplaceNotesLine(prefix > indent.Length ? indent + text[prefix..] : text[Math.Min(TodoSettings.IndentUnit(vm.Document).Length, indent.Length)..]);
    }

    // Typing ends, or the sheet is about to be left or saved for good: an empty line under a task does not stay behind, even
    // with the caret still on it. The caret goes back to the end of the line before.
    public void FinishNotesLine() => this.DropEmptyNotesLine(caretOnIt: true);

    private void DropEmptyNotesLine() => this.DropEmptyNotesLine(caretOnIt: false);

    private void DropEmptyNotesLine(bool caretOnIt)
    {
        if (this.notesUnder is not { } anchor)
        {
            return;
        }

        TextDocument document = this.Editor.Document;
        if (anchor.IsDeleted)
        {
            this.notesUnder = null;
            return;
        }

        DocumentLine line = document.GetLineByOffset(anchor.Offset);
        bool empty = document.GetText(line).Trim().Length == 0;
        if (line.LineNumber == this.Editor.TextArea.Caret.Line)
        {
            if (!caretOnIt || !empty)
            {
                return;
            }

            if (line.PreviousLine is { } before)
            {
                this.Editor.CaretOffset = before.EndOffset;
            }
        }

        this.notesUnder = null;
        if (empty)
        {
            document.Remove(line.Offset, line.TotalLength);
        }
    }
}
