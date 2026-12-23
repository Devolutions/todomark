namespace Devolutions.Todomark.Views;

using System;
using System.ComponentModel;
using Devolutions.Todomark.Views.Resources;
using static Devolutions.Todomark.Views.ViewText;
using global::Avalonia.Controls;
using global::Avalonia.Input;
using global::Avalonia.Interactivity;
using global::Avalonia.Threading;
using global::AvaloniaEdit.Document;

// The status bar's clicks and its last-action message. The parts' text comes from the view model; what is worked out
// here follows a caret line change or the selection toolbar's 250 ms wait, never every keystroke.
public partial class TodoWorkspaceView
{
    // The start of the Undo hint in a status message, in each language the hint is written in (French reads Ctrl+Z too).
    private static readonly string[] UndoHints = ["Ctrl+Z", "Strg+Z"];

    private DispatcherTimer? toastTimer;

    private void OnStatusChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TodoWorkspaceViewModel.IsSaveVisible))
        {
            this.UpdateStatusParts();
        }

        if (e.PropertyName == nameof(TodoWorkspaceViewModel.Status) && this.viewModel is { } model)
        {
            this.ShowToast(model.Status);
        }
    }

    // "Saved" is the save part's job, so it does not take the bar; everything else shows for six seconds.
    private void ShowToast(string message)
    {
        if (string.IsNullOrWhiteSpace(message) || message == TodoWorkspaceViewModel.SavedStatus)
        {
            return;
        }

        // "Moved 3 tasks to Done  ·  Ctrl+Z undoes it": the hint becomes the Undo button.
        int hint = message.IndexOf(UndoHints[0], StringComparison.Ordinal);
        if (hint < 0)
        {
            hint = message.IndexOf(UndoHints[1], StringComparison.Ordinal);
        }

        bool undoable = hint > 0;
        string text = undoable ? message[..hint].TrimEnd(' ', '·') : message;
        this.ToastText.Text = text;
        ToolTip.SetTip(this.ToastText, message);
        this.ToastUndo.IsVisible = undoable && this.Editor.CanUndo;
        this.ToastAction.IsVisible = false;
        this.toastAction = null;

        // The text as the action left it, read once the edit has landed: Undo acts only while nothing was typed since.
        this.toastVersion = null;
        if (undoable)
        {
            Dispatcher.UIThread.Post(() => this.toastVersion = this.Editor.Document.Version, DispatcherPriority.Background);
        }

        this.ToastBar.IsVisible = true;
        this.StatusParts.IsVisible = false;
        this.toastTimer ??= new DispatcherTimer(TimeSpan.FromSeconds(6), DispatcherPriority.Background, (_, _) => this.HideToast());
        this.toastTimer.Stop();
        this.toastTimer.Interval = TimeSpan.FromSeconds(6);
        this.toastTimer.Start();
    }

    private Action? toastAction;

    // A question in the bar with one button, for an offer the person may ignore: it goes with the toast.
    private void ShowOffer(string message, string button, Action action)
    {
        this.ShowToast(message);
        this.ToastAction.Content = button;
        this.ToastAction.IsVisible = true;
        this.toastAction = action;
        this.toastTimer?.Stop();
        this.toastTimer!.Interval = TimeSpan.FromSeconds(10);
        this.toastTimer.Start();
    }

    private void OnToastAction(object? sender, RoutedEventArgs e)
    {
        Action? action = this.toastAction;
        this.HideToast();
        action?.Invoke();
        this.FocusEditor();
    }

    private void HideToast()
    {
        this.toastTimer?.Stop();
        this.ToastBar.IsVisible = false;
        this.StatusParts.IsVisible = true;
    }

    private ITextSourceVersion? toastVersion;

    private void OnToastUndo(object? sender, RoutedEventArgs e)
    {
        this.HideToast();
        ITextSourceVersion? now = this.Editor.Document.Version;
        if (this.toastVersion is { } then && now != null && then.BelongsToSameDocumentAs(now) && then.CompareAge(now) == 0)
        {
            this.Editor.Undo();
        }
        this.FocusEditor();
    }

    private void OnSaveStateClick(object? sender, RoutedEventArgs e) => this.viewModel?.ClickSaveState();

    private void OnProgressOpenClick(object? sender, RoutedEventArgs e) => this.Filter(TodoWorkspaceViewModel.OpenQuery);

    private void OnProgressDoingClick(object? sender, RoutedEventArgs e) => this.Filter(TodoWorkspaceViewModel.DoingQuery);

    private void OnProgressOverdueClick(object? sender, RoutedEventArgs e) => this.Filter(TodoWorkspaceViewModel.OverdueQuery);

    private void Filter(string query)
    {
        if (this.viewModel != null)
        {
            this.viewModel.SearchText = query;
        }
    }

    private void OnTodayLoadClick(object? sender, RoutedEventArgs e)
    {
        if (this.viewModel != null)
        {
            this.viewModel.CurrentView = TodoViews.Today;
        }
    }

    private void OnSelectionPartClick(object? sender, RoutedEventArgs e) =>
        this.ShowBulkStatusMenu(this.SelectionPart, this.SelectedTaskLines, () => { });

    private void OnCaretPlaceClick(object? sender, RoutedEventArgs e) => this.OpenSectionPicker();

    private void OnWrapPartClick(object? sender, RoutedEventArgs e) => TodoAppearance.SetWordWrap(!TodoAppearance.WordWrap);

    private void UpdateWrapPart()
    {
        this.WrapPartText.Text = TodoAppearance.WordWrap ? ViewStrings.Wrap_On : ViewStrings.Wrap_Off;
        this.UpdateStatusParts();
    }

    // A control of the host's, shown right after the save state: the desktop puts its sync badge here. It takes the
    // bar's own button look when it has the class "sb". One control sits in one bar: the host moves it to the sheet in front.
    public Control? StatusBarExtra
    {
        get => this.StatusExtraHost.Content as Control;
        set
        {
            this.StatusExtraHost.Content = value;
            this.UpdateStatusParts();
        }
    }

    // Parts hidden from the right-click menu; each part also hides itself when it has nothing to say.
    private void UpdateStatusParts()
    {
        // The hairline closes the file's group: not drawn when nothing of that group shows (an untouched new sheet has
        // no save state to tell).
        this.StatusDivider.IsVisible = (this.ShownInStatusBar("save") && this.viewModel?.IsSaveVisible == true) || this.StatusExtraHost.Content is Control { IsVisible: true };
        this.PartSave.IsVisible = this.ShownInStatusBar("save");
        this.PartOpen.IsVisible = this.ShownInStatusBar("open");
        this.PartDoing.IsVisible = this.ShownInStatusBar("doing");
        this.PartOverdue.IsVisible = this.ShownInStatusBar("overdue");
        this.PartToday.IsVisible = this.ShownInStatusBar("today");
        this.PartSelection.IsVisible = this.ShownInStatusBar("selection");
        this.PartPlace.IsVisible = this.ShownInStatusBar("place");
        this.PartWrap.IsVisible = this.ShownInStatusBar("wrap");
        this.PartShortcuts.IsVisible = this.ShownInStatusBar("shortcuts");
    }

    // Right-click on the bar: a tick for each part, shared by every sheet and remembered by the host.
    private void OnStatusBarContext(object? sender, ContextRequestedEventArgs e)
    {
        e.Handled = true;
        ContextMenu menu = new();
        foreach ((string key, string name) in TodoAppearance.StatusParts)
        {
            MenuItem item = new() { Header = name, ToggleType = MenuItemToggleType.CheckBox, IsChecked = TodoAppearance.IsStatusPartShown(key) };
            item.Click += (_, _) => TodoAppearance.SetStatusPartShown(key, !TodoAppearance.IsStatusPartShown(key));
            menu.Items.Add(item);
        }

        menu.Items.Add(new Separator());
        MenuItem all = new() { Header = ViewStrings.StatusBar_ShowAll, IsEnabled = Array.Exists(TodoAppearance.StatusParts, p => !TodoAppearance.IsStatusPartShown(p.Key)) };
        all.Click += (_, _) => TodoAppearance.ShowAllStatusParts();
        menu.Items.Add(all);
        menu.Open(this.StatusBarRoot);
    }

    // "This week › line 15": the heading by binary search, so a sheet of thousands of lines costs nothing more.
    private void UpdateCaretPlace(int index)
    {
        if (this.viewModel is not { } model)
        {
            return;
        }

        if (!model.IsListView)
        {
            model.CaretPlace = string.Empty;
            return;
        }

        // On a line that holds something ignored, the bar says why instead of where the caret is.
        if (IgnoredNote(model.Document, index) is { } note)
        {
            model.CaretPlace = note;
            return;
        }

        TodoHeading? heading = TodoWorkspaceViewModel.SectionAt(model.Document.Sections, index);
        string line = Fmt(ViewStrings.Place_Line, (index + 1).ToString("N0", System.Globalization.CultureInfo.CurrentCulture));
        model.CaretPlace = heading == null ? line : heading.Name.Trim() + "  ›  " + line;
    }

    private static string? IgnoredNote(TodoDocument doc, int index)
    {
        if (index < 0 || index >= doc.LineInfo.Count)
        {
            return null;
        }

        if (doc.LineInfo[index] is { Kind: TodoLineKind.Task, Task: { } task })
        {
            return TodoConflicts.IgnoredMarkers(task) is [var first, ..] ? ViewStrings.Ignored(first.Kind) : null;
        }

        return doc.LineInfo[index].Kind == TodoLineKind.Header && TodoConflicts.IgnoredHeaderLines(doc).TryGetValue(index, out string? kind)
            ? ViewStrings.Ignored(kind, TodoConflicts.SectionName(doc.Lines[index]))
            : null;
    }

    // Several tasks selected: their count, and how many are in progress; nothing for a selection inside one line.
    private void UpdateSelectionCount()
    {
        if (this.viewModel is not { } model)
        {
            return;
        }

        if (!model.IsListView || this.SelectionSpan() is not { } span || span.EndLine <= span.Line)
        {
            model.SelectionText = string.Empty;
            return;
        }

        TodoDocument doc = model.Document;
        int tasks = 0;
        int doing = 0;
        for (int i = span.Line; i <= span.EndLine && i < doc.LineInfo.Count; i++)
        {
            if (doc.LineInfo[i] is { Kind: TodoLineKind.Task, Task: { } task })
            {
                tasks++;
                doing += task.Char is '-' or '@' ? 1 : 0;
            }
        }

        model.SelectionText = tasks < 2 ? string.Empty : Plural.Pick(tasks, ViewStrings.Selected_One, ViewStrings.Selected_Other) + (doing > 0 ? " · " + Fmt(ViewStrings.Progress_Doing, doing) : string.Empty);
    }
}
