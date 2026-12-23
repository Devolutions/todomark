namespace Devolutions.Todomark.Mobile;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Devolutions.Todomark.Mobile.Resources;
using Devolutions.Todomark.Views;

// The changes the phone's screens make to the open sheet without typing: a task's details, the quick add line, a box
// checked in the search. Each is a plain edit of the sheet's lines, made through its editor so undo and the save after
// it work as they do on a desktop.
public sealed class MobileEdits
{
    private MobileSheet? sheet;

    private bool committing;

    // A change worth telling, with undo: "Done: Call the ISP".
    public event Action<string>? Toast;

    private TodoDocument? Doc => this.sheet?.ViewModel.Document;

    private string Me => this.sheet?.ViewModel.Me ?? string.Empty;

    public void Attach(MobileSheet? next)
    {
        if (this.sheet != null)
        {
            this.sheet.ViewModel.PropertyChanged -= this.OnSheetChanged;
        }

        this.sheet = next;
        this.DropUndo();
        if (next != null)
        {
            next.ViewModel.PropertyChanged += this.OnSheetChanged;
        }
    }

    private void OnSheetChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TodoWorkspaceViewModel.Text) && !this.committing)
        {
            // Undo would put back a copy from before this change, losing it.
            this.DropUndo();
        }
    }

    // The file of the first image the line links to, when it is there.
    public string? ImageFile(TodoTask task)
    {
        try
        {
            return TodoImages.FirstImage(task) is { } target && this.sheet?.Store?.Path is { } sheetPath ? TodoLinks.ResolveFile(target, sheetPath) : null;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // A link to a place the app may not read, or not a path at all: no picture.
            return null;
        }
    }

    // Writes the new lines through the editor (one undo step, saved and synced after).
    public void Apply(List<string> lines)
    {
        if (this.sheet == null || this.Doc is not { } doc)
        {
            return;
        }

        this.committing = true;
        try
        {
            this.DropUndo();
            this.undoText = doc.Text;
            this.sheet.View.ReplaceText(string.Join(doc.Eol, lines));
        }
        finally
        {
            this.committing = false;
        }
    }

    private string? undoText;

    // The toast's Undo is for the change it names: another change, or typing, takes it away.
    public event Action? UndoGone;

    private void DropUndo()
    {
        this.undoText = null;
        this.UndoGone?.Invoke();
    }

    // Puts back the text from before the last change made here: the toast's Undo.
    public bool Undo()
    {
        if (this.undoText is not { } before || this.sheet == null)
        {
            return false;
        }

        this.undoText = null;
        this.committing = true;
        try
        {
            this.sheet.View.ReplaceText(before);
        }
        finally
        {
            this.committing = false;
        }

        return true;
    }

    // This task in the newest parse: a row's task is from the parse it was drawn from, and a change since may
    // have shifted the lines. Found by its words, the nearest to its old line; never whatever now sits on that line.
    public TodoTask? Current(TodoTask task) => this.Doc?.AllTasks()
        .Where(t => t.Text == task.Text && t.Char == task.Char)
        .OrderBy(t => Math.Abs(t.Line - task.Line))
        .FirstOrDefault();

    public void ToggleDone(TodoTask task) => this.SetDone(task, !task.IsClosed);

    // The capture line's words, to a section of this sheet by name (the inbox when null): one undo step, as any change
    // made here.
    public bool AddLine(string? sectionName, string text)
    {
        if (this.Doc is not { } doc || text.Trim().Length == 0)
        {
            return false;
        }

        this.Apply(TodoActions.AddTo(doc, sectionName, text, DateTime.Now).Lines);
        return true;
    }

    private void SetDone(TodoTask task, bool done)
    {
        if (this.Doc is not { } doc || this.Current(task) is not { } now || now.IsClosed == done)
        {
            return;
        }

        this.Apply(TodoActions.ToggleDone(doc, now, this.Me, DateTime.Now));
        this.Toast?.Invoke(string.Format(CultureInfo.CurrentCulture, done ? AppStrings.Toast_Done : AppStrings.Toast_Reopened, TaskRowText.Title(now)));
    }
}
