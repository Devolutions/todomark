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

// The phone layout: the sheet's name at the top with search and More, the screen in the middle, and a floating bar at
// the bottom with Sheets, List and Board and a round + beside it, all within the thumb's reach. Typing swaps the bar
// for one above the keyboard; a change says so in a toast that can undo it.
public sealed partial class MainView
{
    private enum Screen
    {
        Sheets,
        List,
        Board,
        Text,
        Calendar,
    }

    private Screen screen = Screen.List;

    private readonly MobileTaskList list = new();

    private readonly Dictionary<Screen, Button> tabs = [];

    private readonly Button titleButton = new() { Classes = { "ghost" }, Padding = new Thickness(4, 2), HorizontalAlignment = HorizontalAlignment.Left };

    private readonly TodoIcon titleChevron = MobileUi.Icon("chevron", 18, "text-200");

    private readonly TextBlock syncLine = new() { FontSize = 12.5, Margin = new Thickness(6, 0, 0, 0), IsVisible = false };

    private Button? backButton;

    private Grid? floatingBar;

    private Border? accessory;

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

        // Search and More: in a glass capsule on iOS, plain icons on Android.
        ((TodoIcon)this.menuButton.Content!).Kind = MobileUi.IsApple ? "more" : "morev";
        this.menuButton.Padding = new Thickness(11);
        this.searchButton.Padding = new Thickness(11);
        StackPanel actions = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { this.searchButton, this.menuButton } };
        Control right = MobileUi.IsApple ? MobileUi.Floating(actions, 22) : actions;
        right.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(right, 2);
        bar.Children.Add(right);
        return bar;
    }

    private Grid BuildFloatingBar()
    {
        UniformGrid items = new() { Columns = 3, Margin = new Thickness(MobileUi.IsApple ? 4.5 : 6) };
        foreach ((Screen s, string icon, string label) in new[] { (Screen.Sheets, "sheets", AppStrings.Tab_Sheets), (Screen.List, "list", AppStrings.Tab_List), (Screen.Board, "board", AppStrings.Tab_Board) })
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
            return this.MaterialBar(items);
        }

        Border capsule = MobileUi.Floating(items, 31);
        capsule.Height = 62;
        Button add = this.AddButton(62, 31);
        Grid bar = new()
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(21, 0, 21, 26),
        };
        bar.Children.Add(capsule);
        // Its shadow: a button has none of its own.
        Border addShadow = new() { Child = add, CornerRadius = add.CornerRadius, BoxShadow = BoxShadows.Parse("0 6 20 0 #402F6DF6"), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(addShadow, 1);
        bar.Children.Add(addShadow);
        return bar;
    }

    private readonly Dictionary<Screen, Border> pills = new();

    private Border Pill(Screen s, Control icon)
    {
        Border pill = new() { Width = 64, Height = 32, CornerRadius = new CornerRadius(16), HorizontalAlignment = HorizontalAlignment.Center, Child = icon };
        this.pills[s] = pill;
        return pill;
    }

    // Android: Material 3's navigation bar across the bottom, and the add button floating above its right end.
    private Grid MaterialBar(UniformGrid items)
    {
        items.Margin = new Thickness(0, 12, 0, 16);
        Border nav = new() { Child = items, Height = 80 };
        nav.Res(Border.BackgroundProperty, "fill-200");
        Button add = this.AddButton(56, 16);
        Border addShadow = new() { Child = add, CornerRadius = add.CornerRadius, BoxShadow = BoxShadows.Parse("0 3 8 0 #33000000"), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 16, 16) };
        Grid bar = new() { RowDefinitions = new RowDefinitions("Auto,Auto"), VerticalAlignment = VerticalAlignment.Bottom };
        bar.Children.Add(addShadow);
        Grid.SetRow(nav, 1);
        bar.Children.Add(nav);
        return bar;
    }

    private Button AddButton(double size, double radius)
    {
        Button add = new()
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(radius),
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = new TodoIcon { Kind = "plus", Width = 28, Height = 28, Thickness = 2.2, Foreground = Brushes.White },
        };
        add.Res(Button.BackgroundProperty, "accent-brand-500");
        ToolTip.SetTip(add, AppStrings.Add_Tip);
        Avalonia.Automation.AutomationProperties.SetName(add, AppStrings.Add_Tip);
        add.Click += (_, _) =>
        {
            if (this.screen != Screen.List)
            {
                this.SetScreen(Screen.List);
            }

            this.list.StartNew(this.list.SectionInView());
        };
        return add;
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
                this.AccessoryMenu(b, [.. doc.Sections.Select(s => (s.Name, (Action)(() => this.list.SetNewSection(doc.Sections.FirstOrDefault(h => h.Line == s.Line)))))]);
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
            this.list.Undo();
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
            // Android: a snackbar above the floating bar.
            this.toast.Margin = new Thickness(16, 0, 16, 96);
            this.toast.CornerRadius = new CornerRadius(8);
            this.toast.Background = new SolidColorBrush(Color.Parse("#2F3033"));
        }

        this.toastTimer.Tick += (_, _) =>
        {
            this.toastTimer.Stop();
            this.toast.IsVisible = false;
        };
    }

    private void ShowToast(string text) => this.ShowToast(text, undo: true);

    private void ShowToast(string text, bool undo)
    {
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
        this.list.EditingChanged += editing =>
        {
            this.accessory.IsVisible = editing;
            this.UpdateFloating();
        };

        DockPanel page = new();
        Control appBar = this.BuildAppBar();
        DockPanel.SetDock(appBar, Dock.Top);
        page.Children.Add(appBar);
        DockPanel.SetDock(this.accessory, Dock.Bottom);
        page.Children.Add(this.accessory);
        page.Children.Add(this.sheetHost);
        return new Panel { Children = { page, this.floatingBar, this.toast, this.sheetLayer, this.overlay } };
    }

    private void UpdateFloating()
    {
        if (this.floatingBar != null)
        {
            this.floatingBar.IsVisible = !this.list.IsEditing && this.screen is Screen.List or Screen.Board or Screen.Sheets;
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
            open.View.ShowsChrome = next == Screen.Text;
            open.ViewModel.CurrentView = next switch
            {
                Screen.Board => TodoWorkspaceViewModel.BoardKey,
                Screen.Calendar => TodoWorkspaceViewModel.CalendarKey,
                _ => TodoWorkspaceViewModel.ListKey,
            };
        }

        // The board fills the screen and scrolls on its own: it ends above the bar, where the list and the sheets page
        // scroll under it with room at their end.
        this.sheetHost.Margin = new Thickness(0, 0, 0, next == Screen.Board ? (MobileUi.IsApple ? 96 : 80) : 0);
        this.sheetHost.Content = next switch
        {
            Screen.Sheets => this.SheetsPage(),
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
        this.UpdateFloating();
    }

    private void UpdateTitle()
    {
        bool sub = this.screen is Screen.Text or Screen.Calendar;
        this.backButton!.IsVisible = sub;
        this.titleChevron.IsVisible = this.screen == Screen.List;
        this.titleButton.IsHitTestVisible = this.screen == Screen.List;
        this.searchButton.IsVisible = this.screen is Screen.List or Screen.Board;
        this.title.Text = this.screen switch
        {
            Screen.Sheets => AppStrings.Tab_Sheets,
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
        bool show = this.sync is not null && this.sync.IsSetUp && this.screen is Screen.List or Screen.Sheets && this.sheet?.Store != null && !this.searchOpen;
        this.syncLine.IsVisible = show;
        if (show)
        {
            this.syncLine.Text = "● " + this.sync.StatusText;
            this.syncLine.Res(TextBlock.ForegroundProperty, this.sync.IsOn ? "accent-success-500" : "accent-warning-600");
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
