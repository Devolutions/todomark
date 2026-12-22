namespace Devolutions.Todomark.Mobile;

using System;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Devolutions.Todomark.Mobile.Resources;
using Devolutions.Todomark.Views;

// Typing in List 2.0: the sheet as one page to type on, the desktop's editor in the phone's font. A capsule of keys floats
// over the keyboard; the line's date, priority and colour are in a panel that takes the keyboard's place, and only when
// asked for.
public sealed partial class MainView
{
    private readonly Border notesBar = new() { IsVisible = false };

    private readonly Border notesPanel = new() { IsVisible = false, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 6, 16, 20) };

    // The sheet last shown here, its caret already brought into view.
    private MobileSheet? notesSheet;

    // The day picker is open in the panel.
    private bool notesPicking;

    private bool NotesShown => this.screen == Screen.Notes && this.sheet != null;

    private bool NotesTyping => this.NotesShown && this.sheet!.View.TextEditor.TextArea.IsKeyboardFocusWithin;

    // The list sheets open in: the one of the two last picked in the bar of screens.
    private Screen ListScreen => this.settings.NotesList ? Screen.Notes : Screen.List;

    private void UseList(Screen picked)
    {
        if (picked is Screen.List or Screen.Notes && this.settings.NotesList != (picked == Screen.Notes))
        {
            this.settings.NotesList = picked == Screen.Notes;
            this.settings.Save();
        }
    }

    // A sheet shown here for the first time starts where its caret was left.
    private void ShowNotesCaret()
    {
        if (this.NotesShown && this.sheet is { } open && this.notesSheet != open)
        {
            this.notesSheet = open;
            Dispatcher.UIThread.Post(() => open.View.TextEditor.TextArea.Caret.BringCaretToView(), DispatcherPriority.Loaded);
        }
    }

    private void UpdateNotes()
    {
        if (this.NotesTyping || !this.NotesShown)
        {
            this.notesPanel.IsVisible = false;
        }

        this.UpdateNotesKeys();
        this.UpdateFloating();
    }

    private void BuildNotesBars()
    {
        StackPanel keys = new() { Orientation = Orientation.Horizontal };
        void Key(string icon, string tip, Action<TodoWorkspaceView> click, string brush = "text-300")
        {
            Button key = MobileUi.IconButton(icon, tip, () =>
            {
                if (this.sheet is { } open)
                {
                    click(open.View);
                }
            });
            // The text keeps the focus, so the keyboard stays.
            key.Focusable = false;
            ((TodoIcon)key.Content!).Res(TodoIcon.ForegroundProperty, brush);
            keys.Children.Add(key);
        }

        Key("settings", AppStrings.Notes_Properties, _ => this.OpenNotesPanel(), "text-brand");
        Key("checkbox", AppStrings.Notes_Task, static v => v.ToggleNotesTask());
        Key("sections", AppStrings.Notes_Heading, static v => v.ToggleNotesHeading());
        Key("note", AppStrings.Notes_Under, static v => v.WriteUnderNotesTask());
        Key("outdent", AppStrings.Notes_Outdent, static v => v.IndentNotes(outdent: true));
        Key("indent", AppStrings.Notes_Indent, static v => v.IndentNotes(outdent: false));
        Key("undo", AppStrings.Toast_Undo, static v => v.UndoLast());
        Key("paste", AppStrings.Notes_Paste, static v => v.PasteNotes());

        // Last, past the edge on most phones: the caret by one character, held to keep going, and to the end of the line.
        void Arrow(string icon, string tip, Action<TodoWorkspaceView> move)
        {
            RepeatButton key = new()
            {
                Classes = { "ghost" },
                Content = MobileUi.Icon(icon, 22, "text-300"),
                Focusable = false,
                Delay = 400,
                Interval = 70,
                Width = 44,
                Height = 44,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(22),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            Avalonia.Automation.AutomationProperties.SetName(key, tip);
            ToolTip.SetTip(key, tip);
            key.Click += (_, _) =>
            {
                if (this.sheet is { } open)
                {
                    move(open.View);
                }
            };
            keys.Children.Add(key);
        }

        Arrow("arrowleft", AppStrings.Keys_Left, static v => v.MoveNotesCaret(-1));
        Arrow("arrow", AppStrings.Keys_Right, static v => v.MoveNotesCaret(1));
        Arrow("lineend", AppStrings.Keys_LineEnd, static v => v.MoveNotesCaretToEnd());

        // With text selected, what can be done with it takes their place.
        void Clip(string label, string icon, Action<TodoWorkspaceView> click)
        {
            Button chip = MobileUi.Chip(label, false, () =>
            {
                if (this.sheet is { } open)
                {
                    click(open.View);
                }
            }, icon);
            chip.Focusable = false;
            this.notesClip.Children.Add(chip);
        }

        Clip(AppStrings.Notes_Cut, "cut", static v => v.CutNotes());
        Clip(AppStrings.Notes_Copy, "copy", static v => v.CopyNotes());
        Clip(AppStrings.Notes_Paste, "paste", static v => v.PasteNotes());
        Clip(AppStrings.Notes_SelectAll, "file", static v => v.SelectAllNotes());
        this.notesKeys = MobileUi.ChipRow(keys);
        this.notesClipRow = MobileUi.ChipRow(this.notesClip);
        this.notesClipRow.IsVisible = false;

        // The keys scroll under the capsule's round ends.
        Border keysRow = new() { Child = new Panel { Children = { this.notesKeys, this.notesClipRow } }, Height = 44, Margin = new Thickness(4), CornerRadius = new CornerRadius(22), ClipToBounds = true };
        Border capsule = MobileUi.Floating(keysRow, 26);
        capsule.Margin = new Thickness(12, 6, 12, 8);
        this.notesBar.Child = capsule;
        this.notesPanel.Res(Border.BackgroundProperty, "fill-200");
        this.notesPanel.Res(Border.BorderBrushProperty, "border-200");
    }

    private readonly StackPanel notesClip = new() { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center };

    private Control? notesKeys;

    private Control? notesClipRow;

    private void UpdateNotesKeys()
    {
        bool selected = this.sheet?.View.HasNotesSelection == true;
        if (this.notesKeys != null && this.notesClipRow != null && this.notesClipRow.IsVisible != selected)
        {
            this.notesClipRow.IsVisible = selected;
            this.notesKeys.IsVisible = !selected;
        }
    }

    // ---------- leaving and coming back ----------

    // Typing goes on when the app comes back; a page that was only read stays so.
    private bool notesResume;

    private DateTime notesClosed;

    private void RememberNotesPlace()
    {
        this.sheet?.View.FinishNotesLine();
        if (this.notesSheet == this.sheet && this.CurrentLocal() is { } local)
        {
            this.settings.NotesPlaces[local] = this.sheet!.View.NotesCaret;
        }
    }

    // The app leaves the screen. The system may put the keyboard away just before it says so.
    public void LeaveNotes()
    {
        this.notesResume = this.NotesTyping || (this.NotesShown && DateTime.UtcNow - this.notesClosed < TimeSpan.FromSeconds(1));
        this.settings.NotesOpen = this.screen == Screen.Notes;
        this.RememberNotesPlace();
        this.settings.Save();
    }

    public void ResumeNotes()
    {
        if (!this.notesResume || TopLevel.GetTopLevel(this) == null)
        {
            return;
        }

        this.notesResume = false;
        this.notesTypingEnded = default;
        int tries = 0;
        DispatcherTimer.Run(
            () =>
            {
                // Asked again until it shows: a window just opened may not be given the keyboard yet.
                if (this.keyboardOpen || !this.NotesShown || this.sheetLayer.IsVisible || this.overlay.IsVisible || this.searchOpen || this.notesPanel.IsVisible)
                {
                    return false;
                }

                this.sheet!.View.StartNotesTyping();
                return ++tries < 8;
            },
            TimeSpan.FromMilliseconds(150));
    }

    // ---------- the line's properties ----------

    private void OpenNotesPanel()
    {
        if (this.sheet is not { } open)
        {
            return;
        }

        this.notesPicking = false;
        open.View.FinishNotesLine();
        this.FillNotesPanel();

        // The keyboard goes and the panel takes its place; the caret stays on its line, above.
        this.EndNotesTyping();
        this.notesPanel.IsVisible = true;
        this.UpdateFloating();
        Dispatcher.UIThread.Post(() => open.View.TextEditor.TextArea.Caret.BringCaretToView(), DispatcherPriority.Background);
    }

    // Back to typing, where the caret was.
    private void CloseNotesPanel(bool type)
    {
        this.notesPanel.IsVisible = false;
        if (type)
        {
            // Asked for, so not taken for the focus that comes back by itself after the round check.
            this.notesTypingEnded = default;
            this.sheet?.View.StartNotesTyping();
        }

        this.UpdateNotes();
    }

    // The line the panel was filled for, as written.
    private string notesPanelLine = string.Empty;

    private string NotesLineText()
    {
        AvaloniaEdit.Document.TextDocument text = this.sheet!.View.TextEditor.Document;
        return text.GetText(text.GetLineByNumber(this.sheet.View.NotesLine + 1));
    }

    // A sync may rewrite the lines around the caret: the panel never changes another line than the one it names.
    private bool NotesPanelIsCurrent()
    {
        if (this.sheet != null && this.NotesLineText() == this.notesPanelLine)
        {
            return true;
        }

        this.CloseNotesPanel(type: false);
        return false;
    }

    private void FillNotesPanel()
    {
        if (this.sheet is not { } open || open.View.NotesLineInfo is not { } info)
        {
            return;
        }

        this.notesPanelLine = this.NotesLineText();
        TodoWorkspaceView view = open.View;
        TodoTask? task = info is { Kind: TodoLineKind.Task } ? info.Task : null;
        StackPanel body = new();

        string words = task != null ? TaskRowText.Title(task) : info.Heading?.Name ?? view.TextEditor.Document.GetText(view.TextEditor.Document.GetLineByNumber(view.NotesLine + 1)).Trim();
        Grid head = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinHeight = 44 };
        TextBlock name = MobileUi.Text(words, 15, "text-300", FontWeight.Medium);
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        head.Children.Add(name);
        Button back = MobileUi.Chip(AppStrings.Acc_Done, true, () => this.CloseNotesPanel(type: true));
        back.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(back, 1);
        head.Children.Add(back);
        body.Children.Add(head);

        void Then(Action change)
        {
            if (this.NotesPanelIsCurrent())
            {
                change();
                this.FillNotesPanel();
            }
        }

        if (task != null)
        {
            this.FillNotesTask(body, view, task, Then);
        }
        else if (info.Kind == TodoLineKind.Heading)
        {
            string? own = view.NotesHeadingColor;
            body.Children.Add(ColorRow(c => c == own, c => Then(() => view.SetNotesHeadingColor(c == own ? null : c))));
        }
        else
        {
            // Free text has no properties, and stays free text unless asked.
            StackPanel make = new() { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 8, 0, 8) };
            make.Children.Add(MobileUi.Chip(AppStrings.Notes_MakeTask, false, () => Then(view.ToggleNotesTask), "checkbox"));
            make.Children.Add(MobileUi.Chip(AppStrings.Notes_MakeHeading, false, () => Then(view.ToggleNotesHeading), "sections"));
            body.Children.Add(make);
        }

        this.notesPanel.Child = new ScrollViewer { Content = body, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, MaxHeight = Math.Max(220, this.Bounds.Height * 0.55) };
    }

    private void FillNotesTask(StackPanel body, TodoWorkspaceView view, TodoTask task, Action<Action> then)
    {
        DateTime? due = MobileTaskList.DueDate(task);
        StackPanel dates = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach ((string label, int days) in new[] { (AppStrings.Date_Today, 0), (AppStrings.Date_Tomorrow, 1), (AppStrings.Date_NextWeek, 7) })
        {
            bool on = due == DateTime.Today.AddDays(days);
            // Tapped again, the date goes.
            dates.Children.Add(MobileUi.Chip(label, on, () => then(() => view.EditNotesTask(t => on ? WithoutDue(t) : TodoEdits.SetDue(t.TrimEnd(), Day(days))))));
        }

        bool other = due is { } d && d != DateTime.Today && d != DateTime.Today.AddDays(1) && d != DateTime.Today.AddDays(7);
        dates.Children.Add(MobileUi.Chip(other ? MobileTaskList.DueText(due!.Value) : AppStrings.Date_Pick, other || this.notesPicking, () => then(() => this.notesPicking = !this.notesPicking), "planned"));
        if (task.Due != null)
        {
            dates.Children.Add(MobileUi.Chip(AppStrings.Date_Clear, false, () => then(() => view.EditNotesTask(WithoutDue))));
        }

        body.Children.Add(MobileUi.SectionLabel(AppStrings.Details_Due));
        body.Children.Add(MobileUi.ChipRow(dates));
        if (this.notesPicking)
        {
            Avalonia.Controls.Calendar calendar = new() { SelectionMode = CalendarSelectionMode.SingleDate, DisplayDate = due ?? DateTime.Today, SelectedDate = due, IsTodayHighlighted = true, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
            calendar.SelectedDatesChanged += (_, _) =>
            {
                if (calendar.SelectedDate is { } picked && picked != due)
                {
                    // Posted: the calendar is still handling the tap, and is about to be taken away.
                    Dispatcher.UIThread.Post(() => then(() =>
                    {
                        this.notesPicking = false;
                        view.EditNotesTask(t => TodoEdits.SetDue(t.TrimEnd(), picked.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
                    }));
                }
            };
            body.Children.Add(calendar);
        }

        StackPanel priorities = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach ((string label, int level) in new[] { (AppStrings.Priority_Low, 1), (AppStrings.Priority_Medium, 2), (AppStrings.Priority_High, 3) })
        {
            bool on = task.Priority == level;
            priorities.Children.Add(MobileUi.Chip(label, on, () => then(() => view.EditNotesTask(t => TodoEdits.SetPriority(t, on ? 0 : level).TrimEnd())), "important"));
        }

        body.Children.Add(MobileUi.SectionLabel(AppStrings.Details_Priority));
        body.Children.Add(MobileUi.ChipRow(priorities));
        body.Children.Add(ColorRow(
            c => TodoTaskStyle.HasColor(task, c),
            c => then(() => view.EditNotesTask(t => TodoTaskStyle.HasColor(task, c) ? TodoTaskStyle.RemoveColor(t, c).TrimEnd() : TodoTaskStyle.AddColor(t.TrimEnd(), c)))));

        // Status, notes, section, delete: the details every other screen opens.
        Button more = MobileUi.ListRow("info", AppStrings.Notes_AllDetails, null, () =>
        {
            this.CloseNotesPanel(type: false);
            this.ShowDetails(task);
        }, "text-brand");
        more.Margin = new Thickness(0, 10, 0, 0);
        body.Children.Add(more);
    }

    private static string WithoutDue(string text) => TodoEdits.RemoveMarkers(text, static m => m.Type == TodoMarkerType.Due || (m.Type == TodoMarkerType.Tag && string.Equals(m.Name, "due", StringComparison.OrdinalIgnoreCase))).TrimEnd();

    // The six colours of the format, as dots; a ring marks the ones on the line, and a tap puts one on or takes it off.
    private static Control ColorRow(Func<string, bool> on, Action<string> pick)
    {
        StackPanel dots = new() { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(-8, 0, 0, 0) };
        foreach (string color in TodoTaskStyle.Colors)
        {
            bool lit = on(color);
            Border ring = new() { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(lit ? 2 : 0), Child = new Ellipse { Width = 24, Height = 24, Fill = TodoRowViewModel.BrushOf(color) } };
            ring.Res(Border.BorderBrushProperty, "text-400");
            Button dot = MobileUi.IconButton("dot", TodoWorkspaceView.ColorName(color), () => pick(color));
            dot.Content = ring;
            dots.Children.Add(dot);
        }

        return new StackPanel { Children = { MobileUi.SectionLabel(AppStrings.Notes_Color), dots } };
    }
}
