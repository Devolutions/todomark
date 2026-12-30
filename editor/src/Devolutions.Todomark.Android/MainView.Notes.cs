namespace Devolutions.Todomark.Mobile;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Devolutions.Todomark.Mobile.Resources;
using Devolutions.Todomark.Views;

// The list is text first: a page to read and type on, as a notepad is, not a to-do app's rows. What is added here (keys,
// the properties, the statuses) writes the same plain text one could type, and never stands between a tap and the caret.
// Typing in the list: the sheet as one page to type on, the desktop's editor in the phone's font. A capsule of keys floats
// over the keyboard; the line's status, date, priority and colour are in a panel that takes the keyboard's place, and the first
// key, in a colour of its own, goes from one to the other.
public sealed partial class MainView
{
    private readonly Border notesBar = new() { IsVisible = false };

    private readonly Border notesPanel = new() { IsVisible = false, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 6, 16, 20) };

    // The sheet last shown here, its caret already brought into view.
    private MobileSheet? notesSheet;

    // The day picker is open in the panel.
    private bool notesPicking;

    private bool NotesShown => this.screen == Screen.List && this.sheet != null;

    private bool NotesTyping => this.NotesShown && this.sheet!.View.TextEditor.TextArea.IsKeyboardFocusWithin;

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
        Button Key(string icon, string tip, Action<TodoWorkspaceView> click)
        {
            Button key = MobileUi.IconButton(icon, tip, () =>
            {
                if (this.sheet is { } open)
                {
                    click(open.View);
                    this.RefillNotesPanel();
                    this.UpdateNotesKeys();
                }
            });
            // The text keeps the focus, so the keyboard stays.
            key.Focusable = false;
            keys.Children.Add(key);
            return key;
        }

        // Held to keep going: the caret's arrows, and the keys that move a line.
        RepeatButton Repeat(string icon, string tip, Action<TodoWorkspaceView> move)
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
                    this.RefillNotesPanel();
                    this.UpdateNotesKeys();
                }
            };
            keys.Children.Add(key);
            return key;
        }

        // Always in this order, the most used first: a key is where the thumb left it. One that has nothing to do on the
        // caret's line is dimmed, never taken away.
        Key("checkbox", AppStrings.Notes_Task, static v => v.ToggleNotesTask());
        Key("sections", AppStrings.Notes_Heading, static v => v.ToggleNotesHeading());
        // Typed with the names the sheet already has: they take the keys' place while the mark is being written.
        Button Mark(string icon, string tip, char mark) => Key(icon, tip, v =>
        {
            v.StartNotesMark(mark);
            if (this.notesPanel.IsVisible)
            {
                this.CloseNotesPanel(type: true);
            }
        });
        this.notesTaskKeys.Add(Mark("tag", AppStrings.Notes_Tag, '@'));
        this.notesTaskKeys.Add(Mark("person", AppStrings.Notes_Person, '#'));

        // Held, it redoes. The finger's release after a hold is not a tap.
        bool undoHeld = false;
        Button undo = Key("undo", AppStrings.Notes_UndoRedo, v =>
        {
            if (!undoHeld)
            {
                v.UndoLast();
            }

            undoHeld = false;
        });
        undo.ContextRequested += (_, e) =>
        {
            undoHeld = true;
            this.sheet?.View.RedoLast();
            e.Handled = true;
        };
        undo.PointerPressed += (_, _) => undoHeld = false;
        Key("outdent", AppStrings.Notes_Outdent, static v => v.IndentNotes(outdent: true));
        Key("indent", AppStrings.Notes_Indent, static v => v.IndentNotes(outdent: false));
        this.notesNoteKey = Key("note", AppStrings.Notes_Under, static v => v.WriteUnderNotesTask());
        this.notesMoveKeys.Add(Repeat("moveup", AppStrings.Notes_MoveUp, static v => v.MoveNotesLine(up: true)));
        this.notesMoveKeys.Add(Repeat("movedown", AppStrings.Notes_MoveDown, static v => v.MoveNotesLine(up: false)));
        this.notesCamera = Key("camera", AppStrings.Capture_Photo, async _ => await this.PhotoInNotes());
        Key("paste", AppStrings.Notes_Paste, static v => v.PasteNotes());

        // Last: the caret by one character, held to keep going, and to the end of the line.
        Repeat("arrowleft", AppStrings.Keys_Left, static v => v.MoveNotesCaret(-1));
        Repeat("arrow", AppStrings.Keys_Right, static v => v.MoveNotesCaret(1));
        Repeat("lineend", AppStrings.Keys_LineEnd, static v => v.MoveNotesCaretToEnd());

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
        this.notesNamesRow = MobileUi.ChipRow(this.notesNames);
        this.notesNamesRow.IsVisible = false;

        // The keys scroll under the capsule's round ends.
        // First and apart from them, never scrolled away: the key between the keyboard and the line's properties. The
        // others change the line; this one changes what is under the bar.
        this.notesSwitch = MobileUi.IconButton("settings", AppStrings.Notes_Properties, this.SwitchNotesPanel);
        this.notesSwitch.Focusable = false;
        this.UpdateNotesSwitch();
        Border divider = new() { Width = 1, Height = 24, Margin = new Thickness(4, 0), VerticalAlignment = VerticalAlignment.Center };
        divider.Res(Border.BackgroundProperty, "border-200");
        Panel scrolled = new() { Children = { this.notesKeys, this.notesClipRow, this.notesNamesRow } };
        Grid.SetColumn(divider, 1);
        Grid.SetColumn(scrolled, 2);
        Grid row = new() { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*"), Children = { this.notesSwitch, divider, scrolled } };
        Border keysRow = new() { Child = row, Height = 44, Margin = new Thickness(4), CornerRadius = new CornerRadius(22), ClipToBounds = true };
        Border capsule = MobileUi.Floating(keysRow, 26);
        capsule.Margin = new Thickness(12, 6, 12, 8);
        this.notesBar.Child = capsule;
        this.notesPanel.Res(Border.BackgroundProperty, "fill-200");
        this.notesPanel.Res(Border.BorderBrushProperty, "border-200");
    }

    private readonly StackPanel notesClip = new() { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center };

    private Control? notesKeys;

    private Control? notesClipRow;

    // The tags or people to pick from, while one is being typed.
    private readonly StackPanel notesNames = new() { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };

    private ScrollViewer? notesNamesRow;

    private Button? notesCamera;

    // Tags and people are a task's.
    private readonly List<Button> notesTaskKeys = [];

    private readonly List<Button> notesMoveKeys = [];

    private Button? notesNoteKey;

    private static void Dim(Button? key, bool usable)
    {
        if (key != null)
        {
            // Not disabled: that look is a grey disc, heavier than the key it mutes.
            key.IsHitTestVisible = usable;
            key.Opacity = usable ? 1 : 0.3;
        }
    }

    private void ShowNotesNames(IReadOnlyList<string> names)
    {
        this.notesNames.Children.Clear();
        if (names.Count > 0)
        {
            Button close = MobileUi.IconButton("close", AppStrings.Notes_Keys, () =>
            {
                this.sheet?.View.DropNotesMark();
                this.ShowNotesNames([]);
            }, 18);
            close.Focusable = false;
            this.notesNames.Children.Add(close);
        }

        foreach (string name in names)
        {
            Button chip = MobileUi.Chip(name, false, () => this.sheet?.View.PickNotesSuggestion(name));
            chip.Focusable = false;
            this.notesNames.Children.Add(chip);
        }

        if (this.notesNamesRow != null)
        {
            this.notesNamesRow.Offset = default;
        }

        this.UpdateNotesKeys();
    }

    // A photo on the line being typed: kept beside the sheet, its link where the caret is.
    private async Task PhotoInNotes()
    {
        if (this.sheet is not { Store: { } store } open || await this.PhotoOrNull() is not { } photo || this.sheet != open)
        {
            return;
        }

        try
        {
            open.View.InsertNotesLink(SavePhoto(open.ViewModel.Document, store.Path, photo).Link);
            this.sync.Edited();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException || MobilePlatform.IsError(ex))
        {
            this.ShowToast(SaveProblem(ex), undo: false);
        }
    }

    // A box held: its statuses, in a sheet from the bottom, with no need to open the properties.
    private void OnNotesBoxHeld(int index)
    {
        if (this.sheet is not { } open || index >= open.View.TextEditor.Document.LineCount)
        {
            return;
        }

        // Ending the typing may take an empty line away above this one: the line is followed, not its number.
        AvaloniaEdit.Document.TextDocument text = open.View.TextEditor.Document;
        AvaloniaEdit.Document.TextAnchor held = text.CreateAnchor(text.GetLineByNumber(index + 1).Offset);
        if (this.NotesTyping)
        {
            this.EndNotesTyping();
        }

        this.CloseNotesPanel(type: false);
        if (held.IsDeleted || open.View.NotesTaskAt(held.Line - 1) is not { } task)
        {
            return;
        }

        index = held.Line - 1;
        string line = open.ViewModel.Document.Lines[index];
        StackPanel body = new();
        body.Children.Add(MobileUi.Text(TaskRowText.Title(task), 17, "text-400", FontWeight.SemiBold));
        body.Children.Add(MobileUi.SectionLabel(AppStrings.Details_Status));
        WrapPanel statuses = new();
        foreach (Button chip in StatusChips(open.ViewModel.Document, task, c =>
        {
            this.CloseSheet();
            // A sync may have changed the lines since: never another task's status.
            if (c != task.Char && this.sheet == open && index < open.ViewModel.Document.Lines.Count && open.ViewModel.Document.Lines[index] == line)
            {
                open.View.SetNotesStatus(index, c);
                this.ToastStatus(open, task, c);
            }
        }))
        {
            chip.Margin = new Thickness(0, 0, 8, 8);
            statuses.Children.Add(chip);
        }

        body.Children.Add(statuses);
        this.ShowSheet(body);
    }

    // The task may have left for the Done section: its name, and a way back.
    private void ToastStatus(MobileSheet open, TodoTask task, char status)
    {
        string name = open.ViewModel.Document.Statuses.FirstOrDefault(s => s.Char == status)?.Name ?? status.ToString();
        this.ShowToast(char.ToUpper(name[0], CultureInfo.CurrentCulture) + name[1..] + ": " + TaskRowText.Title(task), () => open.View.UndoLast());
    }

    private static IEnumerable<Button> StatusChips(TodoDocument doc, TodoTask task, Action<char> pick) =>
        doc.Statuses.Where(static s => !s.Unknown).Select(s => MobileUi.Chip(s.Name, s.Char == task.Char, () => pick(s.Char)));

    // Between the keyboard and the line's properties: it shows the one it goes to.
    private Button? notesSwitch;

    private void SwitchNotesPanel()
    {
        if (this.notesPanel.IsVisible)
        {
            this.CloseNotesPanel(type: true);
        }
        else
        {
            this.OpenNotesPanel();
        }
    }

    private void UpdateNotesSwitch()
    {
        if (this.notesSwitch?.Content is not TodoIcon icon)
        {
            return;
        }

        bool panel = this.notesPanel.IsVisible;
        string tip = panel ? AppStrings.Notes_Keyboard : AppStrings.Notes_Properties;
        icon.Kind = panel ? "keyboard" : "settings";
        if (panel)
        {
            icon.Res(TodoIcon.ForegroundProperty, "fill-100");
            this.notesSwitch.Res(Button.BackgroundProperty, "accent-purple-500");
        }
        else
        {
            icon.Res(TodoIcon.ForegroundProperty, "accent-purple-500");
            this.notesSwitch.Res(Button.BackgroundProperty, NoFill);
        }

        Avalonia.Automation.AutomationProperties.SetName(this.notesSwitch, tip);
        ToolTip.SetTip(this.notesSwitch, tip);
    }

    // The keys work with the panel open too: it then shows the line as they left it, or the line they went to.
    private void RefillNotesPanel()
    {
        if (this.notesPanel.IsVisible)
        {
            this.FillNotesPanel();
        }
    }

    private void UpdateNotesKeys()
    {
        if (this.notesKeys == null || this.notesClipRow == null || this.notesNamesRow == null || this.notesCamera == null)
        {
            return;
        }

        bool selected = this.sheet?.View.HasNotesSelection == true;
        bool names = !selected && this.notesNames.Children.Count > 0 && !this.notesPanel.IsVisible;
        this.notesClipRow.IsVisible = selected;
        this.notesNamesRow.IsVisible = names;
        this.notesKeys.IsVisible = !selected && !names;
        // Photos are kept beside the sheet, which a file opened from another app has no room for.
        this.notesCamera.IsVisible = this.sheet?.Store != null;
        if (this.NotesShown && this.sheet!.View.NotesLineInfo is { } info)
        {
            bool blank = this.NotesLineText().Trim().Length == 0;
            this.notesTaskKeys.ForEach(k => Dim(k, info.Kind == TodoLineKind.Task));
            Dim(this.notesNoteKey, info.Kind != TodoLineKind.Heading);
            this.notesMoveKeys.ForEach(k => Dim(k, !blank));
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
        this.settings.NotesOpen = this.screen == Screen.List;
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
        this.UpdateNotesKeys();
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
        // Back to reading; the key in the bar goes back to typing.
        Button back = MobileUi.Chip(AppStrings.Acc_Done, true, () => this.CloseNotesPanel(type: false));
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
        StackPanel statuses = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
        statuses.Children.AddRange(StatusChips(this.sheet!.ViewModel.Document, task, c =>
        {
            // The status it already has: nothing to change, and nothing for Undo to take back.
            if (c == task.Char || !this.NotesPanelIsCurrent())
            {
                return;
            }

            if (view.SetNotesStatus(view.NotesLine, c))
            {
                this.FillNotesPanel();
            }
            else
            {
                // It went to Done, as the sheet asks: the panel does not stay on the line that took its place.
                this.CloseNotesPanel(type: false);
                this.ToastStatus(this.sheet!, task, c);
            }
        }));
        body.Children.Add(MobileUi.SectionLabel(AppStrings.Details_Status));
        body.Children.Add(MobileUi.ChipRow(statuses));

        DateTime? due = MobileTasks.DueDate(task);
        StackPanel dates = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach ((string label, int days) in new[] { (AppStrings.Date_Today, 0), (AppStrings.Date_Tomorrow, 1), (AppStrings.Date_NextWeek, 7) })
        {
            bool on = due == DateTime.Today.AddDays(days);
            // Tapped again, the date goes.
            dates.Children.Add(MobileUi.Chip(label, on, () => then(() => view.EditNotesTask(t => on ? WithoutDue(t) : TodoEdits.SetDue(t.TrimEnd(), Day(days))))));
        }

        bool other = due is { } d && d != DateTime.Today && d != DateTime.Today.AddDays(1) && d != DateTime.Today.AddDays(7);
        dates.Children.Add(MobileUi.Chip(other ? MobileTasks.DueText(due!.Value) : AppStrings.Date_Pick, other || this.notesPicking, () => then(() => this.notesPicking = !this.notesPicking), "planned"));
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

        // Notes, section, delete: the task's details.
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
