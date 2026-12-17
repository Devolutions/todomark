namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.Linq;
using Devolutions.Todomark.Views.Resources;
using static Devolutions.Todomark.Views.ViewText;
using global::Avalonia.Controls;
using global::Avalonia.Interactivity;

// What the window's command palette can run on this sheet, beside what the view model already offers.
public partial class TodoWorkspaceView
{
    private bool popupsPaused;

    // A popup draws above everything in the window, the palette included: the selection's toolbar waits while it is open,
    // and comes back for the same selection once it closes.
    public void PausePopups(bool paused)
    {
        this.popupsPaused = paused;
        if (paused)
        {
            this.HideSelectionBar();
        }
        else
        {
            this.ScheduleSelectionBar();
        }
    }

    public void OpenFindReplace() => this.ShowFindReplace();

    public void OpenSettings() => this.OnEditHeader(this, new RoutedEventArgs());

    // Raised with a section's name and lines once they left this sheet; the host opens them as a new sheet.
    public event EventHandler<(string Name, List<string> Lines)>? SectionMovedOut;

    public void MoveSectionAtCaretToNewSheet() => this.MoveSectionToNewSheet(this.Editor.TextArea.Caret.Line - 1);

    // The heading a line sits under (the line itself when it is one); null above the first heading.
    private static TodoHeading? SectionOf(TodoDocument doc, int line)
    {
        TodoHeading? heading = null;
        foreach (TodoHeading h in doc.Sections)
        {
            if (h.Line <= line)
            {
                heading = h;
            }
        }

        return heading;
    }

    // The line menu's "Move section X to a new sheet"; absent above the first heading.
    private MenuItem? MoveSectionOutItem(TodoDocument doc, int line)
    {
        if (SectionOf(doc, line) is not { } heading)
        {
            return null;
        }

        string name = heading.Name.Trim();
        MenuItem item = new() { Header = Fmt(ViewStrings.Menu_MoveSection, name.Length > 40 ? name[..39] + "…" : name) };
        item.Click += (_, _) => this.MoveSectionToNewSheet(line);
        return item;
    }

    // The section a line is in, with everything under it up to the next heading of the same or a higher level, taken
    // out of this sheet in one edit (Ctrl+Z puts it back) and handed to the host as a new sheet.
    // Only the status lines of the header: other settings (views, lanes, archive) belong to the sheet they were written for.
    private static List<string> WithStatusLines(TodoDocument doc, List<string> taken)
    {
        List<string> statuses = [];
        for (int i = 0; i < doc.Lines.Count && i < doc.LineInfo.Count && doc.LineInfo[i].Kind == TodoLineKind.Header; i++)
        {
            if (doc.Lines[i].TrimStart().StartsWith("status ", StringComparison.OrdinalIgnoreCase))
            {
                statuses.Add(doc.Lines[i].Trim());
            }
        }

        return statuses.Count == 0 ? taken : ["---", .. statuses, "---", string.Empty, .. taken];
    }

    private void MoveSectionToNewSheet(int line)
    {
        if (this.viewModel?.Document is not { } doc)
        {
            return;
        }

        if (SectionOf(doc, line) is not { } heading)
        {
            this.viewModel.Status = ViewStrings.Status_CaretInSection;
            return;
        }

        int end = doc.Lines.Count;
        foreach (TodoHeading h in doc.Sections)
        {
            if (h.Line > heading.Line && h.Level <= heading.Level)
            {
                end = h.Line;
                break;
            }
        }

        List<string> taken = [.. doc.Lines.Skip(heading.Line).Take(end - heading.Line)];
        while (taken.Count > 1 && string.IsNullOrWhiteSpace(taken[^1]))
        {
            taken.RemoveAt(taken.Count - 1);
        }

        List<string> rest = [.. doc.Lines.Take(heading.Line), .. doc.Lines.Skip(heading.Line + taken.Count)];

        // Two blank lines meeting where the section was become one.
        int at = heading.Line;
        while (at > 0 && at < rest.Count && string.IsNullOrWhiteSpace(rest[at]) && string.IsNullOrWhiteSpace(rest[at - 1]))
        {
            rest.RemoveAt(at);
        }

        this.ApplyLines(rest, Math.Min(heading.Line, Math.Max(0, rest.Count - 1)), 0);
        this.viewModel.Status = Fmt(ViewStrings.Status_SectionMovedOut, heading.Name.Trim());
        this.SectionMovedOut?.Invoke(this, (heading.Name.Trim(), WithStatusLines(doc, taken)));
    }

    // Every completed task outside the Done section moved under it, as the line menu's "Move N completed tasks to Done"
    // does for the whole sheet. False when none would move.
    public bool MoveCompletedToDone()
    {
        if (this.viewModel?.Document is not { } doc)
        {
            return false;
        }

        if (TodoActions.ClosedOutsideDone(doc, null).Count == 0)
        {
            this.viewModel.Status = Fmt(ViewStrings.Status_NoCompletedOutside, TodoActions.DoneSectionName(doc));
            return false;
        }

        (List<string> lines, int moved) = TodoActions.MoveClosedToDone(doc, this.viewModel.Now, null);
        int caret = Math.Min(this.Editor.TextArea.Caret.Line - 1, lines.Count - 1);
        this.ApplyLines(lines, caret, 0);
        this.viewModel.Status = TodoWorkspaceViewModel.Undoable(Fmt(ViewStrings.Status_Moved_Tasks_To, Plural.Pick(moved, ViewStrings.Tasks_Completed_One, ViewStrings.Tasks_Completed_Other), TodoActions.DoneSectionName(doc)));
        return true;
    }
}
