namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.Globalization;
using Devolutions.Todomark.Views.Resources;
using static Devolutions.Todomark.Views.ViewText;

public enum TodoSaveState
{
    None,
    Saved,
    Unsaved,
    Failed,
}

// The status bar's parts. Each is empty, and hidden, when it has nothing to say. The counts come from the pass the side
// panel's counts already make when idle, and the caret's place from a binary search over the headings, so none of it
// adds work to a keystroke.
public sealed partial class TodoWorkspaceViewModel
{
    // The filters behind the progress counts: a click on a count shows its tasks.
    public const string OpenQuery = "-closed";

    public const string DoingQuery = "[-]";

    public const string OverdueQuery = "-closed due<today";

    private TodoSaveState saveState;

    private string saveTip = string.Empty;

    private string progressOpen = string.Empty;

    private string progressDoing = string.Empty;

    private string progressOverdue = string.Empty;

    private double progressDone;

    private string todayLoad = string.Empty;

    private string caretPlace = string.Empty;

    private string selectionText = string.Empty;

    public TodoSaveState SaveState
    {
        get => this.saveState;
        set
        {
            if (this.SetProperty(ref this.saveState, value))
            {
                this.OnPropertyChanged(nameof(this.SaveText));
                this.OnPropertyChanged(nameof(this.IsSaveVisible));
                this.OnPropertyChanged(nameof(this.IsSaveWarning));
                this.OnPropertyChanged(nameof(this.IsSavedState));
            }
        }
    }

    public string SaveText => this.saveState switch
    {
        TodoSaveState.Saved => ViewStrings.Save_Saved,
        TodoSaveState.Unsaved => ViewStrings.Save_NotSaved,
        TodoSaveState.Failed => ViewStrings.Save_Failed,
        _ => string.Empty,
    };

    // The status message that stands for a save: the save part shows it, so the toast does not. A host sets Status to this.
    public static string SavedStatus => ViewStrings.Save_Saved;

    // A status message with the Undo hint after it: the toast turns the hint into its Undo button.
    public static string Undoable(string message) => message + "  ·  " + ViewStrings.Status_UndoHint;

    public bool IsSaveVisible => this.saveState != TodoSaveState.None;

    public bool IsSavedState => this.saveState == TodoSaveState.Saved;

    public bool IsSaveWarning => this.saveState is TodoSaveState.Unsaved or TodoSaveState.Failed;

    // What a click on the save part does and where the sheet is, set by the host with the state.
    public string SaveTip
    {
        get => this.saveTip;
        set => this.SetProperty(ref this.saveTip, value);
    }

    public string ProgressOpen
    {
        get => this.progressOpen;
        private set => this.SetProperty(ref this.progressOpen, value);
    }

    public string ProgressDoing
    {
        get => this.progressDoing;
        private set => this.SetProperty(ref this.progressDoing, value);
    }

    public string ProgressOverdue
    {
        get => this.progressOverdue;
        private set => this.SetProperty(ref this.progressOverdue, value);
    }

    // Done tasks over all tasks, 0 to 100, for the thin bar beside the counts.
    public double ProgressDone
    {
        get => this.progressDone;
        private set => this.SetProperty(ref this.progressDone, value);
    }

    public string TodayLoad
    {
        get => this.todayLoad;
        private set => this.SetProperty(ref this.todayLoad, value);
    }

    // "This week › line 15": the section the caret is in and its line, in the list only.
    public string CaretPlace
    {
        get => this.caretPlace;
        set => this.SetProperty(ref this.caretPlace, value);
    }

    public string SelectionText
    {
        get => this.selectionText;
        set => this.SetProperty(ref this.selectionText, value);
    }

    // Raised by a click on the save part; the host saves a sheet that needs it, or shows a saved one in its folder.
    public event EventHandler? SaveStateClicked;

    public void ClickSaveState() => this.SaveStateClicked?.Invoke(this, EventArgs.Empty);

    // One pass over the tasks, made with the side panel's counts; the Today total comes from the view those counts built.
    private void RefreshProgress(int todayMinutes, int todayTasks)
    {
        int total = 0;
        int open = 0;
        int doing = 0;
        int overdue = 0;
        int done = 0;

        // The same filter a click on the count applies, so the number and the list it opens always agree.
        Func<TodoTask, bool> late = TodoViews.CompileQuery(OverdueQuery, this.Now);
        foreach (TodoTask task in this.document.AllTasks())
        {
            total++;
            if (task.IsClosed)
            {
                done += task.IsDone ? 1 : 0;
                continue;
            }

            open++;
            if (task.Char is '-' or '@')
            {
                doing++;
            }

            if (task.Due != null && late(task))
            {
                overdue++;
            }
        }

        CultureInfo culture = CultureInfo.CurrentCulture;
        this.ProgressOpen = total == 0 ? string.Empty : Fmt(ViewStrings.Progress_Open, open.ToString("N0", culture));
        this.ProgressDoing = doing == 0 ? string.Empty : Fmt(ViewStrings.Progress_Doing, doing.ToString("N0", culture));
        this.ProgressOverdue = overdue == 0 ? string.Empty : Fmt(ViewStrings.Progress_Overdue, overdue.ToString("N0", culture));
        this.ProgressDone = total == 0 ? 0 : 100.0 * done / total;
        this.TodayLoad = todayMinutes > 0 ? Fmt(ViewStrings.Today_Load, TodoPlanning.FormatMinutes(todayMinutes))
            : todayTasks > 0 ? Plural.Pick(todayTasks, ViewStrings.Today_Tasks_One, ViewStrings.Today_Tasks_Other)
            : string.Empty;
    }

    // The heading a line sits under, by binary search: the headings are in line order.
    public static TodoHeading? SectionAt(IReadOnlyList<TodoHeading> sections, int line)
    {
        int low = 0;
        int high = sections.Count - 1;
        TodoHeading? found = null;
        while (low <= high)
        {
            int mid = (low + high) / 2;
            if (sections[mid].Line <= line)
            {
                found = sections[mid];
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        return found;
    }
}
