namespace Devolutions.Todomark.Mobile;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Devolutions.Todomark.Mobile.Resources;
using Devolutions.Todomark.Views;

// Home, the first screen: every sheet as a tile with its sections and how many lines each has left. Tap a sheet's name to
// open it, a section to open it showing that section alone. A tile's chevron folds it: large with its sections, or
// compact on one line, kept on this phone only. The capture line, kept here with what it needs from Home's sheets,
// shows on List and Board, not on Home: it adds to the sheet and section it names, on a phone a photo and a few words;
// the desktop is where lines grow long.
public sealed partial class MainView
{
    private const string SizeLarge = "Large";

    private const string SizeCompact = "Compact";

    private ScrollViewer? homeScroll;

    private readonly TextBox captureBox = new()
    {
        PlaceholderText = AppStrings.Capture_Placeholder,
        AcceptsReturn = false,
        TextWrapping = TextWrapping.NoWrap,
        VerticalContentAlignment = VerticalAlignment.Center,
        MinHeight = 48,
        Padding = new Thickness(16, 0),
    };

    private readonly TextBlock targetText = new() { FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };

    private Button? cameraButton;

    private Border? captureBar;

    private Grid? captureLayout;

    private Button? captureTarget;

    private Grid? captureLine;

    private bool captureWide;

    private byte[]? pendingPhoto;

    // One sheet as Home shows it: its file's parse, or the open sheet's own. Outline in file order.
    private sealed record HomeSheet(string Name, string Title, TodoDocument Doc, List<TodoOutlineEntry> Outline, string Done)
    {
        public int Left => this.Doc.AllTasks().Count(static t => !t.IsClosed);

        // Open tasks above the first section: shown as the sheet's "Tasks".
        public int Loose => this.Doc.AllTasks().Count(t => !t.IsClosed && (this.Outline.Count == 0 || t.Line < this.Outline[0].Line));

        public bool IsDone(TodoOutlineEntry entry) => string.Equals(entry.Name.Trim(), this.Done, StringComparison.OrdinalIgnoreCase);
    }

    // The path of the open sheet in the sheets folder, as LocalSheets names it; null for a file opened from elsewhere.
    private string? CurrentLocal() => this.sheet?.Store?.Path is { } open ? Path.GetRelativePath(MobileSettings.SheetsFolder, open).Replace('\\', '/') : null;

    // The capture line's name for a file opened from another app (not in the sheets folder): it is added to in place.
    private const string OpenDocumentTarget = "\u0001open";

    // The open sheet as the capture line names it: its path in the sheets folder, or the opened file's marker.
    private string? OpenTarget() => this.CurrentLocal() ?? (this.sheet?.Document != null ? OpenDocumentTarget : null);

    private string TargetTitle(string sheetName) => sheetName == OpenDocumentTarget && this.sheet?.Document is { } document
        ? MobileSheet.TrimExtension(document.Name)
        : LocalTitle(sheetName);

    private List<HomeSheet> HomeSheets()
    {
        string? open = this.CurrentLocal();
        List<HomeSheet> sheets = [];
        foreach (string name in LocalSheets())
        {
            TodoDocument? doc = name == open && this.sheet?.ViewModel.Document is { } live ? live : ReadSheet(name);
            if (doc != null)
            {
                sheets.Add(new HomeSheet(name, LocalTitle(name), doc, TodoOutline.Build(doc), TodoActions.DoneSectionName(doc)));
            }
        }

        return sheets;
    }

    private static TodoDocument? ReadSheet(string name)
    {
        try
        {
            string path = Path.Combine(MobileSettings.SheetsFolder, name);
            if (!File.Exists(path))
            {
                return null;
            }

            // A very large sheet keeps its tile, without counts: reading it on every Home refresh would stall the phone.
            return new FileInfo(path).Length < 2_000_000 ? TodoParser.Parse(File.ReadAllText(path)) : TodoParser.Parse(string.Empty);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Large unless folded. A tile saved as a pill, a size Home once had, shows compact.
    private string SizeOf(string name) => this.settings.TileSizes.GetValueOrDefault(name) is SizeCompact or "Pill" ? SizeCompact : SizeLarge;

    // ---------- the page ----------

    private Control HomePage()
    {
        StackPanel body = new() { Margin = new Thickness(16, 4, 16, MobileUi.BarRoom) };
        List<HomeSheet> sheets = this.HomeSheets();
        string? current = this.CurrentLocal();

        int today = sheets.Sum(static s => s.Doc.AllTasks().Count(t => MobileTasks.IsToday(t, s.Doc)));
        if (today > 0)
        {
            body.Children.Add(this.TodayBadge(today, sheets));
        }

        foreach (HomeSheet s in sheets)
        {
            body.Children.Add(this.Tile(s, this.SizeOf(s.Name) == SizeLarge, s.Name == current));
        }

        // A file opened from another app is not one of the sheets: it shows on its own, to go back to it.
        if (this.sheet?.Document is { } document && this.sheet.ViewModel.Document is { } opened)
        {
            body.Children.Add(this.DocumentTile(MobileSheet.TrimExtension(document.Name), opened.AllTasks().Count(static t => !t.IsClosed)));
        }

        this.AddHomeFooter(body);

        this.homeScroll = new ScrollViewer { Content = body, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };

        // Pull down to sync, as on the list screens of both platforms.
        RefreshContainer refresh = new() { Content = this.homeScroll };
        refresh.RefreshRequested += (_, e) =>
        {
            RefreshCompletionDeferral deferral = e.GetDeferral();
            this.sync.SyncNow();
            DispatcherTimer.RunOnce(deferral.Complete, TimeSpan.FromSeconds(1));
        };
        return refresh;
    }

    // Drawn again in place, where it was scrolled to: after a line is added, a size changed, a sync.
    private void RefreshHome()
    {
        if (this.screen != Screen.Home)
        {
            return;
        }

        Vector offset = this.homeScroll?.Offset ?? default;
        this.sheetHost.Content = this.HomePage();
        if (offset != default && this.homeScroll is { } scroll)
        {
            Dispatcher.UIThread.Post(() => scroll.Offset = offset, DispatcherPriority.Background);
        }
    }

    // A card on the page; the sheet List and Board open has a thin outline, so Home says which one they show.
    private static Border Card(Control content, bool current)
    {
        Border card = new()
        {
            Child = content,
            CornerRadius = new CornerRadius(MobileUi.IsApple ? 14 : 12),
            BorderThickness = new Thickness(1.5),
            Margin = new Thickness(0, 0, 0, 10),
            Padding = new Thickness(0, 2, 0, 4),
        };
        card.Res(Border.BackgroundProperty, "fill-200");
        if (current)
        {
            card.Res(Border.BorderBrushProperty, "accent-brand-500");
        }
        else
        {
            card.BorderBrush = Brushes.Transparent;
        }

        return card;
    }

    // How many lines are left, in a small tinted pill; grey at zero.
    private static Border Counter(int count)
    {
        TextBlock number = MobileUi.Text(count.ToString(CultureInfo.CurrentCulture), 13, count > 0 ? "text-brand" : "text-200", FontWeight.SemiBold);
        number.HorizontalAlignment = HorizontalAlignment.Center;
        Border pill = new() { Child = number, MinWidth = 28, Height = 24, CornerRadius = new CornerRadius(12), Padding = new Thickness(8, 0), VerticalAlignment = VerticalAlignment.Center };
        pill.Res(Border.BackgroundProperty, count > 0 ? "accent-brand-100" : "fill-300");
        return pill;
    }

    private static Button Ghost(Control content, Action click)
    {
        Button button = new()
        {
            Classes = { "ghost" },
            Content = content,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(8),
        };
        button.Click += (_, _) => click();
        return button;
    }

    private Control Tile(HomeSheet s, bool large, bool current)
    {
        StackPanel content = new();
        Grid head = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*"), MinHeight = 56 };
        Button fold = MobileUi.IconButton("chevron", large ? AppStrings.Home_Collapse : AppStrings.Home_Expand, () => this.SetSize(s.Name, large ? SizeCompact : SizeLarge), 18);
        fold.Margin = new Thickness(4, 0, 0, 0);
        if (!large)
        {
            ((Control)fold.Content!).RenderTransform = new RotateTransform(-90);
        }

        head.Children.Add(fold);

        StackPanel nameLine = new() { Orientation = Orientation.Horizontal };
        TextBlock name = MobileUi.Text(s.Title, 17, "text-400", FontWeight.SemiBold);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        nameLine.Children.Add(name);

        StackPanel words = new() { VerticalAlignment = VerticalAlignment.Center, Spacing = 1, Children = { nameLine } };
        string summary = string.Join(" · ", s.Outline.Where(e => !s.IsDone(e)).Select(static e => e.Name + " " + e.Open.ToString(CultureInfo.CurrentCulture)));
        if (!large && summary.Length > 0)
        {
            TextBlock line = MobileUi.Text(summary, 13, "text-200");
            line.TextTrimming = TextTrimming.CharacterEllipsis;
            words.Children.Add(line);
        }

        StackPanel right = new() { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        right.Children.Add(MobileUi.Text(string.Format(CultureInfo.CurrentCulture, AppStrings.Home_Left, s.Left), 14, "text-200"));
        right.Children.Add(MobileUi.Icon("right", 16, "text-200"));
        Grid inner = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        inner.Children.Add(words);
        Grid.SetColumn(right, 1);
        inner.Children.Add(right);
        Button open = Ghost(inner, () => this.OpenSheet(s.Name, null));
        open.Padding = new Thickness(4, 8, 14, 8);
        Avalonia.Automation.AutomationProperties.SetName(open, s.Title + ", " + string.Format(CultureInfo.CurrentCulture, AppStrings.Home_Left, s.Left));
        Grid.SetColumn(open, 1);
        head.Children.Add(open);
        content.Children.Add(head);

        if (large)
        {
            if (s.Loose > 0 || s.Outline.Count == 0)
            {
                // The tasks above the first heading: no section for the capture line, a group of their own in the list.
                content.Children.Add(this.SectionRow(s, AppStrings.Section_Tasks, null, MobileTasks.LooseSection, s.Loose, false));
            }

            for (int i = 0; i < s.Outline.Count; i++)
            {
                TodoOutlineEntry entry = s.Outline[i];
                bool done = s.IsDone(entry);
                content.Children.Add(this.SectionRow(s, entry.Name, entry.Name, MobileTasks.SectionKey(s.Outline, i), done ? entry.Closed : entry.Open, done));
            }
        }

        return Card(content, current);
    }

    private Control SectionRow(HomeSheet s, string label, string? section, string shown, int count, bool done)
    {
        Grid row = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinHeight = 44 };
        TextBlock name = MobileUi.Text(label, 15, done ? "text-200" : "text-400");
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(name);
        Control right = done ? MobileUi.Text(string.Format(CultureInfo.CurrentCulture, AppStrings.Home_DoneCount, count), 13, "text-200") : Counter(count);
        right.VerticalAlignment = VerticalAlignment.Center;
        right.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(right, 1);
        row.Children.Add(right);
        Button button = Ghost(row, () => this.OpenSheet(s.Name, section, shown));
        button.Padding = new Thickness(48, 0, 14, 0);
        Avalonia.Automation.AutomationProperties.SetName(button, done
            ? label + ", " + string.Format(CultureInfo.CurrentCulture, AppStrings.Home_DoneCount, count)
            : label + ", " + string.Format(CultureInfo.CurrentCulture, AppStrings.Home_Left, count));
        return button;
    }

    private Control DocumentTile(string title, int left)
    {
        Grid inner = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), MinHeight = 52 };
        TodoIcon icon = MobileUi.Icon("open", 18, "text-200");
        icon.Margin = new Thickness(16, 0, 12, 0);
        inner.Children.Add(icon);
        TextBlock name = MobileUi.Text(title, 16, "text-400", FontWeight.Medium);
        name.VerticalAlignment = VerticalAlignment.Center;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetColumn(name, 1);
        inner.Children.Add(name);
        TextBlock count = MobileUi.Text(string.Format(CultureInfo.CurrentCulture, AppStrings.Home_Left, left), 14, "text-200");
        count.VerticalAlignment = VerticalAlignment.Center;
        count.Margin = new Thickness(8, 0, 14, 0);
        Grid.SetColumn(count, 2);
        inner.Children.Add(count);
        Button open = Ghost(inner, () => this.SetScreen(Screen.List));
        open.Padding = new Thickness(0);
        ToolTip.SetTip(open, AppStrings.Sheet_File_Tip);
        return Card(open, true);
    }

    private Control TodayBadge(int count, List<HomeSheet> sheets)
    {
        StackPanel content = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
        content.Children.Add(MobileUi.Icon("today", 16, "text-brand"));
        content.Children.Add(MobileUi.Text(string.Format(CultureInfo.CurrentCulture, AppStrings.Home_Today, count), 14, "text-brand", FontWeight.SemiBold).Also(static t => t.VerticalAlignment = VerticalAlignment.Center));
        Button badge = new()
        {
            Content = content,
            MinHeight = 40,
            Padding = new Thickness(14, 0),
            CornerRadius = new CornerRadius(20),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 12),
            BorderThickness = new Thickness(0),
        };
        badge.Res(Button.BackgroundProperty, "accent-brand-100");
        badge.Click += (_, _) => this.ShowToday([.. sheets.Select(s => ((string?)s.Title, s.Doc.AllTasks().Where(t => MobileTasks.IsToday(t, s.Doc)).ToList(), (Action<TodoTask>)(task => this.OpenAtTask(s.Name, task))))]);
        return badge;
    }

    // What is due by today, or planned for it, in every sheet or in one: a list to pick from, not a screen of its own. A
    // tap goes to the task in its sheet.
    private void ShowToday(IReadOnlyList<(string? Title, List<TodoTask> Due, Action<TodoTask> Go)> sheets)
    {
        StackPanel body = new();
        body.Children.Add(MobileUi.SectionLabel(AppStrings.Filter_Today));
        foreach ((string? title, List<TodoTask> due, Action<TodoTask> go) in sheets)
        {
            if (due.Count == 0)
            {
                continue;
            }

            if (title != null)
            {
                TextBlock label = MobileUi.Text(title, 13, "text-200", FontWeight.Medium);
                label.Margin = new Thickness(4, 10, 0, 2);
                body.Children.Add(label);
            }

            foreach (TodoTask task in due)
            {
                body.Children.Add(MobileUi.ListRow(null, TaskRowText.Title(task), null, () =>
                {
                    this.CloseSheet();
                    go(task);
                }));
            }
        }

        this.ShowSheet(body);
    }

    // New sheets, files, sync and settings, under the tiles.
    private void AddHomeFooter(StackPanel body)
    {
        body.Children.Add(MobileUi.SectionLabel(AppStrings.Sheets_Add));
        body.Children.Add(MobileUi.ListRow("new", AppStrings.Menu_NewSheet, null, this.NewSheet));
        body.Children.Add(MobileUi.ListRow("open", AppStrings.Menu_OpenFile, null, () => _ = this.PickAndOpen()));
        body.Children.Add(MobileUi.ListRow("import", AppStrings.Menu_Import, null, () => _ = this.PickAndImport()));

        body.Children.Add(MobileUi.SectionLabel(AppStrings.Sheets_Sync));
        if (!this.sync.IsOn)
        {
            body.Children.Add(MobileUi.ListRow("reopen", AppStrings.Sync_Menu_Setup, null, () => this.ShowSyncSetup()));
        }
        else
        {
            body.Children.Add(MobileUi.ListRow("reopen", "GitHub · " + this.sync.Where, null, this.sync.SyncNow));
            TextBlock status = MobileUi.Text(this.sync.StatusText, 13, "text-200");
            status.Margin = new Thickness(38, 6, 0, 8);
            body.Children.Add(status);
            if (this.sync.NeedsRemovalConfirm)
            {
                body.Children.Add(MobileUi.ListRow("warning", AppStrings.Sync_Menu_ConfirmRemovals, null, this.sync.ConfirmRemovals));
            }

            body.Children.Add(MobileUi.ListRow("reopen", AppStrings.Sync_Menu_Now, null, this.sync.SyncNow));
            body.Children.Add(MobileUi.ListRow("close", AppStrings.Sync_Menu_Off, null, this.AskSyncOff));
        }

        body.Children.Add(MobileUi.SectionLabel(AppStrings.Sheets_More));
        body.Children.Add(MobileUi.ListRow("theme", AppStrings.Menu_Theme, null, this.ToggleTheme));
        body.Children.Add(MobileUi.ListRow("sample", AppStrings.Menu_Sample, null, this.OpenSample));
        body.Children.Add(MobileUi.ListRow("help", AppStrings.Menu_About, null, this.ShowAbout));
    }

    // Opened from Home, whole, at the section tapped when one was. That section becomes where the capture line adds; a
    // sheet opened by its name takes the capture line along, to its inbox. "section" is where the capture line then adds,
    // by name; "shown" is where the list goes, as the list names it (MobileTasks.SectionKey, or its LooseSection), when
    // that is not simply the section.
    private void OpenSheet(string name, string? section, string? shown = null)
    {
        if (name != this.CurrentLocal())
        {
            this.OpenLocal(name);
        }

        if (section != null)
        {
            this.SetTarget(name, section);
        }
        else if (this.AddTarget().Sheet != name)
        {
            this.SetTarget(name, null);
        }

        this.SetScreen(Screen.List);
        if (this.NotesShown && (shown ?? section) is { } place)
        {
            // Once the text is laid out: it may be another sheet's, just opened. The tasks above the first heading are at
            // its top.
            this.notesSection = place == MobileTasks.LooseSection ? null : place;
            this.RefreshNotesChips();
            Dispatcher.UIThread.Post(() => this.NotesGoTo(this.notesSection), DispatcherPriority.Background);
        }
    }

    // A search result, or a line of Today: its sheet opens at that line, with the text around it.
    private void OpenAtTask(string name, TodoTask task)
    {
        this.OpenSheet(name, null);
        if (name == this.CurrentLocal())
        {
            this.GoToTask(task);
        }
    }

    // The line in the open sheet, lit as a search result is; to read, so without the keyboard.
    private void GoToTask(TodoTask task)
    {
        this.SetScreen(Screen.List);
        this.notesSection = null;
        this.RefreshNotesChips();
        int line = this.edits.Current(task)?.Line ?? task.Line;
        Dispatcher.UIThread.Post(() => this.sheet?.ViewModel.RevealLine(line), DispatcherPriority.Background);
    }

    private void SetSize(string name, string size)
    {
        this.settings.TileSizes[name] = size;
        this.settings.Save();
        this.RefreshHome();
    }

    // ---------- the capture line ----------

    // Where the capture line adds: the sheet and section chosen, while they exist; else the open sheet, at the section a
    // line goes to when none is picked (its inbox, or its first open section).
    private (string Sheet, string? Section) AddTarget(List<HomeSheet>? sheets = null)
    {
        sheets ??= this.HomeSheets();
        string? current = this.CurrentLocal();

        // A file opened from another app, with no other place picked since: lines go to it, at its inbox.
        if (current == null && this.sheet?.Document != null && this.sheet.ViewModel.Document is { } opened && sheets.All(x => x.Name != this.settings.AddSheet))
        {
            List<TodoOutlineEntry> outline = TodoOutline.Build(opened);
            string? picked = this.settings.AddSheet == OpenDocumentTarget && this.settings.AddSection is { } inOpened && outline.Any(e => e.Name == inOpened) ? inOpened : null;
            return (OpenDocumentTarget, picked ?? TodoOutline.DefaultAddSection(opened, outline));
        }

        HomeSheet? s = sheets.FirstOrDefault(x => x.Name == this.settings.AddSheet) ?? sheets.FirstOrDefault(x => x.Name == current) ?? sheets.FirstOrDefault();
        if (s == null)
        {
            return (current ?? DefaultSheet, null);
        }

        string? section = s.Name == this.settings.AddSheet && this.settings.AddSection is { } chosen && s.Outline.Any(e => e.Name == chosen)
            ? chosen
            : TodoOutline.DefaultAddSection(s.Doc, s.Outline);
        return (s.Name, section);
    }

    private void SetTarget(string sheetName, string? section)
    {
        this.settings.AddSheet = sheetName;
        this.settings.AddSection = section;
        this.settings.Save();
        this.UpdateCapture();
        this.RefreshHome();
    }

    private Border BuildCapture()
    {
        this.targetText.Res(TextBlock.ForegroundProperty, "text-200");
        TodoIcon chevron = MobileUi.Icon("chevron", 14, "text-200");
        chevron.Margin = new Thickness(4, 0, 0, 0);
        chevron.VerticalAlignment = VerticalAlignment.Center;
        Button target = new()
        {
            Classes = { "ghost" },
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { this.targetText, chevron } },
            HorizontalAlignment = HorizontalAlignment.Left,
            MinHeight = 40,
            Padding = new Thickness(16, 0, 12, 0),
            Focusable = false,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        target.Click += (_, _) => this.ShowTargetPicker();

        this.captureBox.Flat();
        this.captureBox.FontSize = MobileUi.Native(16);
        this.captureBox.CornerRadius = new CornerRadius(24);
        this.captureBox.Res(TextBox.BackgroundProperty, "fill-100");
        this.captureBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                this.AddFromCapture();
            }
        };

        this.cameraButton = MobileUi.IconButton("camera", AppStrings.Capture_Photo, () => _ = this.CapturePhoto(), 24);
        this.cameraButton.Focusable = false;
        this.cameraButton.Width = this.cameraButton.Height = 48;
        this.cameraButton.CornerRadius = new CornerRadius(24);

        Button add = new()
        {
            Width = 48,
            Height = 48,
            CornerRadius = new CornerRadius(24),
            Padding = new Thickness(0),
            Margin = new Thickness(8, 0, 0, 0),
            Focusable = false,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = new TodoIcon { Kind = "plus", Width = 24, Height = 24, Thickness = 2.4, Foreground = Brushes.White },
        };
        add.Res(Button.BackgroundProperty, "accent-brand-500");
        ToolTip.SetTip(add, AppStrings.Capture_Add);
        Avalonia.Automation.AutomationProperties.SetName(add, AppStrings.Capture_Add);
        add.Click += (_, _) => this.AddFromCapture();

        Grid line = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(8, 0, 12, 8) };
        line.Children.Add(this.cameraButton);
        Grid.SetColumn(this.captureBox, 1);
        line.Children.Add(this.captureBox);
        Grid.SetColumn(add, 2);
        line.Children.Add(add);

        // Part of the page's top, under the title: what it names over the line, until LayCapture puts them in one row.
        Grid.SetRow(line, 1);
        Grid layout = new() { RowDefinitions = new RowDefinitions("Auto,Auto"), Children = { target, line } };
        this.captureTarget = target;
        this.captureLine = line;
        this.captureLayout = layout;
        Border bar = new() { Child = layout };
        this.captureBar = bar;
        return bar;
    }

    // Wider than tall (a phone on its side, a tablet lying down): what the capture line names sits beside it, in one row.
    private void LayCapture(bool wide)
    {
        if (wide == this.captureWide || this.captureLayout is not { } layout || this.captureTarget is not { } target || this.captureLine is not { } line)
        {
            return;
        }

        this.captureWide = wide;
        layout.RowDefinitions = new RowDefinitions(wide ? "Auto" : "Auto,Auto");
        layout.ColumnDefinitions = new ColumnDefinitions(wide ? "Auto,*" : "*");
        Grid.SetRow(line, wide ? 0 : 1);
        Grid.SetColumn(line, wide ? 1 : 0);
        line.Margin = wide ? new Thickness(0, 4, 12, 4) : new Thickness(8, 0, 12, 8);
        target.MaxWidth = wide ? 300 : double.PositiveInfinity;
    }

    // "Quick add to My Ideas › Short term": always written, so a line never lands somewhere unseen.
    private void UpdateCapture()
    {
        (string sheetName, string? section) = this.AddTarget();
        string where = this.TargetTitle(sheetName) + (section != null ? " › " + section : string.Empty);
        string format = AppStrings.Home_Target;
        int at = Math.Max(0, format.IndexOf("{0}", StringComparison.Ordinal));
        this.targetText.Inlines = new InlineCollection
        {
            new Run(format[..at]),
            new Run(where) { FontWeight = FontWeight.SemiBold },
            new Run(format.Length >= at + 3 ? format[(at + 3)..] : string.Empty),
        };

        this.captureBox.PlaceholderText = this.pendingPhoto != null ? AppStrings.Capture_PhotoPlaceholder : AppStrings.Capture_Placeholder;
        if (this.cameraButton != null)
        {
            Control face = MobileUi.Icon("camera", 24, "text-300");
            if (this.pendingPhoto is { } photo)
            {
                try
                {
                    using MemoryStream stream = new(photo);
                    face = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = new Image { Source = Bitmap.DecodeToWidth(stream, 108), Stretch = Stretch.UniformToFill } };
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException)
                {
                    App.Log(ex);
                }
            }

            this.cameraButton.Content = face;

            // Photos are kept beside the sheet, which a file opened from another app has no room for.
            this.cameraButton.IsVisible = sheetName != OpenDocumentTarget;
            this.captureBox.Margin = new Thickness(this.cameraButton.IsVisible ? 0 : 4, 0, 0, 0);
            Avalonia.Automation.AutomationProperties.SetName(this.cameraButton, this.pendingPhoto != null ? AppStrings.Capture_PhotoTaken : AppStrings.Capture_Photo);
        }
    }

    // Every sheet's sections, but the one finished tasks go to: the one picked is where the capture line adds.
    private void ShowTargetPicker()
    {
        List<HomeSheet> sheets = this.HomeSheets();
        (string current, string? currentSection) = this.AddTarget(sheets);
        StackPanel body = new();
        body.Children.Add(MobileUi.SectionLabel(AppStrings.Home_Target_Pick));
        foreach (HomeSheet s in sheets)
        {
            TextBlock label = MobileUi.Text(s.Title, 13, "text-200", FontWeight.Medium);
            label.Margin = new Thickness(4, 10, 0, 2);
            body.Children.Add(label);
            string? fallback = TodoOutline.DefaultAddSection(s.Doc, s.Outline);
            List<string?> choices = [.. s.Outline.Where(e => !s.IsDone(e)).Select(static e => (string?)e.Name)];
            if (fallback != null && !choices.Contains(fallback))
            {
                // A set inbox the sheet does not have yet: adding makes it.
                choices.Insert(0, fallback);
            }

            if (choices.Count == 0)
            {
                choices.Add(null);
            }

            foreach (string? choice in choices)
            {
                bool on = s.Name == current && choice == currentSection;
                string sheetName = s.Name;
                body.Children.Add(MobileUi.ListRow(on ? "check" : "dot", choice ?? s.Title, choice == fallback && choice != null ? AppStrings.Home_Target_Default : null, () =>
                {
                    this.CloseSheet();
                    this.SetTarget(sheetName, choice);
                }, on ? "text-brand" : "text-400"));
            }
        }

        this.ShowSheet(body);
    }

    // The photo taken; null when it was not, with a toast when something went wrong.
    private async Task<byte[]?> PhotoOrNull()
    {
        try
        {
            return await this.TakePhoto();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException || MobilePlatform.IsError(ex))
        {
            App.Log(ex);
            this.ShowToast(string.Format(CultureInfo.CurrentCulture, AppStrings.Capture_PhotoFailed, ex.Message), undo: false);
            return null;
        }
    }

    // Written beside the sheet, in its images folder.
    private static (string File, string Link) SavePhoto(TodoDocument doc, string sheetPath, byte[] photo)
    {
        (string file, string link) = TodoImages.PastePath(doc, sheetPath, DateTime.Now, File.Exists, "photo", ".jpg");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, photo);
        return (file, link);
    }

    private async Task CapturePhoto()
    {
        if (await this.PhotoOrNull() is not { } photo)
        {
            return;
        }

        this.pendingPhoto = photo;
        this.UpdateCapture();
        this.captureBox.Focus();
    }

    // The line typed (and the photo taken) goes to the target: through the list when that sheet is open, so its undo and
    // save work as for any change there; written to its file otherwise.
    private void AddFromCapture()
    {
        string text = (this.captureBox.Text ?? string.Empty).Trim();
        (string sheetName, string? section) = this.AddTarget();
        // A photo waits for a sheet that can keep it: not a file opened from another app.
        byte[]? photo = sheetName == OpenDocumentTarget ? null : this.pendingPhoto;
        if (text.Length == 0 && photo == null)
        {
            return;
        }

        string path = Path.Combine(MobileSettings.SheetsFolder, sheetName);
        bool open = sheetName == this.OpenTarget();
        string where = section ?? this.TargetTitle(sheetName);
        string? photoFile = null;
        try
        {
            if (photo != null)
            {
                TodoDocument doc = (open ? this.sheet?.ViewModel.Document : ReadSheet(sheetName)) ?? TodoParser.Parse(string.Empty);
                (photoFile, string link) = SavePhoto(doc, path, photo);
                text = (text + " " + link).Trim();
            }

            if (open)
            {
                if (!this.edits.AddLine(section, text))
                {
                    return;
                }

                string? added = photoFile;
                string afterAdd = this.sheet?.ViewModel.Document is { } now ? string.Join('\n', now.Lines) : string.Empty;
                this.ShowToast(string.Format(CultureInfo.CurrentCulture, AppStrings.Toast_Added, where), () =>
                {
                    // Only while the add is still the last change: an edit made since is not the one to take back.
                    if (this.sheet?.ViewModel.Document is { } still && string.Join('\n', still.Lines) == afterAdd)
                    {
                        this.edits.Undo();
                        DeleteQuietly(added);
                    }
                });
            }
            else
            {
                (string before, string after) = ChangeClosed(path, doc => string.Join(doc.Eol, TodoActions.AddTo(doc, section, text, DateTime.Now).Lines))
                    ?? throw new SheetChangedException();
                this.sync.Edited();
                string? added = photoFile;
                this.ShowToast(string.Format(CultureInfo.CurrentCulture, AppStrings.Toast_Added, where), () => this.UndoAdd(path, before, after, added));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException || MobilePlatform.IsError(ex))
        {
            // What was typed stays in the box, to add again.
            DeleteQuietly(photoFile);
            this.ShowToast(SaveProblem(ex), undo: false);
            return;
        }

        if (photoFile != null)
        {
            this.sync.Edited();
        }

        this.captureBox.Text = string.Empty;
        if (photo != null)
        {
            this.pendingPhoto = null;
        }
        this.UpdateCapture();
        this.RefreshHome();
    }

    // The toast's Undo for a line written to a sheet that is not open: put back as it was, unless it changed since.
    private void UndoAdd(string path, string before, string after, string? photo)
    {
        try
        {
            using TodoFileStore store = new(path);
            // Only once the line is gone from the file: its photo is still linked otherwise.
            if (store.Load() == after && store.Save(before))
            {
                this.sync.Edited();
                DeleteQuietly(photo);
            }
            else
            {
                this.ShowToast(AppStrings.Status_SheetChanged, undo: false);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException || MobilePlatform.IsError(ex))
        {
            App.Log(ex);
        }

        this.RefreshHome();
    }

    // Changes a sheet that is not open: read, changed, written, and read again when sync wrote it in between, so its version
    // is never overwritten. Null when the change no longer applies; a file that keeps changing throws.
    private static (string Before, string After)? ChangeClosed(string path, Func<TodoDocument, string?> change)
    {
        using TodoFileStore store = new(path);
        for (int attempt = 0; attempt < 3; attempt++)
        {
            string before = store.Load();
            if (change(TodoParser.Parse(before)) is not { } after)
            {
                return null;
            }

            if (store.Save(after))
            {
                return (before, after);
            }
        }

        throw new SheetChangedException();
    }

    private static string SaveProblem(Exception ex) => ex is SheetChangedException
        ? AppStrings.Status_SheetChanged
        : string.Format(CultureInfo.CurrentCulture, AppStrings.Status_SaveFailed, ex.Message);

    private sealed class SheetChangedException : IOException
    {
        public SheetChangedException()
            : base(AppStrings.Status_SheetChanged)
        {
        }
    }

    private static void DeleteQuietly(string? file)
    {
        try
        {
            if (file != null && File.Exists(file))
            {
                File.Delete(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            App.Log(ex);
        }
    }

    // ---------- search every sheet ----------

    private readonly TextBox everySearch = new() { PlaceholderText = AppStrings.SearchAll_Placeholder, Margin = new Thickness(16, 4, 16, 8), MinHeight = 48, VerticalContentAlignment = VerticalAlignment.Center };

    private readonly StackPanel searchResults = new() { Margin = new Thickness(16, 0, 16, 0) };

    private bool searchWired;

    private Control SearchPage()
    {
        if (!this.searchWired)
        {
            this.searchWired = true;
            // Styled as the capture line: flat, a soft fill, no Fluent focus colours that turn it black in the dark.
            this.everySearch.Flat();
            this.everySearch.Res(TextBox.BackgroundProperty, "fill-100");
            this.everySearch.CornerRadius = new CornerRadius(24);
            this.everySearch.Padding = new Thickness(16, 0);
            this.everySearch.FontSize = MobileUi.Native(16);
            this.everySearch.TextChanged += (_, _) => this.FillResults();
            this.everySearch.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    // Done on the keyboard: the results stay, the keyboard goes.
                    this.Focus();
                    e.Handled = true;
                }
            };
        }

        this.searchResults.Margin = new Thickness(16, 0, 16, MobileUi.BarRoom);
        this.FillResults();
        DockPanel page = new();
        if (this.everySearch.Parent is Panel old)
        {
            old.Children.Remove(this.everySearch);
        }

        DockPanel.SetDock(this.everySearch, Dock.Top);
        page.Children.Add(this.everySearch);
        if (this.searchResults.Parent is ScrollViewer was)
        {
            was.Content = null;
        }

        page.Children.Add(new ScrollViewer { Content = this.searchResults, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });
        Dispatcher.UIThread.Post(() => this.everySearch.Focus(), DispatcherPriority.Background);
        return page;
    }

    private void FillResults()
    {
        this.searchResults.Children.Clear();
        string query = (this.everySearch.Text ?? string.Empty).Trim();
        string[] words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            this.searchResults.Children.Add(MobileUi.Text(AppStrings.SearchAll_Hint, 15, "text-200").Also(static t => t.Margin = new Thickness(4, 16, 0, 0)));
            return;
        }

        int shown = 0;
        foreach (HomeSheet s in this.HomeSheets())
        {
            List<TodoTask> found = s.Doc.AllTasks().Where(t => words.All(w => t.Text.Contains(w, StringComparison.CurrentCultureIgnoreCase))).Take(100).ToList();
            if (found.Count == 0)
            {
                continue;
            }

            this.searchResults.Children.Add(MobileUi.SectionLabel(s.Title + " · " + found.Count.ToString(CultureInfo.CurrentCulture)));
            foreach (TodoTask task in found)
            {
                this.searchResults.Children.Add(this.ResultRow(s, task));
            }

            shown += found.Count;
        }

        if (shown == 0)
        {
            this.searchResults.Children.Add(MobileUi.Text(AppStrings.Empty_Filter, 15, "text-200").Also(static t => t.Margin = new Thickness(4, 16, 0, 0)));
        }
    }

    private Control ResultRow(HomeSheet s, TodoTask task)
    {
        // The circle checks the line where it is, as in the list; the rest of the row goes to it in its sheet.
        Grid outer = new() { ColumnDefinitions = new ColumnDefinitions("48,*") };
        Border circle = MobileTasks.Circle(task, 20);
        circle.HorizontalAlignment = HorizontalAlignment.Center;
        circle.VerticalAlignment = VerticalAlignment.Center;
        Button check = Ghost(circle, () => this.ToggleFromSearch(s, task));
        check.Focusable = false;
        check.MinHeight = 48;
        check.Padding = new Thickness(0);
        Avalonia.Automation.AutomationProperties.SetName(check, TaskRowText.Title(task));
        outer.Children.Add(check);
        Grid row = new() { MinHeight = 48 };
        StackPanel words = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 8) };
        TextBlock title = MobileUi.Text(TaskRowText.Title(task), 15, task.IsClosed ? "text-100" : "text-400");
        title.TextWrapping = TextWrapping.Wrap;
        title.MaxLines = 2;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        words.Children.Add(title);
        if (s.Outline.LastOrDefault(e => e.Line < task.Line) is { } section)
        {
            words.Children.Add(MobileUi.Text(section.Name, 12.5, "text-200"));
        }

        row.Children.Add(words);
        Button button = Ghost(row, () => this.OpenAtTask(s.Name, task));
        button.Padding = new Thickness(4, 0);
        Grid.SetColumn(button, 1);
        outer.Children.Add(button);
        return outer;
    }

    // A result's circle: done or open again in its own sheet, open or not, with Undo on the toast.
    private void ToggleFromSearch(HomeSheet s, TodoTask task)
    {
        if (s.Name == this.CurrentLocal())
        {
            this.edits.ToggleDone(task);
        }
        else
        {
            string path = Path.Combine(MobileSettings.SheetsFolder, s.Name);
            try
            {
                TodoTask? found = null;
                (string before, string after)? changed = ChangeClosed(path, doc =>
                {
                    found = doc.AllTasks().Where(t => t.Text == task.Text && t.Char == task.Char).OrderBy(t => Math.Abs(t.Line - task.Line)).FirstOrDefault();
                    return found == null ? null : string.Join(doc.Eol, TodoActions.ToggleDone(doc, found, this.settings.Me, DateTime.Now));
                });
                if (changed is not (string before, string after) || found is not { } now)
                {
                    // Gone from the sheet since the search: the results show it as it is now.
                    this.FillResults();
                    return;
                }

                this.sync.Edited();
                string done = string.Format(CultureInfo.CurrentCulture, now.IsClosed ? AppStrings.Toast_Reopened : AppStrings.Toast_Done, TaskRowText.Title(now));
                this.ShowToast(done, () =>
                {
                    this.UndoAdd(path, before, after, null);
                    this.FillResults();
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException || MobilePlatform.IsError(ex))
            {
                this.ShowToast(SaveProblem(ex), undo: false);
                return;
            }
        }

        this.FillResults();
        this.RefreshHome();
    }
}

internal static class ControlExtensions
{
    // Sets a property inline, where a control is built in an expression.
    public static T Also<T>(this T control, Action<T> set)
    {
        set(control);
        return control;
    }
}
