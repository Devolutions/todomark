namespace Devolutions.Todomark.Mobile;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Devolutions.Todomark.Mobile.Resources;
using Devolutions.Todomark.Views;

// The phone layout: the sheet's name at the top with search and More, the capture line fixed under it on List and
// Board, the screen in the middle, and at the bottom a bar with Home, List, List 2.0, Board and Search. The keyboard covers that
// bar; typing in the list shows a bar of keys in its place; a change says so in a toast that can undo it.
public sealed partial class MainView
{
    private enum Screen
    {
        Home,
        List,

        // List 2.0, a trial: the sheet as the desktop shows it, one text to tap into and type anywhere.
        Notes,
        Board,
        Search,
        Text,
        Calendar,
    }

    private Screen screen = Screen.Home;

    // The soft keyboard is up: the bar at the bottom goes under it.
    private bool keyboardOpen;

    private readonly MobileTaskList list = new();

    private readonly Dictionary<Screen, Button> tabs = [];

    private readonly Button titleButton = new() { Classes = { "ghost" }, Padding = new Thickness(4, 2), HorizontalAlignment = HorizontalAlignment.Left };

    private readonly TodoIcon titleChevron = MobileUi.Icon("chevron", 18, "text-200");

    private readonly TextBlock syncLine = new() { FontSize = 12.5, Margin = new Thickness(6, 0, 0, 0), IsVisible = false };

    private Button? backButton;

    private Button? doneButton;

    private Grid? floatingBar;

    private Border? accessory;

    private Border? notesKeys;

    // List 2.0's sections, as pills under the title: a tap brings that section's heading to the top of the text.
    private readonly StackPanel notesChips = new() { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(16, 2, 16, 8) };

    private ScrollViewer? notesChipRow;

    private string notesChipNames = "\u0001";

    // The pill last tapped, lit until another is: null is "All", where a sheet starts.
    private string? notesSection;

    private readonly Border toast = new() { IsVisible = false, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Stretch };

    private readonly TextBlock toastText = new() { Foreground = Brushes.White, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };

    private readonly Button toastUndo = new();

    private readonly DispatcherTimer toastTimer = new() { Interval = TimeSpan.FromSeconds(5) };

    private readonly Panel sheetLayer = new() { IsVisible = false };

    private void BuildTitle()
    {
        this.title.FontSize = MobileUi.IsApple ? 34 : 24;
        this.title.FontWeight = MobileUi.IsApple ? FontWeight.Bold : FontWeight.Normal;
        this.title.LetterSpacing = 0;
        this.title.Res(TextBlock.ForegroundProperty, "text-400");
        this.titleChevron.Margin = new Thickness(6, 4, 0, 0);
        this.titleButton.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { this.title, this.titleChevron } };
        this.titleButton.Click += (_, _) => this.ShowTitleSheet();
        ToolTip.SetTip(this.titleButton, AppStrings.Filter_Title);
        this.backButton = MobileUi.IconButton("back", AppStrings.Title_BackToList, () => this.SetScreen(Screen.List), 24);
        this.backButton.IsVisible = false;
    }

    private Control BuildAppBar()
    {
        this.BuildTitle();
        StackPanel left = new() { VerticalAlignment = VerticalAlignment.Center, Children = { this.titleButton, this.syncLine } };
        Grid bar = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(MobileUi.IsApple ? 14 : 10, 6, 10, 6) };
        bar.Children.Add(this.backButton!);
        Grid.SetColumn(left, 1);
        bar.Children.Add(left);
        Grid.SetColumn(this.searchBox, 1);
        bar.Children.Add(this.searchBox);

        // Search and More: in a glass capsule on iOS, plain icons on Android. Home has More alone.
        ((TodoIcon)this.menuButton.Content!).Kind = MobileUi.IsApple ? "more" : "morev";
        this.menuButton.Padding = new Thickness(11);
        this.searchButton.Padding = new Thickness(11);
        // List 2.0 while its keyboard is up: a round check puts the keyboard away, as Apple's Notes has at its top
        // right; a phone's keyboard has no key for it.
        this.doneButton = new Button
        {
            Content = new TodoIcon { Kind = "check", Width = 22, Height = 22, Thickness = 2.4, Foreground = Brushes.White },
            Width = 44,
            Height = 44,
            CornerRadius = new CornerRadius(22),
            Padding = new Thickness(0),
            Margin = new Thickness(8, 0, 0, 0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false,
        };
        this.doneButton.Res(Button.BackgroundProperty, "accent-brand-500");
        Avalonia.Automation.AutomationProperties.SetName(this.doneButton, AppStrings.Notes_Done);
        ToolTip.SetTip(this.doneButton, AppStrings.Notes_Done);
        // It acts as the finger comes down and takes no focus itself: the keyboard going away hides it, which would
        // end a press still waiting for its release, and a focus it held would have nowhere to go.
        this.doneButton.Focusable = false;
        this.doneButton.AddHandler(PointerPressedEvent, (_, e) =>
        {
            e.Handled = true;
            this.EndNotesTyping();
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        // A screen reader activates the button rather than touching it.
        this.doneButton.Click += (_, _) => this.EndNotesTyping();
        StackPanel actions = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { this.searchButton, this.menuButton } };
        Control capsule = MobileUi.IsApple ? MobileUi.Floating(actions, 22) : actions;
        capsule.VerticalAlignment = VerticalAlignment.Center;
        StackPanel right = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { capsule, this.doneButton } };
        Grid.SetColumn(right, 2);
        bar.Children.Add(right);
        return bar;
    }

    private Grid BuildFloatingBar()
    {
        UniformGrid items = new() { Columns = 5, Margin = new Thickness(MobileUi.IsApple ? 4.5 : 6) };
        foreach ((Screen s, string icon, string label) in new[] { (Screen.Home, "home", AppStrings.Tab_Home), (Screen.List, "list", AppStrings.Tab_List), (Screen.Notes, "file", AppStrings.Tab_List2), (Screen.Board, "board", AppStrings.Tab_Board), (Screen.Search, "search", AppStrings.Tab_Search) })
        {
            Button tab = new()
            {
                Classes = { "ghost" },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                CornerRadius = new CornerRadius(MobileUi.IsApple ? 26.5 : 18),
                Padding = new Thickness(0),
                Content = MobileUi.IsApple
                    ? new StackPanel { Spacing = 2, Children = { MobileUi.Icon(icon, 22), new TextBlock { Text = label, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center } } }
                    : new StackPanel { Spacing = 4, Children = { this.Pill(s, MobileUi.Icon(icon, 24)), new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeight.Medium, HorizontalAlignment = HorizontalAlignment.Center } } },
            };
            if (!MobileUi.IsApple)
            {
                // Material 3: the selection shows in the pill behind the icon, not across the whole tab.
                tab.Classes.Remove("ghost");
                tab.Background = Brushes.Transparent;
                tab.BorderThickness = new Thickness(0);
            }
            Avalonia.Automation.AutomationProperties.SetName(tab, label);
            tab.Click += (_, _) => this.SetScreen(s);
            this.tabs[s] = tab;
            items.Children.Add(tab);
        }

        if (!MobileUi.IsApple)
        {
            return MaterialBar(items);
        }

        // iOS: the tab bar floats in a glass capsule, kept to a phone's width on a tablet or a phone on its side.
        Border capsule = MobileUi.Floating(items, 31);
        capsule.Height = 62;
        capsule.MaxWidth = 420;
        capsule.Margin = new Thickness(21, 8, 21, 26);
        return new Grid { VerticalAlignment = VerticalAlignment.Bottom, Children = { capsule } };
    }

    private readonly Dictionary<Screen, Border> pills = new();

    private Border Pill(Screen s, Control icon)
    {
        Border pill = new() { Width = 64, Height = 32, CornerRadius = new CornerRadius(16), HorizontalAlignment = HorizontalAlignment.Center, Child = icon };
        this.pills[s] = pill;
        return pill;
    }

    // Android: Material 3's navigation bar across the bottom.
    private static Grid MaterialBar(UniformGrid items)
    {
        items.Margin = new Thickness(0, 12, 0, 16);
        Border nav = new() { Child = items, Height = 80 };
        nav.Res(Border.BackgroundProperty, "fill-200");
        return new Grid { VerticalAlignment = VerticalAlignment.Bottom, Children = { nav } };
    }

    // Above the keyboard in List 2.0: keys a phone's keyboard lacks or buries, in a floating capsule as Apple's Notes
    // has over its keyboard. "#" and "-" as typed (a heading, a list), then the caret: one character left or right,
    // held to keep going, and the end of the line, as the desktop's arrow and End keys move it.
    private Border BuildNotesKeys()
    {
        UniformGrid keys = new() { Columns = 5, Margin = new Thickness(4) };
        void Key(string glyph, string name, Action<AvaloniaEdit.TextEditor> press, bool repeats)
        {
            TextBlock face = new() { Text = glyph, FontSize = 22, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            face.Res(TextBlock.ForegroundProperty, "text-400");
            Button key = new()
            {
                Content = face,
                Focusable = false,
                Height = 44,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(22),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            Avalonia.Automation.AutomationProperties.SetName(key, name);
            ToolTip.SetTip(key, name);

            void Move()
            {
                if (this.sheet?.View.TextEditor is { } editor)
                {
                    press(editor);
                    editor.TextArea.Caret.BringCaretToView();
                }
            }

            // Held: after a pause the key repeats, as a keyboard's does.
            DispatcherTimer repeat = new();
            repeat.Tick += (_, _) =>
            {
                repeat.Interval = TimeSpan.FromMilliseconds(70);
                Move();
            };
            void Release()
            {
                repeat.Stop();
                key.Background = Brushes.Transparent;
            }

            // A key of a keyboard: it acts as the finger comes down, and the text keeps the focus and the keyboard
            // (while it is typed in, nothing around the keys takes the focus, see UpdateFloating). A button all the
            // same, for a screen reader, which activates it rather than touching it: the same action, once.
            key.Click += (_, _) => Move();
            key.AddHandler(PointerPressedEvent, (_, e) =>
            {
                e.Handled = true;
                if (this.sheet?.View.TextEditor is not { } editor || !editor.TextArea.IsKeyboardFocusWithin)
                {
                    return;
                }

                e.Pointer.Capture(key);
                key.Res(Button.BackgroundProperty, "fill-300");
                Move();
                if (repeats)
                {
                    repeat.Interval = TimeSpan.FromMilliseconds(400);
                    repeat.Start();
                }
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            key.PointerReleased += (_, e) =>
            {
                Release();
                e.Pointer.Capture(null);
                e.Handled = true;
            };
            key.PointerCaptureLost += (_, _) => Release();
            keys.Children.Add(key);
        }

        Key("#", "#", static editor => editor.TextArea.PerformTextInput("#"), repeats: false);
        Key("-", "-", static editor => editor.TextArea.PerformTextInput("-"), repeats: false);
        Key("\u2190", AppStrings.Keys_Left, static editor => AvaloniaEdit.EditingCommands.MoveLeftByCharacter.Execute(null, editor.TextArea), repeats: true);
        Key("\u2192", AppStrings.Keys_Right, static editor => AvaloniaEdit.EditingCommands.MoveRightByCharacter.Execute(null, editor.TextArea), repeats: true);
        Key("\u21E5", AppStrings.Keys_LineEnd, static editor => AvaloniaEdit.EditingCommands.MoveToLineEnd.Execute(null, editor.TextArea), repeats: false);

        Border capsule = MobileUi.Floating(keys, 26);
        capsule.Margin = new Thickness(12, 6, 12, 8);
        return new Border { Child = capsule, IsVisible = false };
    }

    // Above the keyboard while a task is typed: plain words for what the syntax would say.
    private Border BuildAccessory()
    {
        StackPanel buttons = new() { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(8, 6) };
        Button Key(string icon, string label, Action<Button> click)
        {
            Button b = MobileUi.Chip(label, false, () => { }, icon);
            b.Focusable = false;
            b.Click += (_, _) => click(b);
            buttons.Children.Add(b);
            return b;
        }

        Key("planned", AppStrings.Acc_Date, b => this.AccessoryMenu(b, [
            (AppStrings.Date_Today, () => this.list.EditText(t => TodoEdits.SetDue(t, Day(0)))),
            (AppStrings.Date_Tomorrow, () => this.list.EditText(t => TodoEdits.SetDue(t, Day(1)))),
            (AppStrings.Date_NextWeek, () => this.list.EditText(t => TodoEdits.SetDue(t, Day(7)))),
            (AppStrings.Date_Clear, () => this.list.EditText(t => TodoEdits.RemoveMarkers(t, static m => m.Type == TodoMarkerType.Due).TrimEnd())),
        ]));
        Key("important", AppStrings.Acc_Priority, b => this.AccessoryMenu(b, [
            (AppStrings.Priority_High, () => this.list.EditText(t => TodoEdits.SetPriority(t, 3))),
            (AppStrings.Priority_Medium, () => this.list.EditText(t => TodoEdits.SetPriority(t, 2))),
            (AppStrings.Priority_Low, () => this.list.EditText(t => TodoEdits.SetPriority(t, 1))),
            (AppStrings.Details_None, () => this.list.EditText(t => TodoEdits.SetPriority(t, 0))),
        ]));
        Key("tag", AppStrings.Acc_Tag, _ => this.list.EditText(t => t.TrimEnd() + " @"));
        Key("sections", AppStrings.Acc_Section, b =>
        {
            if (this.sheet?.ViewModel.Document is { } doc)
            {
                this.AccessoryMenu(b, [.. TodoOutline.Build(doc).Select(s => (s.Name, (Action)(() => this.list.SetNewSection(s))))]);
            }
        });
        Key("note", AppStrings.Acc_Note, _ =>
        {
            TodoTask? task = this.list.EditedTask;
            this.list.CommitEdit();
            if (task != null && this.list.Current(task) is { } now)
            {
                this.ShowDetails(now, focusNote: true);
            }
        });

        Button done = new() { Content = new TextBlock { Text = AppStrings.Acc_Done, Foreground = Brushes.White, FontWeight = FontWeight.SemiBold }, Focusable = false, MinHeight = 36, Padding = new Thickness(14, 6), CornerRadius = new CornerRadius(MobileUi.IsApple ? 18 : 8), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 10, 0) };
        done.Res(Button.BackgroundProperty, "accent-brand-500");
        done.Click += (_, _) =>
        {
            this.list.CommitEdit();
            this.Focus();
        };

        Grid row = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        row.Children.Add(MobileUi.ChipRow(buttons));
        Grid.SetColumn(done, 1);
        row.Children.Add(done);
        Border bar = new() { Child = row, IsVisible = false, BorderThickness = new Thickness(0, 1, 0, 0) };
        bar.Res(Border.BackgroundProperty, "fill-200");
        bar.Res(Border.BorderBrushProperty, "border-200");
        return bar;
    }

    private static string Day(int days) => DateTime.Today.AddDays(days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private void AccessoryMenu(Button at, IReadOnlyList<(string Label, Action Click)> choices)
    {
        MenuFlyout menu = new() { Placement = PlacementMode.Top };
        menu.ItemsSource = choices.Select(c =>
        {
            MenuItem item = new() { Header = c.Label };
            item.Click += (_, _) => c.Click();
            return item;
        }).ToList();
        menu.Opened += (_, _) => this.list.MenuOpened(true);
        menu.Closed += (_, _) => this.list.MenuOpened(false);
        this.list.MenuOpened(true);
        menu.ShowAt(at);
    }

    private void BuildToast()
    {
        Button undo = this.toastUndo;
        undo.Classes.Add("ghost");
        undo.Padding = new Thickness(12, 6);
        undo.VerticalAlignment = VerticalAlignment.Center;
        undo.Content = new TextBlock { Text = AppStrings.Toast_Undo, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#8FD3FF")) };
        undo.Click += (_, _) =>
        {
            this.toast.IsVisible = false;
            this.toastTimer.Stop();
            Action? undoIt = this.toastUndoAction;
            this.toastUndoAction = null;
            if (undoIt != null)
            {
                undoIt();
            }
            else
            {
                this.list.Undo();
            }

            this.RefreshHome();
            if (this.screen == Screen.Search)
            {
                this.FillResults();
            }
        };
        Grid row = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        row.Children.Add(this.toastText);
        Grid.SetColumn(undo, 1);
        row.Children.Add(undo);
        this.toast.Child = row;
        this.toast.Padding = new Thickness(16, 4, 4, 4);
        this.toast.MinHeight = 48;
        this.toast.BoxShadow = BoxShadows.Parse("0 6 20 0 #33000000");
        if (MobileUi.IsApple)
        {
            // iOS: a capsule that drops from under the top of the screen.
            this.toast.VerticalAlignment = VerticalAlignment.Top;
            this.toast.Margin = new Thickness(36, 8, 36, 0);
            this.toast.CornerRadius = new CornerRadius(24);
            this.toast.Background = new SolidColorBrush(Color.Parse("#E61A2030"));
        }
        else
        {
            // Android: a snackbar above the bar of screens.
            this.toast.Margin = new Thickness(16, 0, 16, 102);
            this.toast.CornerRadius = new CornerRadius(8);
            this.toast.Background = new SolidColorBrush(Color.Parse("#2F3033"));
        }

        this.toastTimer.Tick += (_, _) =>
        {
            this.toastTimer.Stop();
            this.toast.IsVisible = false;
        };
    }

    // What the toast's Undo does, when it is not the list's own undo: a line added to a sheet that is not open.
    private Action? toastUndoAction;

    private void ShowToast(string text) => this.ShowToast(text, undo: true);

    private void ShowToast(string text, Action undo)
    {
        this.ShowToast(text, undo: true);
        this.toastUndoAction = undo;
    }

    private void ShowToast(string text, bool undo)
    {
        this.toastUndoAction = null;
        this.toastText.Text = text;
        this.toastUndo.IsVisible = undo;
        this.toast.IsVisible = true;
        this.toastTimer.Stop();
        this.toastTimer.Start();
    }

    // The whole phone layout, around the screen host.
    private Control BuildShell()
    {
        this.floatingBar = this.BuildFloatingBar();
        this.accessory = this.BuildAccessory();
        this.notesKeys = this.BuildNotesKeys();
        this.BuildToast();
        this.list.DetailsRequested += task => this.ShowDetails(task);
        // A toast's Undo is for the change it names: once another change or typing follows, it goes away with it.
        this.list.UndoGone += () =>
        {
            if (this.toast.IsVisible && this.toastUndo.IsVisible)
            {
                this.toastTimer.Stop();
                this.toast.IsVisible = false;
            }
        };
        this.list.Toast += this.ShowToast;
        this.list.SectionPicked += section =>
        {
            if (this.OpenTarget() is { } here)
            {
                this.SetTarget(here, section);
            }
        };
        this.list.EditingChanged += editing =>
        {
            this.accessory.IsVisible = editing;
            this.UpdateFloating();
        };

        DockPanel page = new();
        Control appBar = this.BuildAppBar();
        DockPanel.SetDock(appBar, Dock.Top);
        page.Children.Add(appBar);
        // The capture line: fixed under the title on List and Board, over what the screen scrolls.
        Border capture = this.BuildCapture();
        DockPanel.SetDock(capture, Dock.Top);
        page.Children.Add(capture);
        this.notesChipRow = MobileUi.ChipRow(this.notesChips);
        this.notesChipRow.IsVisible = false;
        DockPanel.SetDock(this.notesChipRow, Dock.Top);
        page.Children.Add(this.notesChipRow);
        DockPanel.SetDock(this.accessory, Dock.Bottom);
        page.Children.Add(this.accessory);
        DockPanel.SetDock(this.notesKeys, Dock.Bottom);
        page.Children.Add(this.notesKeys);
        page.Children.Add(this.sheetHost);
        Panel shell = new() { Children = { page, this.floatingBar, this.toast, this.sheetLayer, this.overlay } };

        // Wider than tall (a phone on its side): the capture line takes one row, as height is what is short. Decided
        // with the keyboard down only, as the keyboard shortens the window.
        shell.SizeChanged += (_, e) =>
        {
            if (!this.keyboardOpen)
            {
                this.LayCapture(e.NewSize.Width > e.NewSize.Height);
            }
        };
        return shell;
    }

    // The bar of screens: hidden while a line of the list is typed (its bar of keys shows instead) and while the
    // keyboard is up, which covers it. The capture line shows on List and Board, where a sheet is in front.
    private void UpdateFloating()
    {
        if (this.floatingBar == null)
        {
            return;
        }

        this.floatingBar.IsVisible = !this.list.IsEditing && this.screen is Screen.Home or Screen.List or Screen.Notes or Screen.Board or Screen.Search && !this.keyboardOpen;
        if (this.doneButton != null)
        {
            this.doneButton.IsVisible = this.screen == Screen.Notes && this.keyboardOpen;
        }

        // Elsewhere a tap on anything but a text box gives the focus to the page, which puts the keyboard away. Not
        // while List 2.0's text is typed in: its keys over the keyboard are tapped then, and only the round check ends
        // it. Its search keeps the usual way.
        bool typing = this.screen == Screen.Notes && this.keyboardOpen && this.sheet?.View.TextEditor is { } text && text.TextArea.IsKeyboardFocusWithin;
        this.Focusable = !typing;

        if (this.notesKeys != null)
        {
            this.notesKeys.IsVisible = typing;
        }

        if (this.notesChipRow != null)
        {
            this.notesChipRow.IsVisible = this.screen == Screen.Notes && this.notesChips.Children.Count > 1;
        }

        if (this.captureBar != null)
        {
            this.captureBar.IsVisible = this.screen is Screen.List or Screen.Board;
        }

        // The board and List 2.0 do not scroll under the bar, so they are kept above it; with the bar hidden (a card or
        // a line typed) they reach the keyboard.
        this.sheetHost.Margin = new Thickness(0, 0, 0, this.screen is Screen.Board or Screen.Notes && this.floatingBar.IsVisible ? MobileUi.BoardRoom : 0);
    }

    // The keyboard opening or closing changes what the bottom shows.
    private void WatchKeyboard(TopLevel top)
    {
        // A window just attached starts with its keyboard down, whatever the last one was doing.
        this.keyboardOpen = false;
        if (top.InputPane is { } keyboard)
        {
            keyboard.StateChanged -= this.OnKeyboardState;
            keyboard.StateChanged += this.OnKeyboardState;
        }

        this.UpdateFloating();
    }

    private void OnKeyboardState(object? sender, Avalonia.Controls.Platform.InputPaneStateEventArgs e)
    {
        this.keyboardOpen = e.NewState == Avalonia.Controls.Platform.InputPaneState.Open;
        this.UpdateFloating();
    }

    // The round check of List 2.0: the focus leaves the text for the page, and iOS is asked to put the keyboard away.
    private void EndNotesTyping()
    {
        this.notesTypingEnded = DateTime.UtcNow;
        this.Focusable = true;
        this.Focus();
        this.PutKeyboardAway();
    }

    private DateTime notesTypingEnded;

    // The text took the focus back right after the round check, with no tap in it (seen on an iPhone with the caret on
    // an empty line: the keyboard started to go and came back): the typing is ended again.
    private void OnNotesTextFocused()
    {
        this.UpdateFloating();
        if (this.screen == Screen.Notes && DateTime.UtcNow - this.notesTypingEnded < TimeSpan.FromMilliseconds(700))
        {
            Dispatcher.UIThread.Post(this.EndNotesTyping, DispatcherPriority.Background);
        }
    }

    // List 2.0's pills: "All" and one for each section of the sheet, drawn again only when the sections or the one lit
    // change. The text is one document, so a pill goes to its section (the heading at the top) rather than hiding the
    // others, and stays lit to say which was picked.
    private void RefreshNotesChips()
    {
        List<TodoOutlineEntry> outline = this.sheet?.ViewModel.Document is { } doc ? TodoOutline.Build(doc) : [];
        // The section lit was renamed or removed: back to "All".
        if (this.notesSection != null && MobileTaskList.SectionIndex(outline, this.notesSection) < 0)
        {
            this.notesSection = null;
        }

        // By MobileTaskList.SectionKey, so two sections of one name are two pills, each going to its own.
        List<string> keys = [.. Enumerable.Range(0, outline.Count).Select(i => MobileTaskList.SectionKey(outline, i))];
        string joined = string.Join('\n', keys) + "\u0001" + this.notesSection;
        if (joined == this.notesChipNames)
        {
            return;
        }

        this.notesChipNames = joined;
        this.notesChips.Children.Clear();
        void Pill(string label, string? section)
        {
            Button chip = MobileUi.Chip(label, section == this.notesSection, () =>
            {
                this.notesSection = section;
                this.RefreshNotesChips();
                this.NotesGoTo(section);
            });
            // Tapped while typing too: the text keeps the focus and the keyboard.
            chip.Focusable = false;
            this.notesChips.Children.Add(chip);
        }

        Pill(AppStrings.Section_All, null);
        for (int i = 0; i < outline.Count; i++)
        {
            Pill(outline[i].Name, keys[i]);
        }

        this.UpdateFloating();
    }

    private void NotesGoTo(string? section)
    {
        if (this.sheet is not { } open || open.View.TextEditor is not { } editor)
        {
            return;
        }

        // A search shows its results in place of the text: it is left first, and the text is scrolled once it is back
        // on screen and laid out.
        bool searching = this.searchOpen || open.ViewModel.SearchText.Length > 0;
        if (searching)
        {
            this.SetSearchOpen(false);
            open.ViewModel.CurrentView = TodoWorkspaceViewModel.ListKey;
        }

        // A heading folded over the section (a tap on its # marks) hides it: those folds are opened first, as the
        // desktop does before it goes to a line, and the text is scrolled once it is laid out again.
        bool unfolded = false;
        if (section != null)
        {
            List<TodoOutlineEntry> now = open.ViewModel.Document is { } current ? TodoOutline.Build(current) : [];
            int target = MobileTaskList.SectionIndex(now, section);
            AvaloniaEdit.Folding.FoldingManager? folds = editor.TextArea.TextView.ElementGenerators.OfType<AvaloniaEdit.Folding.FoldingElementGenerator>().FirstOrDefault()?.FoldingManager;
            if (target >= 0 && folds != null)
            {
                int offset = editor.Document.GetLineByNumber(Math.Clamp(now[target].Line + 1, 1, editor.Document.LineCount)).Offset;
                foreach (AvaloniaEdit.Folding.FoldingSection fold in folds.AllFoldings.Where(f => offset > f.StartOffset && offset <= f.EndOffset).ToList())
                {
                    folds.RemoveFolding(fold);
                    unfolded = true;
                }
            }
        }

        void Go()
        {
            // As the desktop goes to a section: through the scroll viewer around the text, which is what scrolls it in
            // AvaloniaEdit 12 (the editor's own ScrollTo methods do nothing there).
            AvaloniaEdit.Rendering.TextView text = editor.TextArea.TextView;
            if (Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<ScrollViewer>(text) is not { } scroller)
            {
                return;
            }

            double top = 0;
            if (section != null)
            {
                List<TodoOutlineEntry> outline = open.ViewModel.Document is { } doc ? TodoOutline.Build(doc) : [];
                int at = MobileTaskList.SectionIndex(outline, section);
                if (at < 0)
                {
                    return;
                }

                int line = Math.Clamp(outline[at].Line + 1, 1, editor.Document.LineCount);
                top = Math.Max(0, text.GetVisualPosition(new AvaloniaEdit.TextViewPosition(line, 1), AvaloniaEdit.Rendering.VisualYPosition.LineTop).Y - 8);
            }

            scroller.Offset = new Vector(scroller.Offset.X, top);
        }

        if (searching || unfolded)
        {
            Dispatcher.UIThread.Post(Go, DispatcherPriority.Background);
        }
        else
        {
            Go();
        }
    }

    private void SetScreen(Screen next)
    {
        this.list.CommitEdit();
        this.screen = next;
        if (this.searchOpen)
        {
            this.SetSearchOpen(false);
        }

        if (this.sheet is { } open)
        {
            // Board and calendar alone; the plain text keeps the editor's own bars.
            // The shared view's own bars only around "Edit as plain text". List 2.0 has none of them: the text alone
            // under the pills, and for now without the editor's "Add a task" box, which the desktop has at its top.
            open.View.ShowsChrome = next == Screen.Text;
            if (next == Screen.Notes)
            {
                this.RefreshNotesChips();
            }
            open.ViewModel.CurrentView = next switch
            {
                Screen.Board => TodoWorkspaceViewModel.BoardKey,
                Screen.Calendar => TodoWorkspaceViewModel.CalendarKey,
                _ => TodoWorkspaceViewModel.ListKey,
            };
        }

        // The board fills the screen and scrolls on its own: it ends above the bar of screens, where the list and Home
        // scroll under it with room at their end.
        this.sheetHost.Content = next switch
        {
            Screen.Home => this.HomePage(),
            Screen.Search => this.SearchPage(),
            Screen.List => this.list,
            _ => this.sheet?.View,
        };
        foreach ((Screen s, Button tab) in this.tabs)
        {
            bool on = s == next;
            if (this.pills.TryGetValue(s, out Border? pill))
            {
                // Material 3: the icon's pill takes the tint; the label stays plain, bolder when on.
                tab.Res(Button.ForegroundProperty, on ? "text-400" : "text-300");
                if (on)
                {
                    pill.Res(Border.BackgroundProperty, "accent-brand-100");
                    pill.Res(TextElement.ForegroundProperty, "text-brand");
                }
                else
                {
                    pill.Background = Brushes.Transparent;
                    pill.ClearValue(TextElement.ForegroundProperty);
                }

                continue;
            }

            tab.Res(Button.ForegroundProperty, on ? "text-brand" : "text-300");
            if (on)
            {
                tab.Res(Button.BackgroundProperty, "accent-brand-100");
            }
            else
            {
                tab.Background = Brushes.Transparent;
            }
        }

        this.UpdateTitle();
        this.UpdateCapture();
        this.UpdateFloating();
    }

    private void UpdateTitle()
    {
        bool sub = this.screen is Screen.Text or Screen.Calendar;
        this.backButton!.IsVisible = sub;
        this.titleChevron.IsVisible = this.screen == Screen.List;
        this.titleButton.IsHitTestVisible = this.screen == Screen.List;
        this.searchButton.IsVisible = this.screen is Screen.List or Screen.Notes or Screen.Board;
        this.title.Text = this.screen switch
        {
            Screen.Home => "Todomark",
            Screen.Search => AppStrings.Tab_Search,
            Screen.Text => AppStrings.Title_PlainText,
            Screen.Calendar => AppStrings.Title_Calendar,
            _ => this.sheet == null ? string.Empty : this.sheet.Document != null ? this.sheet.Title : LocalTitle(this.sheet.Store!.Path),
        };
        this.UpdateSyncLine();
    }

    // Under the title: where the sheet stands with sync, in a word and a colour.
    private void UpdateSyncLine()
    {
        // Null while the constructor builds the bars, before sync is set up.
        MobileSync? sync = this.sync;
        bool show = sync is { IsSetUp: true } && this.screen is Screen.List or Screen.Home && this.sheet?.Store != null && !this.searchOpen;
        this.syncLine.IsVisible = show;
        if (show && sync != null)
        {
            this.syncLine.Text = "● " + sync.StatusText;
            this.syncLine.Res(TextBlock.ForegroundProperty, sync.IsOn ? "accent-success-500" : "accent-warning-600");
        }
    }

    // A sheet that slides up from the bottom: filters, a task's details. The scrim or Back closes it.
    private void ShowSheet(Control content)
    {
        Border grab = new() { Width = 40, Height = 5, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 12) };
        grab.Res(Border.BackgroundProperty, "border-200");
        ScrollViewer scroller = new() { Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        DockPanel inner = new();
        DockPanel.SetDock(grab, Dock.Top);
        inner.Children.Add(grab);
        inner.Children.Add(scroller);
        Border card = new()
        {
            Child = inner,
            CornerRadius = new CornerRadius(28, 28, 0, 0),
            Padding = new Thickness(18, 10, 18, 28),
            VerticalAlignment = VerticalAlignment.Bottom,
            BoxShadow = BoxShadows.Parse("0 -4 24 0 #26000000"),
        };
        card.Res(Border.BackgroundProperty, MobileUi.IsApple ? "fill-100" : "fill-200");
        card.MaxHeight = Math.Max(320, this.Bounds.Height * 0.86);
        Border scrim = new() { Background = new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0)) };
        scrim.PointerPressed += (_, e) =>
        {
            if (e.Source == scrim)
            {
                this.CloseSheet();
            }
        };
        this.sheetLayer.Children.Clear();
        this.sheetLayer.Children.Add(scrim);
        this.sheetLayer.Children.Add(card);
        this.sheetLayer.IsVisible = true;
    }

    private void CloseSheet()
    {
        if (!this.sheetLayer.IsVisible)
        {
            return;
        }

        // A box in the sheet keeps what was typed in it.
        this.Focus();
        this.sheetLayer.IsVisible = false;
        this.sheetLayer.Children.Clear();
    }

    // Tap the title: filters for this sheet (Today is one of them, as on the desktop), then other ways to see it.
    private void ShowTitleSheet()
    {
        if (this.sheet?.ViewModel.Document is not { } doc)
        {
            return;
        }

        StackPanel body = new();
        body.Children.Add(MobileUi.SectionLabel(AppStrings.Filter_Title));
        WrapPanel chips = new() { Orientation = Orientation.Horizontal };
        void Filter(string label, string? key, string? icon)
        {
            Button chip = MobileUi.Chip(label, this.list.Filter == key, () =>
            {
                this.list.SetFilter(key);
                this.CloseSheet();
            }, icon);
            chip.Margin = new Thickness(0, 0, 8, 8);
            chips.Children.Add(chip);
        }

        Filter(AppStrings.Filter_All, null, null);
        Filter(AppStrings.Filter_Today, "today", "today");
        Filter(AppStrings.Filter_Important, "important", "important");
        Filter(AppStrings.Filter_Planned, "planned", "planned");
        foreach (string tag in doc.AllTasks().SelectMany(static t => t.NonTwinTags).Where(static t => t.Value == null && t.Name != null).Select(static t => t.Raw).Distinct(StringComparer.OrdinalIgnoreCase).Take(8))
        {
            Filter(tag, tag, null);
        }

        foreach (string person in doc.AllTasks().SelectMany(static t => t.People).Where(static p => p.Name != null).Select(static p => p.Raw).Distinct(StringComparer.OrdinalIgnoreCase).Take(4))
        {
            Filter(person, person, null);
        }

        body.Children.Add(chips);
        body.Children.Add(MobileUi.SectionLabel(AppStrings.Title_More));
        body.Children.Add(MobileUi.ListRow("calendar", AppStrings.Title_Calendar, null, () =>
        {
            this.CloseSheet();
            this.SetScreen(Screen.Calendar);
        }));
        body.Children.Add(MobileUi.ListRow("raw", AppStrings.Title_PlainText, null, () =>
        {
            this.CloseSheet();
            this.SetScreen(Screen.Text);
        }, "text-300"));
        this.ShowSheet(body);
    }
}
