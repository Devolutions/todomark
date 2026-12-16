namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using global::Avalonia;
using global::Avalonia.Automation;
using global::Avalonia.Controls;
using global::Avalonia.Controls.Primitives;
using global::Avalonia.Input;
using global::Avalonia.Layout;
using global::Avalonia.Media;

// What the host keeps for itself, never in a sheet: the settings window shows it under "This app", beside the sheet's.
public interface ITodoAppSettings
{
    // System, Light or Dark.
    string Theme { get; set; }


    string Me { get; set; }

    bool Autosave { get; set; }

    bool CloseToTray { get; set; }

    bool MinimizeToTray { get; set; }

    // "app" when StartWithWindows below switches it, "windows" when Windows' own startup settings do (the MSIX),
    // "none" where there is no such thing.
    string StartupMode { get; }

    bool StartWithWindows { get; set; }

    // The system-wide quick-add shortcut as TodoHotKey reads it; empty for none.
    string QuickAddHotKey { get; set; }

    bool CheckForUpdates { get; set; }
}

// One window for every setting, split by who it applies to: the top of the navigation is saved in the sheet's header
// (everyone who opens the file gets it), the bottom is this app on this computer. Each sheet setting shows the header
// line it writes, so the file format is learned by using the window. Returns the new header lines as text, or null when
// the sheet's settings did not change; app settings are applied on Save.
public sealed class TodoSettingsWindow : Window
{
    // Set by the host at startup; without it the window shows only the sheet's settings.
    public static ITodoAppSettings? App { get; set; }

    private static readonly FontFamily Mono = new(TodoAppearance.DefaultFont);

    private readonly List<string> original;

    private readonly string? sheetPath;

    private readonly string sheetName;

    private readonly ListBox nav = new() { Classes = { "nav" }, Background = Brushes.Transparent, Margin = new Thickness(8, 12, 8, 12) };

    private readonly ContentControl content = new();

    private readonly TextBlock changes = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };

    private readonly Button rawLink = LinkButton(string.Empty, 13);

    private readonly List<Action> refreshers = [];

    private List<string> lines;

    private Page? page;

    // The page the text editor was opened from, to go back to.
    private Page? beforeRaw;

    private TextBox? rawBox;

    // App settings chosen in the window, applied on Save.
    private string theme;

    private string me;

    private bool autosave;

    private bool closeToTray;

    private bool minimizeToTray;

    private string quickAddHotKey = TodoHotKey.Default;

    private bool startWithWindows;

    private bool checkForUpdates;

    private bool wordWrap = TodoAppearance.WordWrap;

    private string font = TodoAppearance.Font;

    private double fontSize = TodoAppearance.FontSize;

    private readonly Dictionary<string, string?> colors = TodoAppearance.Kinds.ToDictionary(k => k.Key, k => TodoAppearance.CustomColors.TryGetValue(k.Key, out string? hex) ? hex : null);

    private sealed record Page(string Name, string Icon, Func<Control> Build, Func<int?>? Count = null, bool Raw = false);

    public TodoSettingsWindow(IReadOnlyList<string> header, string? sheetPath)
    {
        this.original = [.. header];
        this.lines = [.. header];
        this.sheetPath = sheetPath;
        this.sheetName = sheetPath == null ? "this sheet" : Path.GetFileName(sheetPath);
        this.theme = App?.Theme ?? "System";
        this.me = App?.Me ?? "me";
        this.autosave = App?.Autosave ?? true;
        this.closeToTray = App?.CloseToTray ?? true;
        this.minimizeToTray = App?.MinimizeToTray ?? true;
        this.quickAddHotKey = App?.QuickAddHotKey ?? TodoHotKey.Default;
        this.startWithWindows = App?.StartWithWindows ?? false;
        this.checkForUpdates = App?.CheckForUpdates ?? true;

        this.Title = "Settings";
        this.Width = 900;
        this.Height = 620;
        this.MinWidth = 700;
        this.MinHeight = 440;
        this.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.ShowInTaskbar = false;

        // The list's surface: without it a dark theme shows the platform's black.
        Res(this, BackgroundProperty, "fill-100");

        this.BuildNav();

        Border side = new() { Width = 220, BorderThickness = new Thickness(0, 0, 1, 0), Child = new ScrollViewer { Content = this.nav } };
        Res(side, Border.BackgroundProperty, "fill-300");
        Res(side, Border.BorderBrushProperty, "border-200");

        ScrollViewer scroll = new() { Content = this.content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

        Grid body = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        body.Children.Add(side);
        Grid.SetColumn(scroll, 1);
        body.Children.Add(scroll);

        Button save = new() { Content = "Save", IsDefault = true, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, Classes = { "accent" } };
        save.Click += (_, _) => this.Save();
        Button cancel = new() { Content = "Cancel", IsCancel = true, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        cancel.Click += (_, _) => this.Close(null);
        this.rawLink.Click += (_, _) =>
        {
            if (this.page?.Raw == true)
            {
                this.ShowPage(this.beforeRaw ?? this.nav.Items.OfType<ListBoxItem>().Select(i => i.Tag).OfType<Page>().First());
            }
            else
            {
                this.beforeRaw = this.page;
                this.ShowPage(new Page("Header as text", "raw", this.RawEditor, Raw: true));
            }
        };
        Res(this.changes, TextBlock.ForegroundProperty, "text-300");

        StackPanel left = new() { Orientation = Orientation.Horizontal, Spacing = 16, VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(this.rawLink);
        left.Children.Add(this.changes);
        Grid footer = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(16, 10) };
        footer.Children.Add(left);
        StackPanel buttons = TodoDialogButtons.Row(save, cancel);
        buttons.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(buttons, 1);
        footer.Children.Add(buttons);
        Border foot = new() { BorderThickness = new Thickness(0, 1, 0, 0), Child = footer };
        Res(foot, Border.BorderBrushProperty, "border-200");

        DockPanel root = new();
        DockPanel.SetDock(foot, Dock.Bottom);
        root.Children.Add(foot);
        root.Children.Add(body);
        this.Content = root;

        this.KeyDown += (_, e) =>
        {
            if (e.Key == Key.S && e.KeyModifiers == TodoKeys.Command)
            {
                this.Save();
                e.Handled = true;
            }
        };
    }

    // Opens on a page by name ("Statuses"), the first one by default.
    public string? StartPage { get; init; }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        Page first = this.nav.Items.OfType<ListBoxItem>().Select(i => i.Tag).OfType<Page>().FirstOrDefault(p => p.Name == this.StartPage)
            ?? this.nav.Items.OfType<ListBoxItem>().Select(i => i.Tag).OfType<Page>().First();
        this.ShowPage(first);
    }

    // ---------- navigation ----------

    private void BuildNav()
    {
        this.AddNavHeader("This sheet", this.sheetName, mono: true);
        this.AddNavPage(new Page("Adding tasks", "plus", this.AddingPage));
        this.AddNavPage(new Page("Closed tasks", "check", this.ClosedPage));
        this.AddNavPage(new Page("Archive & images", "open", this.FilesPage));
        this.AddNavPage(new Page("Board & calendar", "board", this.BoardPage));
        this.AddNavPage(new Page("Statuses", "list", this.StatusesPage, () => TodoHeaderLines.Parse(this.lines).Statuses.Count));
        this.AddNavPage(new Page("Saved views", "view", this.ViewsPage, () => TodoHeaderLines.Parse(this.lines).Views.Count));
        this.AddNavPage(new Page("From other tools", "raw", this.ForeignPage, () => TodoHeaderLines.Foreign(this.lines).Count));
        if (App != null)
        {
            this.AddNavHeader("This app", "Just you, on this computer", mono: false);
            this.AddNavPage(new Page("Appearance", "theme", this.AppearancePage));
            this.AddNavPage(new Page("Behaviour", "settings", this.BehaviourPage));
        }

        this.nav.SelectionChanged += (_, _) =>
        {
            if (this.nav.SelectedItem is ListBoxItem { Tag: Page p } && !ReferenceEquals(p, this.page))
            {
                this.ShowPage(p);
            }
        };
    }

    private void AddNavHeader(string title, string sub, bool mono)
    {
        StackPanel panel = new() { Margin = new Thickness(0, this.nav.Items.Count == 0 ? 0 : 14, 0, 2) };
        TextBlock head = new() { Text = title.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeight.Bold };
        Res(head, TextBlock.ForegroundProperty, "text-300");
        TextBlock subText = new() { Text = sub, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, FontFamily = mono ? Mono : FontFamily.Default };
        Res(subText, TextBlock.ForegroundProperty, "text-200");
        panel.Children.Add(head);
        panel.Children.Add(subText);
        this.nav.Items.Add(new ListBoxItem { Content = panel, IsEnabled = false, Focusable = false, MinHeight = 0, Padding = new Thickness(10, 4) });
    }

    private void AddNavPage(Page p)
    {
        Grid row = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        row.Children.Add(new TodoIcon { Kind = p.Icon, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
        TextBlock name = new() { Text = p.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        Grid.SetColumn(name, 1);
        row.Children.Add(name);
        if (p.Count != null)
        {
            TextBlock count = new() { FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            Res(count, TextBlock.ForegroundProperty, "text-300");
            Grid.SetColumn(count, 2);
            row.Children.Add(count);
            this.refreshers.Add(() => count.Text = p.Count() is > 0 and int n ? n.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty);
        }

        this.nav.Items.Add(new ListBoxItem { Content = row, Tag = p, HorizontalContentAlignment = HorizontalAlignment.Stretch, [AutomationProperties.NameProperty] = p.Name });
    }

    private void ShowPage(Page p)
    {
        // Leaving the text page takes what was typed there.
        if (this.page?.Raw == true && this.rawBox != null)
        {
            this.lines = SplitLines(this.rawBox.Text);
            this.rawBox = null;
        }

        this.page = p;
        this.nav.SelectedItem = this.nav.Items.OfType<ListBoxItem>().FirstOrDefault(i => ReferenceEquals(i.Tag, p));
        this.pageRefreshers.Clear();
        StackPanel panel = new() { Margin = new Thickness(28, 20, 28, 24) };
        panel.Children.Add(new TextBlock { Text = p.Name, FontSize = 20, FontWeight = FontWeight.Bold });
        panel.Children.Add(p.Build());
        this.content.Content = panel;
        this.rawLink.Content = p.Raw ? "Back to the settings" : "Edit header as text…";
        this.Refresh();
    }

    private void Rebuild() => this.ShowPage(this.page!);

    private readonly List<Action> pageRefreshers = [];

    private void Refresh()
    {
        foreach (Action refresh in this.refreshers.Concat(this.pageRefreshers))
        {
            refresh();
        }

        int n = TodoHeaderLines.Changes(this.original, this.CurrentLines());
        this.changes.Text = n == 0 ? "No change to " + this.sheetName : n + (n == 1 ? " line changes in " : " lines change in ") + this.sheetName;
    }

    private List<string> CurrentLines() => this.page?.Raw == true && this.rawBox != null ? SplitLines(this.rawBox.Text) : this.lines;

    private void Change(List<string> next)
    {
        this.lines = next;
        this.Refresh();
    }

    private void Save()
    {
        List<string> result = this.CurrentLines();
        if (App != null)
        {
            App.Theme = this.theme;
            App.Me = string.IsNullOrWhiteSpace(this.me) ? "me" : this.me.Trim();
            App.Autosave = this.autosave;
            App.CloseToTray = this.closeToTray;
            App.MinimizeToTray = this.minimizeToTray;

            if (App.StartupMode == "app")
            {
                App.StartWithWindows = this.startWithWindows;
            }

            // Text that is not a shortcut keeps the one in use.
            if (string.IsNullOrWhiteSpace(this.quickAddHotKey) || TodoHotKey.TryParse(this.quickAddHotKey, out _))
            {
                App.QuickAddHotKey = this.quickAddHotKey.Trim();
            }
            App.CheckForUpdates = this.checkForUpdates;
            TodoAppearance.Load(this.fontSize, this.colors.Where(static c => c.Value != null).ToDictionary(static c => c.Key, static c => c.Value!), this.font, this.wordWrap);
        }

        this.Close(TodoHeaderLines.Changes(this.original, result) == 0 && result.Count == this.original.Count ? null : string.Join("\n", result));
    }

    private static List<string> SplitLines(string? text)
    {
        List<string> result = (text ?? string.Empty).Replace("\r\n", "\n").Split('\n').Select(static l => l.TrimEnd()).ToList();
        while (result.Count > 0 && result[^1].Length == 0)
        {
            result.RemoveAt(result.Count - 1);
        }

        return result;
    }

    // ---------- sheet pages ----------

    private Control AddingPage()
    {
        StackPanel p = NewPage(this.SheetScope("Everyone who opens " + this.sheetName + " gets these, in any Todomark tool."));
        p.Children.Add(this.TextRow(TodoSettings.Inbox, "Inbox section", "Where quick add, agents and other apps append new tasks. Created at the end when missing."));
        p.Children.Add(this.ChoiceRow(TodoSettings.Enter, "Enter on a task", "Adds a task below, or a line break inside the task.", ("new-task", "New task"), ("newline", "Line break")));
        p.Children.Add(this.ChoiceRow(TodoSettings.Indent, "Subtask indent", "What one level of indent is written as. Readers accept any.", ("4", "4 spaces"), ("2", "2 spaces"), ("tab", "Tab")));
        p.Children.Add(this.SwitchRow(TodoSettings.TypedDates, "Typed dates", "Turn a trailing phrase like “friday” or “dec 20” into a due date when the caret leaves the line."));
        return p;
    }

    private Control ClosedPage()
    {
        StackPanel p = NewPage(this.SheetScope("Everyone who opens " + this.sheetName + " gets these, in any Todomark tool."));
        p.Children.Add(this.ChoiceRow(TodoSettings.Done, "When a task is closed", "Leave it where it is, or move it to a Done section, stamped @done and @from.", ("in-place", "Leave in place"), ("bottom", "Move to Done section")));
        p.Children.Add(this.TextRow(TodoSettings.DoneSection, "Done section", "The section closed tasks move to."));
        p.Children.Add(this.SwitchRow(TodoSettings.HideDone, "Hide closed tasks", "Closed tasks stay in the file but are hidden in lists."));
        p.Children.Add(this.SwitchRow(TodoSettings.DoneNote, "Add a done note", "Writes a dated note under a task when it is closed, signed with your name (This app › Behaviour)."));
        p.Children.Add(this.SwitchRow(TodoSettings.CleanDay, "Clean old @day tags", "Remove @day tags older than today when the sheet opens. Off by default: an old @day records when a task was planned."));
        return p;
    }

    private Control FilesPage()
    {
        StackPanel p = NewPage(this.SheetScope("Paths are relative to the sheet, so they work on every computer."));
        p.Children.Add(this.ImagesRow());
        p.Children.Add(this.TextRow(TodoSettings.Archive, "Archive file", "Where closed tasks are archived. Empty: the sheet's name with .archive before the extension.", mono: true, placeholder: "Sheet name + .archive"));
        p.Children.Add(this.ChoiceRow(TodoSettings.ArchiveAfter, "Archive automatically", "Move closed tasks to the archive once they have been closed that long.", ("off", "Off"), ("7d", "After 7 days"), ("30d", "30 days")));
        return p;
    }

    private Control BoardPage()
    {
        StackPanel p = NewPage(this.SheetScope("Everyone who opens " + this.sheetName + " gets these, in any Todomark tool."));
        p.Children.Add(this.ChoiceRow(TodoSettings.Lanes, "Board lanes", "How the Board groups tasks by default. A tag lane is written as tag:name.", ("state", "State"), ("section", "Section"), ("category", "Category")));
        p.Children.Add(this.ChoiceRow(TodoSettings.WeekStart, "Week starts on", "Used by @every=week, typed dates and week due dates.", ("monday", "Monday"), ("sunday", "Sunday")));
        return p;
    }

    private Control ImagesRow()
    {
        string stem = this.sheetPath == null ? "Sheet" : TodoImages.SheetStem(this.sheetPath);
        string folder = stem + ".assets";
        string? value = TodoHeaderLines.Value(this.lines, TodoSettings.Images);
        StackPanel choices = new() { Spacing = 6, Margin = new Thickness(0, 8, 0, 0) };
        TextBox sub = new() { Width = 160, FontFamily = Mono, FontSize = 12, Text = value is { Length: > 0 } and not "." ? value : "images", VerticalAlignment = VerticalAlignment.Center };

        RadioButton Choice(string title, string detail, string? setting, Control? extra = null)
        {
            StackPanel text = new();
            text.Children.Add(new TextBlock { Text = title });
            TextBlock small = new() { Text = detail, FontSize = 12, TextWrapping = TextWrapping.Wrap };
            Res(small, TextBlock.ForegroundProperty, "text-300");
            text.Children.Add(small);

            // The field goes under its option's text: beside a two-line option it could line up with neither line.
            if (extra != null)
            {
                extra.HorizontalAlignment = HorizontalAlignment.Left;
                extra.Margin = new Thickness(0, 6, 0, 2);
                text.Children.Add(extra);
            }

            bool isChecked = setting == null ? value is null or "" : setting == "." ? value == "." : value is { Length: > 0 } and not ".";
            RadioButton radio = new() { GroupName = "images", Content = text, IsChecked = isChecked, Margin = new Thickness(0, 2) };
            radio.IsCheckedChanged += (_, _) =>
            {
                if (radio.IsChecked == true)
                {
                    this.Change(TodoHeaderLines.Set(this.lines, TodoSettings.Images, setting == "*" ? sub.Text : setting));
                }
            };
            return radio;
        }

        RadioButton custom = Choice("Subfolder named", "Shared by every sheet in that folder that uses the same name.", "*", sub);
        choices.Children.Add(Choice("Folder beside the sheet (default)", folder + ", named after the sheet.", null));
        choices.Children.Add(Choice("Same folder as the sheet", "Images sit next to " + this.sheetName + ".", "."));
        choices.Children.Add(custom);
        sub.TextChanged += (_, _) =>
        {
            if (custom.IsChecked == true && !string.IsNullOrWhiteSpace(sub.Text) && sub.Text.Trim() != ".")
            {
                this.Change(TodoHeaderLines.Set(this.lines, TodoSettings.Images, sub.Text.Trim()));
            }
        };

        TextBlock next = new() { FontFamily = Mono, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        Res(next, TextBlock.ForegroundProperty, "text-300");
        this.pageRefreshers.Add(() =>
        {
            if (this.sheetPath == null)
            {
                next.Text = "Save the sheet first: a pasted image is saved next to it.";
                return;
            }

            TodoDocument doc = TodoParser.Parse(string.Join("\n", ["---", .. this.lines, "---"]));
            next.Text = "Next paste: " + TodoImages.PastePath(doc, this.sheetPath, DateTime.Now, File.Exists).FullPath;
        });

        StackPanel extraPanel = new();
        extraPanel.Children.Add(choices);
        extraPanel.Children.Add(next);
        return this.Row("Pasted images", "Where an image you paste into a task is saved. The task links to it.", null, TodoSettings.Images, extraPanel);
    }

    private Control StatusesPage()
    {
        TodoHeader header = TodoHeaderLines.Parse(this.lines);
        StackPanel p = NewPage(this.SheetScope("The character in a task's box, its name, and its kind."));
        p.Children.Add(Sub("Added or renamed in this sheet"));
        WrapPanel custom = new() { Margin = new Thickness(0, 6, 0, 4) };
        foreach (TodoStatus s in header.Statuses)
        {
            Button remove = new() { Content = "×", Classes = { "ghost" }, Padding = new Thickness(4, 0), Cursor = new Cursor(StandardCursorType.Hand), [ToolTip.TipProperty] = "Remove this status line", [AutomationProperties.NameProperty] = "Remove " + s.Name };
            char c = s.Char;
            remove.Click += (_, _) =>
            {
                this.Change(TodoHeaderLines.RemoveStatus(this.lines, c));
                this.Rebuild();
            };
            custom.Children.Add(this.StatusChip(s, remove, builtin: false));
        }

        Button add = new() { Content = "+ Add status", Margin = new Thickness(0, 0, 8, 8), Cursor = new Cursor(StandardCursorType.Hand) };
        add.Click += (_, _) => this.ShowStatusEditor(add, null);
        custom.Children.Add(add);
        p.Children.Add(custom);

        foreach (TodoStatus s in header.Statuses)
        {
            p.Children.Add(Code("status " + s.Char + " " + s.Name + " " + s.Kind.ToString().ToLowerInvariant(), set: true, margin: new Thickness(0, 2)));
        }

        p.Children.Add(Sub("Built in, valid in every sheet"));
        WrapPanel builtin = new() { Margin = new Thickness(0, 6, 0, 4) };
        foreach (TodoStatus s in TodoParser.BuiltinStatuses.Where(b => header.Statuses.All(h => h.Char != b.Char)))
        {
            Button chip = new() { Content = this.StatusChip(s, null, builtin: true), Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Margin = new Thickness(0), Cursor = new Cursor(StandardCursorType.Hand), [ToolTip.TipProperty] = "Rename it in this sheet" };
            TodoStatus status = s;
            chip.Click += (_, _) => this.ShowStatusEditor(chip, status);
            builtin.Children.Add(chip);
        }

        p.Children.Add(builtin);
        p.Children.Add(Note("Click a built-in status to rename it in this sheet: it then moves up and writes its own status line. A letter or a digit only works as a status once declared here."));
        return p;
    }

    private Control StatusChip(TodoStatus s, Control? trailing, bool builtin)
    {
        StackPanel row = new() { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        Border box = new() { CornerRadius = new CornerRadius(4), Padding = new Thickness(4, 1), Child = new TextBlock { Text = "[" + s.Char + "]", FontFamily = Mono, FontSize = 12 } };
        Res(box, Border.BackgroundProperty, "fill-200");
        row.Children.Add(box);
        row.Children.Add(new TextBlock { Text = s.Name, VerticalAlignment = VerticalAlignment.Center });
        (string fore, string back) = s.Kind switch
        {
            TodoStatusKind.Open => ("text-brand", "accent-brand-100"),
            TodoStatusKind.Active => ("accent-warning-500", "accent-warning-100"),
            _ => ("accent-success-500", "accent-success-100"),
        };
        TextBlock kindText = new() { Text = s.Kind.ToString().ToLowerInvariant(), FontSize = 11 };
        Res(kindText, TextBlock.ForegroundProperty, fore);
        Border kind = new() { CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center, Child = kindText };
        Res(kind, Border.BackgroundProperty, back);
        row.Children.Add(kind);
        if (trailing != null)
        {
            row.Children.Add(trailing);
        }

        Border chip = new() { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(8, 5), Margin = new Thickness(0, 0, 8, 8), Child = row };
        Res(chip, Border.BorderBrushProperty, builtin ? "border-200" : "accent-brand-200");
        Res(chip, Border.BackgroundProperty, builtin ? "fill-200" : "fill-100");
        return chip;
    }

    // A small form under the button: character, name and kind. A built-in status comes pre-filled, to rename it.
    private void ShowStatusEditor(Control anchor, TodoStatus? from)
    {
        TextBox c = new() { Text = from?.Char.ToString() ?? string.Empty, MaxLength = 1, Width = 44, FontFamily = Mono, HorizontalContentAlignment = HorizontalAlignment.Center, IsReadOnly = from != null, PlaceholderText = "!", [AutomationProperties.NameProperty] = "Box character" };
        TextBox name = new() { Text = from?.Name ?? string.Empty, Width = 160, PlaceholderText = "blocked", [AutomationProperties.NameProperty] = "Status name" };
        ComboBox kind = new() { ItemsSource = new[] { "open", "active", "closed" }, SelectedItem = (from?.Kind ?? TodoStatusKind.Active).ToString().ToLowerInvariant(), Width = 110, [AutomationProperties.NameProperty] = "Kind" };
        TextBlock error = new() { FontSize = 12, IsVisible = false };
        Res(error, TextBlock.ForegroundProperty, "accent-warning-500");
        Button ok = new() { Content = from == null ? "Add" : "Rename", Classes = { "accent" }, IsDefault = true };
        Flyout flyout = new() { Placement = PlacementMode.BottomEdgeAlignedLeft };
        ok.Click += (_, _) =>
        {
            string n = (name.Text ?? string.Empty).Trim().Replace(' ', '-');
            string ch = c.Text ?? string.Empty;
            if (ch.Length != 1 || ch is " " or "]" or "[" || n.Length == 0)
            {
                error.Text = ch.Length != 1 || ch is " " or "]" or "[" ? "Pick one character other than a space or a bracket." : "Give the status a name.";
                error.IsVisible = true;
                return;
            }

            flyout.Hide();
            this.Change(TodoHeaderLines.SetStatus(this.lines, ch[0], n, Enum.Parse<TodoStatusKind>((string)kind.SelectedItem!, true)));
            this.Rebuild();
        };

        StackPanel fields = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
        fields.Children.Add(c);
        fields.Children.Add(name);
        fields.Children.Add(kind);
        fields.Children.Add(ok);
        StackPanel form = new() { Spacing = 6 };
        form.Children.Add(new TextBlock { Text = from == null ? "Box character, name and kind" : "New name for [" + from.Char + "] in this sheet", FontSize = 12 });
        form.Children.Add(fields);
        form.Children.Add(error);
        flyout.Content = form;
        flyout.ShowAt(anchor);
        (from == null ? c : name).Focus();
    }

    private Control ViewsPage()
    {
        TodoHeader header = TodoHeaderLines.Parse(this.lines);
        StackPanel p = NewPage(this.SheetScope("Shown in the side panel, in this order. Uses the search syntax."));
        StackPanel list = new() { Spacing = 0, Margin = new Thickness(0, 6, 0, 0) };
        for (int i = 0; i < header.Views.Count; i++)
        {
            list.Children.Add(this.ViewRow(header.Views[i], i == 0, i == header.Views.Count - 1));
        }

        if (header.Views.Count == 0)
        {
            list.Children.Add(Note("No saved views yet. Add one below, or click a tag in a task and pin it from the side panel."));
        }

        p.Children.Add(list);

        TextBox name = new() { Width = 140, PlaceholderText = "Waiting", [AutomationProperties.NameProperty] = "New view name" };
        TextBox query = new() { MinWidth = 220, FontFamily = Mono, FontSize = 12, PlaceholderText = "[>] | @waiting", [AutomationProperties.NameProperty] = "New view query" };
        Button add = new() { Content = "+ Add view" };
        TextBlock error = new() { FontSize = 12, IsVisible = false, VerticalAlignment = VerticalAlignment.Center };
        Res(error, TextBlock.ForegroundProperty, "accent-warning-500");
        add.Click += (_, _) =>
        {
            if (TodoHeaderLines.SetView(this.lines, null, name.Text ?? string.Empty, query.Text ?? string.Empty) is { } next)
            {
                this.Change(next);
                this.Rebuild();
            }
            else
            {
                error.Text = string.IsNullOrWhiteSpace(name.Text) || string.IsNullOrWhiteSpace(query.Text) ? "Give the view a name and a query." : "A view already has that name.";
                error.IsVisible = true;
            }
        };

        StackPanel form = new() { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 14, 0, 0) };
        form.Children.Add(name);
        form.Children.Add(query);
        form.Children.Add(add);
        form.Children.Add(error);
        p.Children.Add(form);
        return p;
    }

    private Control ViewRow(TodoSavedView view, bool first, bool last)
    {
        string current = view.Name;
        TextBox name = new() { Text = view.Name, Width = 140, FontWeight = FontWeight.Bold, [AutomationProperties.NameProperty] = "View name" };
        TextBox query = new() { Text = view.Query, FontFamily = Mono, FontSize = 12, [AutomationProperties.NameProperty] = "View query" };
        TextBlock code = Code("view " + view.Name + " = " + view.Query, set: true, margin: new Thickness(0, 4, 0, 0));

        void Commit()
        {
            if (TodoHeaderLines.SetView(this.lines, current, name.Text ?? string.Empty, query.Text ?? string.Empty) is { } next)
            {
                current = (name.Text ?? string.Empty).Replace(" = ", " ").Trim();
                code.Text = "view " + current + " = " + (query.Text ?? string.Empty).Trim();
                this.Change(next);
            }
        }

        name.LostFocus += (_, _) => Commit();
        query.LostFocus += (_, _) => Commit();

        Button up = SmallButton("↑", "Move up", !first);
        up.Click += (_, _) =>
        {
            this.Change(TodoHeaderLines.MoveView(this.lines, current, -1));
            this.Rebuild();
        };
        Button down = SmallButton("↓", "Move down", !last);
        down.Click += (_, _) =>
        {
            this.Change(TodoHeaderLines.MoveView(this.lines, current, 1));
            this.Rebuild();
        };
        Button remove = SmallButton("×", "Remove this view", true);
        remove.Click += (_, _) =>
        {
            this.Change(TodoHeaderLines.RemoveView(this.lines, current));
            this.Rebuild();
        };

        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto"), ColumnSpacing = 8 };
        grid.Children.Add(name);
        Grid.SetColumn(query, 1);
        grid.Children.Add(query);
        Grid.SetColumn(up, 2);
        grid.Children.Add(up);
        Grid.SetColumn(down, 3);
        grid.Children.Add(down);
        Grid.SetColumn(remove, 4);
        grid.Children.Add(remove);

        StackPanel stack = new();
        stack.Children.Add(grid);
        stack.Children.Add(code);
        return Separated(stack, first);
    }

    private Control ForeignPage()
    {
        StackPanel p = NewPage(Scope("Kept as is", "accent-warning-500", "accent-warning-100", "Settings this app doesn't know, written by another editor or a newer version of Todomark."));
        List<TodoForeignLine> foreign = TodoHeaderLines.Foreign(this.lines);
        p.Children.Add(Note("Todomark never changes or removes these lines. They stay in the header, in the same place, for the tool that uses them."));
        if (foreign.Count == 0)
        {
            TextBlock none = new() { Text = "None in this sheet.", Margin = new Thickness(0, 8, 0, 0) };
            Res(none, TextBlock.ForegroundProperty, "text-300");
            p.Children.Add(none);
        }

        foreach (TodoForeignLine line in foreign)
        {
            int dot = line.Key.IndexOf('.');
            string who = dot > 0 ? "Prefix " + line.Key[..(dot + 1)] + ": another tool" : "No prefix: probably a newer Todomark draft";
            Grid top = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            top.Children.Add(new TextBlock { Text = line.Key, FontFamily = Mono, FontWeight = FontWeight.Bold });
            TextBlock whoText = new() { Text = who, FontSize = 12 };
            Res(whoText, TextBlock.ForegroundProperty, "text-300");
            Grid.SetColumn(whoText, 1);
            top.Children.Add(whoText);
            StackPanel card = new() { Spacing = 6 };
            card.Children.Add(top);
            card.Children.Add(new TextBox { Text = line.Line.Trim(), IsReadOnly = true, FontFamily = Mono, FontSize = 12 });
            TextBlock kept = new() { Text = dot > 0 ? "Kept as is: another tool uses it." : "Kept as is: a newer version may use it.", FontSize = 12 };
            Res(kept, TextBlock.ForegroundProperty, "accent-warning-500");
            card.Children.Add(kept);
            Border border = new() { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(12, 10), Margin = new Thickness(0, 8, 0, 0), Child = card };
            Res(border, Border.BorderBrushProperty, "accent-warning-500");
            Res(border, Border.BackgroundProperty, "accent-warning-100");
            p.Children.Add(border);
        }

        TextBlock hint = new() { Text = "To change or remove one, use Edit header as text below.", FontSize = 12, Margin = new Thickness(0, 10, 0, 0) };
        Res(hint, TextBlock.ForegroundProperty, "text-300");
        p.Children.Add(hint);
        return p;
    }

    private Control RawEditor()
    {
        StackPanel p = NewPage(this.SheetScope("The lines between the two --- at the top of " + this.sheetName + ". Other apps and AI agents read them too."));
        this.rawBox = new TextBox
        {
            Text = string.Join("\n", this.lines),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = Mono,
            FontSize = 13,
            MinHeight = 320,
            VerticalContentAlignment = VerticalAlignment.Top,
            PlaceholderText = "set inbox = Capture\nview Waiting = [>] | @waiting\nstatus ! blocked active",
            [AutomationProperties.NameProperty] = "Header lines",
        };
        this.rawBox.TextChanged += (_, _) => this.Refresh();
        p.Children.Add(this.rawBox);
        return p;
    }

    // ---------- app pages ----------

    private Control AppearancePage()
    {
        StackPanel p = NewPage(AppScope("Not saved in any sheet. Others who open your files keep their own."));
        p.Children.Add(this.AppChoice("Theme", null, () => this.theme, v => this.theme = v, ("System", "Match system"), ("Light", "Light"), ("Dark", "Dark")));

        p.Children.Add(this.AppChoice("Word wrap", "Wrap long tasks onto the next line, or keep one line per task and scroll sideways (Alt+Z).", () => this.wordWrap ? "on" : "off", v => this.wordWrap = v == "on", ("on", "Wrap"), ("off", "One line, scroll")));

        ComboBox fontBox = new() { MinWidth = 200, ItemsSource = TodoAppearance.Fonts.Select(static f => f.Name).ToList(), [AutomationProperties.NameProperty] = "Editor font" };
        int fontIndex = Array.FindIndex(TodoAppearance.Fonts, f => f.Family == this.font);
        fontBox.SelectedIndex = Math.Max(0, fontIndex);
        fontBox.SelectionChanged += (_, _) => this.font = TodoAppearance.Fonts[Math.Max(0, fontBox.SelectedIndex)].Family;
        p.Children.Add(this.Row("Editor font", "Monospace keeps columns lined up; a proportional font reads more like a note.", fontBox, null));

        TextBlock size = new() { MinWidth = 28, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Button smaller = new() { Content = "A−", [AutomationProperties.NameProperty] = "Smaller text" };
        Button bigger = new() { Content = "A+", [AutomationProperties.NameProperty] = "Bigger text" };
        void ShowSize() => size.Text = this.fontSize.ToString(System.Globalization.CultureInfo.InvariantCulture);
        smaller.Click += (_, _) =>
        {
            this.fontSize = Math.Max(TodoAppearance.MinFontSize, this.fontSize - 1);
            ShowSize();
        };
        bigger.Click += (_, _) =>
        {
            this.fontSize = Math.Min(TodoAppearance.MaxFontSize, this.fontSize + 1);
            ShowSize();
        };
        ShowSize();
        StackPanel sizer = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
        sizer.Children.Add(smaller);
        sizer.Children.Add(size);
        sizer.Children.Add(bigger);
        p.Children.Add(this.Row("Text size", "Also Ctrl+wheel in the editor; Ctrl+0 resets to " + TodoAppearance.DefaultFontSize + ".", sizer, null));

        StackPanel badges = new() { Spacing = 6, Margin = new Thickness(0, 8, 0, 0) };
        foreach ((string key, string label) in TodoAppearance.Kinds)
        {
            List<string> names = ["Theme colour", .. TodoAppearance.Swatches.Select(static s => s.Name)];
            ComboBox pick = new() { ItemsSource = names, MinWidth = 150, [AutomationProperties.NameProperty] = label + " colour" };
            int at = Array.FindIndex(TodoAppearance.Swatches, s => string.Equals(s.Hex, this.colors[key], StringComparison.OrdinalIgnoreCase));
            pick.SelectedIndex = at + 1;
            string kind = key;
            pick.SelectionChanged += (_, _) => this.colors[kind] = pick.SelectedIndex <= 0 ? null : TodoAppearance.Swatches[pick.SelectedIndex - 1].Hex;
            Grid line = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            line.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(pick, 1);
            line.Children.Add(pick);
            badges.Children.Add(line);
        }

        p.Children.Add(this.Row("Badge colours", "The colour of the badges for each kind of detail in a task.", null, null, badges));
        return p;
    }

    private Control BehaviourPage()
    {
        StackPanel p = NewPage(AppScope("Not saved in any sheet."));
        TextBox name = new() { Text = this.me, Width = 200, [AutomationProperties.NameProperty] = "Your name" };
        name.TextChanged += (_, _) => this.me = name.Text ?? string.Empty;
        p.Children.Add(this.Row("Your name", "What #me means in searches, and who signs done notes.", name, null));
        p.Children.Add(this.AppSwitch("Autosave", "Save a moment after each change. Off, only Save (Ctrl+S) writes the file.", () => this.autosave, v => this.autosave = v));
        p.Children.Add(this.AppSwitch("Keep running in the tray", "Closing the window keeps Todomark in the notification area, so quick add stays available.", () => this.closeToTray, v => this.closeToTray = v));

        // The taskbar is Windows': on a Mac a minimized window belongs in the Dock, and Linux trays are not always shown.
        if (OperatingSystem.IsWindows())
        {
            p.Children.Add(this.AppSwitch("Minimize to the tray", "Minimizing the window leaves only the tray icon, not a taskbar button. Click the icon twice to bring it back.", () => this.minimizeToTray, v => this.minimizeToTray = v));

            if (App?.StartupMode == "app")
            {
                p.Children.Add(this.AppSwitch("Start with Windows", "Todomark starts in the tray when you sign in, so quick add and reminders are there without opening it.", () => this.startWithWindows, v => this.startWithWindows = v));
            }
            else if (App?.StartupMode == "windows")
            {
                // This package cannot switch it itself: Windows lists Todomark with the other startup apps.
                Button open = new() { Content = "Startup apps…", [AutomationProperties.NameProperty] = "Open Windows startup apps" };
                open.Click += async (_, _) => await this.Launcher.LaunchUriAsync(new Uri("ms-settings:startupapps"));
                p.Children.Add(this.Row("Start with Windows", "Turn Todomark on in Windows' startup apps to have it in the tray when you sign in.", open, null));
            }

            // Typed, not captured: pressing a shortcut that Windows or another app owns would run it instead.
            TextBox keys = new() { Text = this.quickAddHotKey, Width = 200, PlaceholderText = "None", [AutomationProperties.NameProperty] = "Quick add shortcut" };
            TextBlock problem = new() { Classes = { "caption" }, Text = "Not a shortcut. Write Ctrl, Alt, Shift or Win, then a letter, a digit, Space or F1 to F24, with + between them.", TextWrapping = TextWrapping.Wrap, IsVisible = false };
            keys.TextChanged += (_, _) =>
            {
                this.quickAddHotKey = keys.Text ?? string.Empty;
                problem.IsVisible = !string.IsNullOrWhiteSpace(this.quickAddHotKey) && !TodoHotKey.TryParse(this.quickAddHotKey, out _);
            };
            p.Children.Add(this.Row("Quick add shortcut", "Opens quick add from any app, for example Win+Alt+N or Ctrl+Alt+T. Leave it empty for none.", keys, null, problem));
        }
        p.Children.Add(this.AppSwitch("Check for new versions", "Once a day, asks GitHub for the latest Todomark release and shows a notice when there is a newer one. Nothing about you is sent.", () => this.checkForUpdates, v => this.checkForUpdates = v));
        return p;
    }

    // ---------- rows ----------

    private Control TextRow(string setting, string name, string description, bool mono = false, string? placeholder = null)
    {
        string fallback = TodoSettings.Known.First(k => k.Name == setting).Default;
        TextBox box = new()
        {
            Text = TodoHeaderLines.Value(this.lines, setting) ?? fallback,
            Width = mono ? 230 : 200,
            FontFamily = mono ? Mono : FontFamily.Default,
            PlaceholderText = placeholder,
            [AutomationProperties.NameProperty] = name,
        };
        box.TextChanged += (_, _) =>
        {
            string text = (box.Text ?? string.Empty).Trim();
            this.Change(TodoHeaderLines.Set(this.lines, setting, text == fallback ? null : text));
        };
        return this.Row(name, description, box, setting);
    }

    private Control SwitchRow(string setting, string name, string description)
    {
        string fallback = TodoSettings.Known.First(k => k.Name == setting).Default;
        ToggleSwitch toggle = new()
        {
            IsChecked = (TodoHeaderLines.Value(this.lines, setting) ?? fallback).Equals("on", StringComparison.OrdinalIgnoreCase),
            OnContent = null,
            OffContent = null,
            [AutomationProperties.NameProperty] = name,
        };
        toggle.IsCheckedChanged += (_, _) =>
        {
            string value = toggle.IsChecked == true ? "on" : "off";
            this.Change(TodoHeaderLines.Set(this.lines, setting, value == fallback ? null : value));
        };
        return this.Row(name, description, toggle, setting, reset: () => toggle.IsChecked = fallback == "on");
    }

    private Control ChoiceRow(string setting, string name, string description, params (string Value, string Label)[] options)
    {
        string fallback = TodoSettings.Known.First(k => k.Name == setting).Default;
        string? value = TodoHeaderLines.Value(this.lines, setting);
        Segmented seg = new(options, value ?? fallback, v => this.Change(TodoHeaderLines.Set(this.lines, setting, v == fallback ? null : v)), name);
        return this.Row(name, description, seg, setting, reset: () => seg.Select(fallback));
    }

    private Control AppChoice(string name, string? description, Func<string> get, Action<string> set, params (string Value, string Label)[] options)
    {
        Segmented seg = new(options, get(), set, name);
        return this.Row(name, description, seg, null);
    }

    private Control AppSwitch(string name, string description, Func<bool> get, Action<bool> set)
    {
        ToggleSwitch toggle = new() { IsChecked = get(), OnContent = null, OffContent = null, [AutomationProperties.NameProperty] = name };
        toggle.IsCheckedChanged += (_, _) => set(toggle.IsChecked == true);
        return this.Row(name, description, toggle, null);
    }

    // A setting: name and description on the left, its control on the right, and for a sheet setting the header line it
    // writes underneath: muted and marked Default while nothing is written, solid with a Reset link once it is.
    private Control Row(string name, string? description, Control? control, string? setting, Control? below = null, Action? reset = null)
    {
        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto") };
        grid.Children.Add(new TextBlock { Text = name, FontWeight = FontWeight.Bold });
        if (description != null)
        {
            TextBlock desc = new() { Text = description, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            Res(desc, TextBlock.ForegroundProperty, "text-300");
            Grid.SetRow(desc, 1);
            grid.Children.Add(desc);
        }

        if (control != null)
        {
            control.VerticalAlignment = VerticalAlignment.Center;
            control.Margin = new Thickness(20, 0, 0, 0);
            Grid.SetColumn(control, 1);
            Grid.SetRowSpan(control, 2);
            grid.Children.Add(control);
        }

        if (below != null)
        {
            Grid.SetRow(below, 2);
            Grid.SetColumnSpan(below, 2);
            grid.Children.Add(below);
        }

        if (setting != null)
        {
            StackPanel meta = new() { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 6, 0, 0) };
            Grid.SetRow(meta, 3);
            Grid.SetColumnSpan(meta, 2);
            grid.Children.Add(meta);
            TodoSettingInfo info = TodoSettings.Known.First(k => k.Name == setting);
            this.pageRefreshers.Add(() =>
            {
                meta.Children.Clear();
                string? value = TodoHeaderLines.Value(this.lines, setting);
                bool isSet = value is { Length: > 0 };
                meta.Children.Add(Code("set " + setting + " = " + (isSet ? value : info.Default.Length > 0 ? info.Default : "…"), isSet, default));
                if (isSet)
                {
                    Button resetLink = LinkButton("↺ Reset to " + (info.Default.Length > 0 ? info.Default : "default"), 12);
                    resetLink.Click += (_, _) =>
                    {
                        this.Change(TodoHeaderLines.Set(this.lines, setting, null));
                        if (reset != null)
                        {
                            reset();
                        }
                        else
                        {
                            this.Rebuild();
                        }
                    };
                    meta.Children.Add(resetLink);
                }
                else
                {
                    Border badge = new() { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = "Default", FontSize = 11 } };
                    Res(badge, Border.BorderBrushProperty, "border-200");
                    meta.Children.Add(badge);
                    TextBlock not = new() { Text = "not written to the file", FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
                    Res(not, TextBlock.ForegroundProperty, "text-200");
                    meta.Children.Add(not);
                }
            });
        }

        return Separated(grid, false);
    }

    private static Control Separated(Control child, bool first)
    {
        Border row = new() { BorderThickness = new Thickness(0, first ? 0 : 1, 0, 0), Padding = new Thickness(0, 12), Child = child };
        Res(row, Border.BorderBrushProperty, "border-200");
        return row;
    }

    private static StackPanel NewPage(Control scope)
    {
        StackPanel p = new();
        p.Children.Add(scope);
        return p;
    }

    private Control SheetScope(string text) => Scope("Saved in this sheet", "text-brand", "accent-brand-100", text);

    private static Control AppScope(string text) => Scope("This computer only", "text-300", "fill-200", text);

    private static Control Scope(string pill, string fore, string back, string text)
    {
        TextBlock pillText = new() { Text = pill, FontSize = 11, FontWeight = FontWeight.Bold };
        Res(pillText, TextBlock.ForegroundProperty, fore);
        Border pillBorder = new() { CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 2), VerticalAlignment = VerticalAlignment.Center, Child = pillText };
        Res(pillBorder, Border.BackgroundProperty, back);
        TextBlock line = new() { Text = text, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        Res(line, TextBlock.ForegroundProperty, "text-300");
        DockPanel dock = new() { Margin = new Thickness(0, 4, 0, 10) };
        pillBorder.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(pillBorder, Dock.Left);
        dock.Children.Add(pillBorder);
        dock.Children.Add(line);
        return dock;
    }

    private static TextBlock Sub(string text)
    {
        TextBlock t = new() { Text = text.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeight.Bold, Margin = new Thickness(0, 16, 0, 0) };
        Res(t, TextBlock.ForegroundProperty, "text-300");
        return t;
    }

    private static Control Note(string text)
    {
        TextBlock t = new() { Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap };
        Res(t, TextBlock.ForegroundProperty, "text-300");
        Border b = new() { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Padding = new Thickness(10, 8), Margin = new Thickness(0, 6, 0, 6), Child = t };
        Res(b, Border.BorderBrushProperty, "border-200");
        Res(b, Border.BackgroundProperty, "fill-200");
        return b;
    }

    // A header line as it is written: solid once set, faint while the value is the default and nothing is written.
    private static TextBlock Code(string text, bool set, Thickness margin)
    {
        TextBlock code = new() { Text = text, FontFamily = Mono, FontSize = 11.5, Margin = margin, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        Res(code, TextBlock.ForegroundProperty, set ? "text-brand" : "text-200");
        return code;
    }

    private static Button SmallButton(string text, string tip, bool enabled) => new()
    {
        Content = text,
        Classes = { "ghost" },
        Padding = new Thickness(8, 2),
        IsEnabled = enabled,
        Cursor = new Cursor(StandardCursorType.Hand),
        [ToolTip.TipProperty] = tip,
        [AutomationProperties.NameProperty] = tip,
    };

    // Text in the brand colour that reads as a link: the theme's ghost button, transparent until hovered.
    private static Button LinkButton(string text, double size)
    {
        Button button = new()
        {
            Content = text,
            Classes = { "ghost" },
            Padding = new Thickness(4, 1),
            MinWidth = 0,
            MinHeight = 0,
            FontSize = size,
            Cursor = new Cursor(StandardCursorType.Hand),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Res(button, Button.ForegroundProperty, "text-brand");
        return button;
    }

    // Some tokens are colours, which AXAML turns into brushes on its own; a binding made in code has to do it.
    private static void Res(Control control, AvaloniaProperty property, string key) =>
        control.Bind(property, control.GetResourceObservable(key, static v => v is Color c ? new SolidColorBrush(c) : v));

    // Two to four words, one picked: one bordered group whose picked word is tinted, like a segmented control on every
    // platform, rather than a row of separate buttons.
    private sealed class Segmented : Border
    {
        private readonly List<(string Value, ToggleButton Button)> buttons = [];

        private readonly Action<string> picked;

        private readonly StackPanel row = new() { Orientation = Orientation.Horizontal, Spacing = 2 };

        public Segmented((string Value, string Label)[] options, string current, Action<string> picked, string name)
        {
            this.picked = picked;
            this.Child = this.row;
            this.BorderThickness = new Thickness(1);
            this.CornerRadius = new CornerRadius(7);
            this.Padding = new Thickness(2);
            Res(this, BorderBrushProperty, "border-200");
            this[AutomationProperties.NameProperty] = name;
            foreach ((string value, string label) in options)
            {
                ToggleButton button = new()
                {
                    Content = label,
                    Classes = { "ghost" },
                    Padding = new Thickness(10, 3),
                    MinHeight = 0,
                    CornerRadius = new CornerRadius(5),
                    IsChecked = string.Equals(value, current, StringComparison.OrdinalIgnoreCase),
                };
                button.Click += (_, _) =>
                {
                    this.Select(value);
                    this.picked(value);
                };
                this.buttons.Add((value, button));
                this.row.Children.Add(button);
            }
        }

        public void Select(string value)
        {
            foreach ((string v, ToggleButton b) in this.buttons)
            {
                b.IsChecked = string.Equals(v, value, StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}
