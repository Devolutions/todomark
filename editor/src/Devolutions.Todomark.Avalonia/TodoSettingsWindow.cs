namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Devolutions.Todomark.Views.Resources;
using global::Avalonia;
using global::Avalonia.Automation;
using global::Avalonia.Controls;
using global::Avalonia.Controls.Primitives;
using global::Avalonia.Input;
using global::Avalonia.Layout;
using global::Avalonia.Media;

// What the host keeps for itself, never in a sheet: the app's settings window (TodoSettingsWindow.ForApp) edits it.
public interface ITodoAppSettings
{
    // System, Light or Dark.
    string Theme { get; set; }

    // The app's language: empty for the system's, or "en", "fr", "de". Applied at the next start.
    string Language { get; set; }

    string Me { get; set; }

    bool Autosave { get; set; }

    // A notification when a task's @remind time comes.
    bool Reminders { get; set; }

    bool CloseToTray { get; set; }

    bool MinimizeToTray { get; set; }

    // "app" when StartWithWindows below switches it, "windows" when Windows' own startup settings do (the MSIX),
    // "none" where there is no such thing.
    string StartupMode { get; }

    bool StartWithWindows { get; set; }

    // The system-wide quick-add shortcut as TodoHotKey reads it; empty for none.
    string QuickAddHotKey { get; set; }

    bool CheckForUpdates { get; set; }

    // What the app chooses for sheet settings a sheet leaves out, by setting name (see TodoSettings.AppDefaults).
    Dictionary<string, string> SheetDefaults { get; set; }

    bool HideBoard { get; set; }

    bool SoftwareRendering { get; set; }

    bool HideSections { get; set; }

    // TodoAppearance.DeleteKeyDrop or DeleteKeyDelete.
    string DeleteKey { get; set; }
}

// The settings window, in one of two kinds that never mix. A sheet's settings are saved in its header (everyone who opens
// the file gets them), and each shows the header line it writes, so the file format is learned by using the window; it
// returns the new header lines as text, or null when they did not change. The app's settings (ForApp) are this app on
// this computer, open with no sheet at all, and are applied on Save.
public sealed class TodoSettingsWindow : Window
{
    // Set by the host at startup; without it the window shows only the sheet's settings.
    public static ITodoAppSettings? App { get; set; }

    // Pages the host adds to the app settings, before Advanced (the desktop app's Sync). Each builds its controls with
    // PageRow, PageScope and PageNote, so it looks like the other pages and its rows show up in the search.
    public static List<TodoSettingsPage> ExtraAppPages { get; } = [];

    // Whether the host syncs sheets: the encryption choice is shown only then, as it means nothing otherwise.
    public static Func<bool> SyncOn { get; set; } = static () => false;

    private static readonly FontFamily Mono = new(TodoAppearance.DefaultFont);

    private readonly List<string> original;

    private readonly string? sheetPath;

    private readonly string sheetName;

    // The app's settings only, with no sheet behind them.
    private readonly bool appOnly;

    private readonly ListBox nav = new() { Classes = { "nav" }, Background = Brushes.Transparent, Margin = new Thickness(8, 12, 8, 12) };

    private readonly ContentControl content = new();

    private readonly TextBlock changes = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };

    private readonly Button rawLink = LinkButton(string.Empty, 13);

    private readonly List<Action> refreshers = [];

    private List<string> lines;

    private Page? page;

    // The page the text editor was opened from, to go back to.
    private Page? beforeRaw;

    // The page shown before a search began, back when the search box is cleared.
    private Page? beforeSearch;

    private readonly TextBox search = new() { Margin = new Thickness(8, 12, 8, 0), PlaceholderText = SettingsStrings.Search_Placeholder, [AutomationProperties.NameProperty] = SettingsStrings.Search_Placeholder };

    private TextBox? rawBox;

    // App settings chosen in the window, applied on Save.
    private string theme;

    private string language;

    private string me;

    private bool autosave;

    private bool reminders;

    private bool closeToTray;
    private Dictionary<string, string> sheetDefaults = [];
    private bool hideBoard;

    private bool softwareRendering;
    private bool hideSections;

    private string deleteKey = TodoAppearance.DeleteKeyDrop;

    private bool minimizeToTray;

    private string quickAddHotKey = TodoHotKey.Default;

    private bool startWithWindows;

    private bool checkForUpdates;

    private bool wordWrap = TodoAppearance.WordWrap;

    private string font = TodoAppearance.Font;

    private double fontSize = TodoAppearance.FontSize;

    private readonly Dictionary<string, string?> colors = TodoAppearance.Kinds.ToDictionary(k => k.Key, k => TodoAppearance.CustomColors.TryGetValue(k.Key, out string? hex) ? hex : null);

    // Name is the page's identity (StartPage), Title what the navigation and the page show.
    // Words: what the search should find on a page whose editors are not rows (the statuses' names).
    private sealed record Page(string Name, string Title, string Icon, Func<Control> Build, Func<int?>? Count = null, bool Raw = false, Func<string>? Words = null);

    public TodoSettingsWindow(IReadOnlyList<string> header, string? sheetPath)
        : this(header, sheetPath, appOnly: false)
    {
    }

    private TodoSettingsWindow(IReadOnlyList<string> header, string? sheetPath, bool appOnly)
    {
        this.appOnly = appOnly;
        this.original = [.. header];
        this.lines = [.. header];
        this.sheetPath = sheetPath;
        this.sheetName = sheetPath == null ? SettingsStrings.Sheet_This : Path.GetFileName(sheetPath);
        this.theme = App?.Theme ?? "System";
        this.language = App?.Language ?? string.Empty;
        this.me = App?.Me ?? "me";
        this.autosave = App?.Autosave ?? true;
        this.reminders = App?.Reminders ?? true;
        this.closeToTray = App?.CloseToTray ?? true;
        this.sheetDefaults = new(App?.SheetDefaults ?? [], StringComparer.OrdinalIgnoreCase);
        this.hideBoard = App?.HideBoard ?? false;
        this.softwareRendering = App?.SoftwareRendering ?? false;
        this.hideSections = App?.HideSections ?? false;
        this.deleteKey = App?.DeleteKey ?? TodoAppearance.DeleteKeyDrop;
        this.minimizeToTray = App?.MinimizeToTray ?? true;
        this.quickAddHotKey = App?.QuickAddHotKey ?? TodoHotKey.Default;
        this.startWithWindows = App?.StartWithWindows ?? false;
        this.checkForUpdates = App?.CheckForUpdates ?? true;

        this.Title = appOnly ? SettingsStrings.Settings_Title : string.Format(CultureInfo.CurrentCulture, SettingsStrings.Settings_SheetTitle, this.sheetName);
        this.Width = 900;
        this.Height = 620;
        this.MinWidth = 700;
        this.MinHeight = 440;
        this.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.ShowInTaskbar = false;

        // The list's surface: without it a dark theme shows the platform's black.
        Res(this, BackgroundProperty, "fill-100");

        this.BuildNav();

        this.search.InnerLeftContent = new TodoIcon { Kind = "search", Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        this.search.TextChanged += (_, _) => this.ShowSearch(this.search.Text);
        DockPanel sideContent = new();
        DockPanel.SetDock(this.search, Dock.Top);
        sideContent.Children.Add(this.search);
        sideContent.Children.Add(new ScrollViewer { Content = this.nav });
        Border side = new() { Width = 220, BorderThickness = new Thickness(0, 0, 1, 0), Child = sideContent };
        Res(side, Border.BackgroundProperty, "fill-300");
        Res(side, Border.BorderBrushProperty, "border-200");

        ScrollViewer scroll = new() { Content = this.content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

        Grid body = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        body.Children.Add(side);
        Grid.SetColumn(scroll, 1);
        body.Children.Add(scroll);

        Button save = new() { Content = SettingsStrings.Button_Save, IsDefault = true, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, Classes = { "accent" } };
        save.Click += (_, _) => this.Save();
        Button cancel = new() { Content = SettingsStrings.Button_Cancel, IsCancel = true, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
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
                this.ShowPage(new Page("Header as text", SettingsStrings.Page_Raw, "raw", this.RawEditor, Raw: true));
            }
        };
        Res(this.changes, TextBlock.ForegroundProperty, "text-300");

        StackPanel left = new() { Orientation = Orientation.Horizontal, Spacing = 16, VerticalAlignment = VerticalAlignment.Center };
        if (!appOnly)
        {
            left.Children.Add(this.rawLink);
            if (App != null)
            {
                // The way across: a sheet's settings are not where the theme or the language are.
                Button appLink = LinkButton(SettingsStrings.Link_AppSettings, 13);
                appLink.Click += async (_, _) => await ShowApp(this);
                left.Children.Add(appLink);
            }

            left.Children.Add(this.changes);
        }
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
            else if (e.Key == Key.F && e.KeyModifiers == TodoKeys.Command)
            {
                this.search.Focus();
                this.search.SelectAll();
                e.Handled = true;
            }
        };
    }

    // Opens on a page by name ("Statuses"), the first one by default.
    public string? StartPage { get; init; }

    // The app's own settings, which need no sheet: the window the app menu, the palette and the tray open.
    public static TodoSettingsWindow ForApp(string? startPage = null) => new([], null, appOnly: true) { StartPage = startPage };

    private static TodoSettingsWindow? openApp;

    // The app's settings, one window at a time whichever way it is asked for: each Save writes every app setting, so a
    // second window would put back what the first one changed. Asked again, the open one comes forward.
    public static async Task ShowApp(Window owner, string? startPage = null)
    {
        if (openApp != null)
        {
            openApp.Activate();
            return;
        }

        openApp = ForApp(startPage);
        try
        {
            await openApp.ShowDialog(owner);
        }
        finally
        {
            openApp = null;
        }
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        List<Page> pages = [.. this.nav.Items.OfType<ListBoxItem>().Select(i => i.Tag).OfType<Page>()];

        // The app's window with no host behind it has nothing to show.
        if (pages.Count == 0)
        {
            this.Close(null);
            return;
        }

        this.ShowPage(pages.FirstOrDefault(p => p.Name == this.StartPage) ?? pages[0]);
    }

    // ---------- navigation ----------

    private void BuildNav()
    {
        if (!this.appOnly)
        {
            this.AddNavHeader(SettingsStrings.Nav_ThisSheet, this.sheetName, mono: true);
            this.AddNavPage(new Page("Adding tasks", SettingsStrings.Page_Adding, "plus", this.AddingPage));
            this.AddNavPage(new Page("Closed tasks", SettingsStrings.Page_Closed, "check", this.ClosedPage));
            this.AddNavPage(new Page("Archive & images", SettingsStrings.Page_Files, "open", this.FilesPage));
            this.AddNavPage(new Page("Board & calendar", SettingsStrings.Page_Board, "board", this.BoardPage));
            this.AddNavPage(new Page("Statuses", SettingsStrings.Page_Statuses, "list", this.StatusesPage, () => TodoHeaderLines.Parse(this.lines).Statuses.Count, Words: () => string.Join(" ", TodoHeaderLines.Parse(this.lines).Statuses.Select(static s => s.Name + " " + s.Char))));
            this.AddNavPage(new Page("Saved views", SettingsStrings.Page_Views, "view", this.ViewsPage, () => TodoHeaderLines.Parse(this.lines).Views.Count));
            this.AddNavPage(new Page("From other tools", SettingsStrings.Page_Foreign, "raw", this.ForeignPage, () => TodoHeaderLines.Foreign(this.lines).Count));
        }
        else if (App != null)
        {
            this.AddNavHeader(SettingsStrings.Nav_ThisApp, SettingsStrings.Nav_ThisAppSub, mono: false);
            this.AddNavPage(new Page("General", SettingsStrings.Page_General, "settings", this.GeneralPage));
            this.AddNavPage(new Page("Appearance", SettingsStrings.Page_Appearance, "theme", this.AppearancePage));
            this.AddNavPage(new Page("Tasks", SettingsStrings.Page_Tasks, "check", this.TasksPage));
            this.AddNavPage(new Page("Display", SettingsStrings.Page_Display, "board", this.DisplayPage));
            this.AddNavPage(new Page("Tray", OperatingSystem.IsMacOS() ? SettingsStrings.Page_Tray_Mac : SettingsStrings.Page_Tray, "pin", this.TrayPage));
            foreach (TodoSettingsPage extra in ExtraAppPages)
            {
                this.AddNavPage(new Page(extra.Name, extra.Title, extra.Icon, () => extra.Build(this)));
            }

            this.AddNavPage(new Page("Advanced", SettingsStrings.Page_Advanced, "raw", this.AdvancedPage));
        }

        this.nav.SelectionChanged += (_, _) =>
        {
            if (this.nav.SelectedItem is ListBoxItem { Tag: Page p } && !ReferenceEquals(p, this.page))
            {
                // Picking a category ends a search.
                this.beforeSearch = null;
                this.search.Text = string.Empty;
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
        TextBlock name = new() { Text = p.Title, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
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

        this.nav.Items.Add(new ListBoxItem { Content = row, Tag = p, HorizontalContentAlignment = HorizontalAlignment.Stretch, [AutomationProperties.NameProperty] = p.Title });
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
        panel.Children.Add(new TextBlock { Text = p.Title, FontSize = 20, FontWeight = FontWeight.Bold });
        panel.Children.Add(p.Build());
        this.content.Content = panel;
        this.rawLink.Content = p.Raw ? SettingsStrings.Raw_Back : SettingsStrings.Raw_Edit;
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

        if (this.appOnly)
        {
            return;
        }

        int n = TodoHeaderLines.Changes(this.original, this.CurrentLines());
        this.changes.Text = n == 0
            ? string.Format(CultureInfo.CurrentCulture, SettingsStrings.Changes_None, this.sheetName)
            : string.Format(CultureInfo.CurrentCulture, SettingsStrings.Changes_In, Plural.Pick(n, SettingsStrings.Changes_One, SettingsStrings.Changes_Other), this.sheetName);
    }

    private List<string> CurrentLines() => this.page?.Raw == true && this.rawBox != null ? SplitLines(this.rawBox.Text) : this.lines;

    private void Change(List<string> next)
    {
        this.lines = next;
        this.Refresh();
    }

    private void Save()
    {
        if (!this.appOnly)
        {
            List<string> result = this.CurrentLines();
            this.Close(TodoHeaderLines.Changes(this.original, result) == 0 && result.Count == this.original.Count ? null : string.Join("\n", result));
            return;
        }

        if (App != null)
        {
            App.Theme = this.theme;
            App.Language = this.language;
            App.Me = string.IsNullOrWhiteSpace(this.me) ? "me" : this.me.Trim();
            App.Autosave = this.autosave;
            App.Reminders = this.reminders;
            App.CloseToTray = this.closeToTray;
            App.SheetDefaults = this.sheetDefaults;
            TodoSettings.AppDefaults = this.sheetDefaults;
            App.HideBoard = this.hideBoard;
            App.SoftwareRendering = this.softwareRendering;
            App.HideSections = this.hideSections;
            TodoAppearance.LoadHiddenViews(this.hideBoard, this.hideSections);
            App.DeleteKey = this.deleteKey;
            TodoAppearance.DeleteKey = this.deleteKey;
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

        this.Close(null);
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
        StackPanel p = NewPage(this.EveryoneScope());
        p.Children.Add(this.TextRow(TodoSettings.Inbox, SettingsStrings.Adding_Inbox_Name, SettingsStrings.Adding_Inbox_Desc));
        p.Children.Add(this.ChoiceRow(TodoSettings.Enter, SettingsStrings.Adding_Enter_Name, SettingsStrings.Adding_Enter_Desc, ("new-task", SettingsStrings.Adding_Enter_NewTask), ("newline", SettingsStrings.Adding_Enter_Newline)));
        p.Children.Add(this.ChoiceRow(TodoSettings.Indent, SettingsStrings.Adding_Indent_Name, SettingsStrings.Adding_Indent_Desc, ("4", SettingsStrings.Adding_Indent_4), ("2", SettingsStrings.Adding_Indent_2), ("tab", SettingsStrings.Adding_Indent_Tab)));
        p.Children.Add(this.SwitchRow(TodoSettings.TypedDates, SettingsStrings.Adding_Dates_Name, SettingsStrings.Adding_Dates_Desc));
        return p;
    }

    private Control ClosedPage()
    {
        StackPanel p = NewPage(this.EveryoneScope());
        p.Children.Add(this.ChoiceRow(TodoSettings.Done, SettingsStrings.Closed_Done_Name, SettingsStrings.Closed_Done_Desc, ("in-place", SettingsStrings.Closed_InPlace), ("bottom", SettingsStrings.Closed_Bottom)));
        p.Children.Add(this.TextRow(TodoSettings.DoneSection, SettingsStrings.Closed_Section_Name, SettingsStrings.Closed_Section_Desc));
        p.Children.Add(this.SwitchRow(TodoSettings.HideDone, SettingsStrings.Closed_Hide_Name, SettingsStrings.Closed_Hide_Desc));
        p.Children.Add(this.ChoiceRow(TodoSettings.DoneMark, SettingsStrings.Closed_Mark_Name, SettingsStrings.Closed_Mark_Desc, ("default", SettingsStrings.Closed_Mark_Default), ("date", SettingsStrings.Closed_Mark_Date), ("datetime", SettingsStrings.Closed_Mark_DateTime), ("off", SettingsStrings.Option_Off)));
        p.Children.Add(this.SwitchRow(TodoSettings.DoneNote, SettingsStrings.Closed_Note_Name, SettingsStrings.Closed_Note_Desc));
        p.Children.Add(this.SwitchRow(TodoSettings.CleanDay, SettingsStrings.Closed_CleanDay_Name, SettingsStrings.Closed_CleanDay_Desc));
        return p;
    }

    private Control FilesPage()
    {
        StackPanel p = NewPage(this.SheetScope(SettingsStrings.Files_Scope));
        p.Children.Add(this.ImagesRow());
        p.Children.Add(this.TextRow(TodoSettings.Archive, SettingsStrings.Files_Archive_Name, SettingsStrings.Files_Archive_Desc, mono: true, placeholder: SettingsStrings.Files_Archive_Placeholder));
        p.Children.Add(this.ChoiceRow(TodoSettings.ArchiveAfter, SettingsStrings.Files_After_Name, SettingsStrings.Files_After_Desc, ("off", SettingsStrings.Option_Off), ("7d", SettingsStrings.Files_After_7), ("30d", SettingsStrings.Files_After_30)));
        if (SyncOn())
        {
            p.Children.Add(this.ChoiceRow(TodoSettings.SyncEncrypt, SettingsStrings.Files_Encrypt_Name, SettingsStrings.Files_Encrypt_Desc, ("default", SettingsStrings.Files_Encrypt_Default), ("on", SettingsStrings.Files_Encrypt_On), ("off", SettingsStrings.Files_Encrypt_Off)));
        }

        return p;
    }

    private Control BoardPage()
    {
        StackPanel p = NewPage(this.EveryoneScope());
        p.Children.Add(this.ChoiceRow(TodoSettings.Lanes, SettingsStrings.Board_Lanes_Name, SettingsStrings.Board_Lanes_Desc, ("state", SettingsStrings.Board_Lanes_State), ("section", SettingsStrings.Board_Lanes_Section), ("category", SettingsStrings.Board_Lanes_Category)));
        p.Children.Add(this.ChoiceRow(TodoSettings.WeekStart, SettingsStrings.Board_Week_Name, SettingsStrings.Board_Week_Desc, ("monday", SettingsStrings.Board_Week_Monday), ("sunday", SettingsStrings.Board_Week_Sunday)));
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

        RadioButton custom = Choice(SettingsStrings.Images_Sub, SettingsStrings.Images_SubDesc, "*", sub);
        choices.Children.Add(Choice(SettingsStrings.Images_Beside, string.Format(CultureInfo.CurrentCulture, SettingsStrings.Images_BesideDesc, folder), null));
        choices.Children.Add(Choice(SettingsStrings.Images_Same, string.Format(CultureInfo.CurrentCulture, SettingsStrings.Images_SameDesc, this.sheetName), "."));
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
                next.Text = SettingsStrings.Images_SaveFirst;
                return;
            }

            TodoDocument doc = TodoParser.Parse(string.Join("\n", ["---", .. this.lines, "---"]));
            next.Text = string.Format(CultureInfo.CurrentCulture, SettingsStrings.Images_Next, TodoImages.PastePath(doc, this.sheetPath, DateTime.Now, File.Exists).FullPath);
        });

        StackPanel extraPanel = new();
        extraPanel.Children.Add(choices);
        extraPanel.Children.Add(next);
        return this.Row(SettingsStrings.Images_Name, SettingsStrings.Images_Desc, null, TodoSettings.Images, extraPanel);
    }

    private Control StatusesPage()
    {
        TodoHeader header = TodoHeaderLines.Parse(this.lines);
        StackPanel p = NewPage(this.SheetScope(SettingsStrings.Statuses_Scope));
        p.Children.Add(Sub(SettingsStrings.Statuses_Custom));
        WrapPanel custom = new() { Margin = new Thickness(0, 6, 0, 4) };
        foreach (TodoStatus s in header.Statuses)
        {
            Button remove = new() { Content = "×", Classes = { "ghost" }, Padding = new Thickness(4, 0), Cursor = new Cursor(StandardCursorType.Hand), [ToolTip.TipProperty] = SettingsStrings.Statuses_Remove_Tip, [AutomationProperties.NameProperty] = string.Format(CultureInfo.CurrentCulture, SettingsStrings.Statuses_Remove_Name, s.Name) };
            char c = s.Char;
            remove.Click += (_, _) =>
            {
                this.Change(TodoHeaderLines.RemoveStatus(this.lines, c));
                this.Rebuild();
            };
            custom.Children.Add(this.StatusChip(s, remove, builtin: false));
        }

        Button add = new() { Content = SettingsStrings.Statuses_Add, Margin = new Thickness(0, 0, 8, 8), Cursor = new Cursor(StandardCursorType.Hand) };
        add.Click += (_, _) => this.ShowStatusEditor(add, null);
        custom.Children.Add(add);
        p.Children.Add(custom);

        foreach (TodoStatus s in header.Statuses)
        {
            p.Children.Add(Code("status " + s.Char + " " + s.Name + " " + s.Kind.ToString().ToLowerInvariant(), set: true, margin: new Thickness(0, 2)));
        }

        p.Children.Add(Sub(SettingsStrings.Statuses_Builtin));
        WrapPanel builtin = new() { Margin = new Thickness(0, 6, 0, 4) };
        foreach (TodoStatus s in TodoParser.BuiltinStatuses.Where(b => header.Statuses.All(h => h.Char != b.Char)))
        {
            Button chip = new() { Content = this.StatusChip(s, null, builtin: true), Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Margin = new Thickness(0), Cursor = new Cursor(StandardCursorType.Hand), [ToolTip.TipProperty] = SettingsStrings.Statuses_Rename_Tip };
            TodoStatus status = s;
            chip.Click += (_, _) => this.ShowStatusEditor(chip, status);
            builtin.Children.Add(chip);
        }

        p.Children.Add(builtin);
        p.Children.Add(Note(SettingsStrings.Statuses_Note));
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
        TextBlock kindText = new() { Text = KindLabel(s.Kind), FontSize = 11 };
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

    private static string KindLabel(TodoStatusKind kind) => kind switch
    {
        TodoStatusKind.Open => SettingsStrings.Statuses_Kind_Open,
        TodoStatusKind.Active => SettingsStrings.Statuses_Kind_Active,
        _ => SettingsStrings.Statuses_Kind_Closed,
    };

    // A small form under the button: character, name and kind. A built-in status comes pre-filled, to rename it.
    private void ShowStatusEditor(Control anchor, TodoStatus? from)
    {
        TextBox c = new() { Text = from?.Char.ToString() ?? string.Empty, MaxLength = 1, Width = 44, FontFamily = Mono, HorizontalContentAlignment = HorizontalAlignment.Center, IsReadOnly = from != null, PlaceholderText = "!", [AutomationProperties.NameProperty] = SettingsStrings.Statuses_Char_Name };
        TextBox name = new() { Text = from?.Name ?? string.Empty, Width = 160, PlaceholderText = SettingsStrings.Statuses_Name_Placeholder, [AutomationProperties.NameProperty] = SettingsStrings.Statuses_Name_Name };
        TodoStatusKind[] kinds = [TodoStatusKind.Open, TodoStatusKind.Active, TodoStatusKind.Closed];
        ComboBox kind = new() { ItemsSource = kinds.Select(KindLabel).ToList(), SelectedIndex = Array.IndexOf(kinds, from?.Kind ?? TodoStatusKind.Active), Width = 110, [AutomationProperties.NameProperty] = SettingsStrings.Statuses_Kind_Name };
        TextBlock error = new() { FontSize = 12, IsVisible = false };
        Res(error, TextBlock.ForegroundProperty, "accent-warning-500");
        Button ok = new() { Content = from == null ? SettingsStrings.Statuses_Add_Button : SettingsStrings.Statuses_Rename_Button, Classes = { "accent" }, IsDefault = true };
        Flyout flyout = new() { Placement = PlacementMode.BottomEdgeAlignedLeft };
        ok.Click += (_, _) =>
        {
            string n = (name.Text ?? string.Empty).Trim();
            string ch = c.Text ?? string.Empty;
            if (ch.Length != 1 || ch is " " or "]" or "[" || n.Length == 0)
            {
                error.Text = ch.Length != 1 || ch is " " or "]" or "[" ? SettingsStrings.Statuses_Error_Char : SettingsStrings.Statuses_Error_Name;
                error.IsVisible = true;
                return;
            }

            flyout.Hide();
            this.Change(TodoHeaderLines.SetStatus(this.lines, ch[0], n, kinds[Math.Max(0, kind.SelectedIndex)]));
            this.Rebuild();
        };

        StackPanel fields = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
        fields.Children.Add(c);
        fields.Children.Add(name);
        fields.Children.Add(kind);
        fields.Children.Add(ok);
        StackPanel form = new() { Spacing = 6 };
        form.Children.Add(new TextBlock { Text = from == null ? SettingsStrings.Statuses_Form_Add : string.Format(CultureInfo.CurrentCulture, SettingsStrings.Statuses_Form_Rename, from.Char), FontSize = 12 });
        form.Children.Add(fields);
        form.Children.Add(error);
        flyout.Content = form;
        flyout.ShowAt(anchor);
        (from == null ? c : name).Focus();
    }

    private Control ViewsPage()
    {
        TodoHeader header = TodoHeaderLines.Parse(this.lines);
        StackPanel p = NewPage(this.SheetScope(SettingsStrings.Views_Scope));
        StackPanel list = new() { Spacing = 0, Margin = new Thickness(0, 6, 0, 0) };
        for (int i = 0; i < header.Views.Count; i++)
        {
            list.Children.Add(this.ViewRow(header.Views[i], i == 0, i == header.Views.Count - 1));
        }

        if (header.Views.Count == 0)
        {
            list.Children.Add(Note(SettingsStrings.Views_None));
        }

        p.Children.Add(list);

        TextBox name = new() { Width = 140, PlaceholderText = SettingsStrings.Views_NewName_Placeholder, [AutomationProperties.NameProperty] = SettingsStrings.Views_NewName_Name };
        TextBox query = new() { MinWidth = 220, FontFamily = Mono, FontSize = 12, PlaceholderText = "[>] | @waiting", [AutomationProperties.NameProperty] = SettingsStrings.Views_NewQuery_Name };
        Button add = new() { Content = SettingsStrings.Views_Add };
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
                error.Text = string.IsNullOrWhiteSpace(name.Text) || string.IsNullOrWhiteSpace(query.Text) ? SettingsStrings.Views_Error_Missing : SettingsStrings.Views_Error_Duplicate;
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
        TextBox name = new() { Text = view.Name, Width = 140, FontWeight = FontWeight.Bold, [AutomationProperties.NameProperty] = SettingsStrings.Views_Name_Name };
        TextBox query = new() { Text = view.Query, FontFamily = Mono, FontSize = 12, [AutomationProperties.NameProperty] = SettingsStrings.Views_Query_Name };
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

        Button up = SmallButton("↑", SettingsStrings.Views_MoveUp, !first);
        up.Click += (_, _) =>
        {
            this.Change(TodoHeaderLines.MoveView(this.lines, current, -1));
            this.Rebuild();
        };
        Button down = SmallButton("↓", SettingsStrings.Views_MoveDown, !last);
        down.Click += (_, _) =>
        {
            this.Change(TodoHeaderLines.MoveView(this.lines, current, 1));
            this.Rebuild();
        };
        Button remove = SmallButton("×", SettingsStrings.Views_Remove, true);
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
        Control row = Separated(stack, first);
        row.Tag = view.Name + " " + view.Query;
        return row;
    }

    private Control ForeignPage()
    {
        StackPanel p = NewPage(Scope(SettingsStrings.Scope_Kept, "accent-warning-500", "accent-warning-100", SettingsStrings.Foreign_Scope));
        List<TodoForeignLine> foreign = TodoHeaderLines.Foreign(this.lines);
        p.Children.Add(Note(SettingsStrings.Foreign_Note));
        if (foreign.Count == 0)
        {
            TextBlock none = new() { Text = SettingsStrings.Foreign_None, Margin = new Thickness(0, 8, 0, 0) };
            Res(none, TextBlock.ForegroundProperty, "text-300");
            p.Children.Add(none);
        }

        foreach (TodoForeignLine line in foreign)
        {
            int dot = line.Key.IndexOf('.');
            string who = dot > 0 ? string.Format(CultureInfo.CurrentCulture, SettingsStrings.Foreign_Prefix, line.Key[..(dot + 1)]) : SettingsStrings.Foreign_NoPrefix;
            Grid top = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            top.Children.Add(new TextBlock { Text = line.Key, FontFamily = Mono, FontWeight = FontWeight.Bold });
            TextBlock whoText = new() { Text = who, FontSize = 12 };
            Res(whoText, TextBlock.ForegroundProperty, "text-300");
            Grid.SetColumn(whoText, 1);
            top.Children.Add(whoText);
            StackPanel card = new() { Spacing = 6 };
            card.Children.Add(top);
            card.Children.Add(new TextBox { Text = line.Line.Trim(), IsReadOnly = true, FontFamily = Mono, FontSize = 12 });
            TextBlock kept = new() { Text = dot > 0 ? SettingsStrings.Foreign_KeptOther : SettingsStrings.Foreign_KeptNewer, FontSize = 12 };
            Res(kept, TextBlock.ForegroundProperty, "accent-warning-500");
            card.Children.Add(kept);
            Border border = new() { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(12, 10), Margin = new Thickness(0, 8, 0, 0), Child = card };
            Res(border, Border.BorderBrushProperty, "accent-warning-500");
            Res(border, Border.BackgroundProperty, "accent-warning-100");
            p.Children.Add(border);
        }

        TextBlock hint = new() { Text = SettingsStrings.Foreign_Hint, FontSize = 12, Margin = new Thickness(0, 10, 0, 0) };
        Res(hint, TextBlock.ForegroundProperty, "text-300");
        p.Children.Add(hint);
        return p;
    }

    private Control RawEditor()
    {
        StackPanel p = NewPage(this.SheetScope(string.Format(CultureInfo.CurrentCulture, SettingsStrings.Raw_Scope, this.sheetName)));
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
            [AutomationProperties.NameProperty] = SettingsStrings.Raw_Name,
        };
        this.rawBox.TextChanged += (_, _) => this.Refresh();
        p.Children.Add(this.rawBox);
        return p;
    }

    // ---------- app pages ----------

    private Control AppearancePage()
    {
        StackPanel p = NewPage(AppScope(SettingsStrings.Appearance_Scope));
        p.Children.Add(this.AppChoice(SettingsStrings.Appearance_Theme_Name, null, () => this.theme, v => this.theme = v, ("System", SettingsStrings.Option_MatchSystem), ("Light", SettingsStrings.Appearance_Theme_Light), ("Dark", SettingsStrings.Appearance_Theme_Dark)));


        p.Children.Add(this.AppChoice(SettingsStrings.Appearance_Wrap_Name, SettingsStrings.Appearance_Wrap_Desc, () => this.wordWrap ? "on" : "off", v => this.wordWrap = v == "on", ("off", SettingsStrings.Appearance_Wrap_Off), ("on", SettingsStrings.Appearance_Wrap_On)));

        ComboBox fontBox = new() { MinWidth = 200, ItemsSource = TodoAppearance.Fonts.Select(static f => f.Name).ToList(), [AutomationProperties.NameProperty] = SettingsStrings.Appearance_Font_Name };
        int fontIndex = Array.FindIndex(TodoAppearance.Fonts, f => f.Family == this.font);
        fontBox.SelectedIndex = Math.Max(0, fontIndex);
        fontBox.SelectionChanged += (_, _) => this.font = TodoAppearance.Fonts[Math.Max(0, fontBox.SelectedIndex)].Family;
        p.Children.Add(this.Row(SettingsStrings.Appearance_Font_Name, SettingsStrings.Appearance_Font_Desc, fontBox, null));

        TextBlock size = new() { MinWidth = 28, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Button smaller = new() { Content = "A−", [AutomationProperties.NameProperty] = SettingsStrings.Appearance_Size_Smaller };
        Button bigger = new() { Content = "A+", [AutomationProperties.NameProperty] = SettingsStrings.Appearance_Size_Bigger };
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
        p.Children.Add(this.Row(SettingsStrings.Appearance_Size_Name, string.Format(CultureInfo.CurrentCulture, SettingsStrings.Appearance_Size_Desc, TodoAppearance.DefaultFontSize), sizer, null));

        StackPanel badges = new() { Spacing = 6, Margin = new Thickness(0, 8, 0, 0) };
        foreach ((string key, string label) in TodoAppearance.Kinds)
        {
            List<string> names = [SettingsStrings.Appearance_Badges_Theme, .. TodoAppearance.Swatches.Select(static s => s.Name)];
            ComboBox pick = new() { ItemsSource = names, MinWidth = 150, [AutomationProperties.NameProperty] = string.Format(CultureInfo.CurrentCulture, SettingsStrings.Appearance_Badges_Pick, label) };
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

        p.Children.Add(this.Row(SettingsStrings.Appearance_Badges_Name, SettingsStrings.Appearance_Badges_Desc, null, null, badges));
        return p;
    }

    private Control GeneralPage()
    {
        StackPanel p = NewPage(AppScope(SettingsStrings.Behaviour_Scope));
        TextBox name = new() { Text = this.me, Width = 200, [AutomationProperties.NameProperty] = SettingsStrings.Behaviour_Me_Name };
        name.TextChanged += (_, _) => this.me = name.Text ?? string.Empty;
        p.Children.Add(this.Row(SettingsStrings.Behaviour_Me_Name, SettingsStrings.Behaviour_Me_Desc, name, null));
        p.Children.Add(this.AppChoice(SettingsStrings.Appearance_Language_Name, SettingsStrings.Appearance_Language_Desc, () => this.language, v => this.language = v, (string.Empty, SettingsStrings.Option_MatchSystem), ("en", "English"), ("fr", "Français"), ("de", "Deutsch")));
        // The Mac and Linux start it at sign-in too, each its own way; only the words differ.
        bool windows = OperatingSystem.IsWindows();
        if (App?.StartupMode != "none")
        {
            if (App?.StartupMode == "app")
            {
                p.Children.Add(this.AppSwitch(windows ? SettingsStrings.Behaviour_Startup_Name : SettingsStrings.Behaviour_Startup_Login_Name, windows ? SettingsStrings.Behaviour_Startup_Desc : SettingsStrings.Behaviour_Startup_Login_Desc, () => this.startWithWindows, v => this.startWithWindows = v));
            }
            else if (App?.StartupMode == "windows")
            {
                // This package cannot switch it itself: Windows lists Todomark with the other startup apps.
                Button open = new() { Content = SettingsStrings.Behaviour_Startup_Button, [AutomationProperties.NameProperty] = SettingsStrings.Behaviour_Startup_ButtonName };
                open.Click += async (_, _) => await this.Launcher.LaunchUriAsync(new Uri("ms-settings:startupapps"));
                p.Children.Add(this.Row(SettingsStrings.Behaviour_Startup_Name, SettingsStrings.Behaviour_Startup_WindowsDesc, open, null));
            }
        }

        p.Children.Add(this.AppSwitch(SettingsStrings.Behaviour_Updates_Name, SettingsStrings.Behaviour_Updates_Desc, () => this.checkForUpdates, v => this.checkForUpdates = v));
        return p;
    }

    private Control TasksPage()
    {
        StackPanel p = NewPage(AppScope(SettingsStrings.Behaviour_Scope));
        p.Children.Add(this.AppSwitch(SettingsStrings.Behaviour_Autosave_Name, SettingsStrings.Behaviour_Autosave_Desc, () => this.autosave, v => this.autosave = v));
        p.Children.Add(this.AppChoice(SettingsStrings.Behaviour_Mark_Name, SettingsStrings.Behaviour_Mark_Desc, () => this.sheetDefaults.GetValueOrDefault(TodoSettings.DoneMark, "off"), v => this.sheetDefaults[TodoSettings.DoneMark] = v, ("off", SettingsStrings.Option_Off), ("date", SettingsStrings.Closed_Mark_Date), ("datetime", SettingsStrings.Closed_Mark_DateTime)));
        p.Children.Add(this.AppSwitch(SettingsStrings.Behaviour_HideDone_Name, SettingsStrings.Behaviour_HideDone_Desc, () => TodoSettings.IsOnValue(this.sheetDefaults.GetValueOrDefault(TodoSettings.HideDone, "off")), v => this.sheetDefaults[TodoSettings.HideDone] = v ? "on" : "off"));
        p.Children.Add(this.AppChoice(SettingsStrings.Adding_Enter_Name, SettingsStrings.Behaviour_Enter_Desc, () => this.AppDefault(TodoSettings.Enter), v => this.sheetDefaults[TodoSettings.Enter] = v,
            ("new-task", SettingsStrings.Adding_Enter_NewTask), ("newline", SettingsStrings.Adding_Enter_Newline)));
        p.Children.Add(this.AppChoice(SettingsStrings.Adding_Indent_Name, SettingsStrings.Behaviour_Indent_Desc, () => this.AppDefault(TodoSettings.Indent), v => this.sheetDefaults[TodoSettings.Indent] = v,
            ("4", SettingsStrings.Adding_Indent_4), ("2", SettingsStrings.Adding_Indent_2), ("tab", SettingsStrings.Adding_Indent_Tab)));
        p.Children.Add(this.AppSwitch(SettingsStrings.Adding_Dates_Name, SettingsStrings.Behaviour_Dates_Desc, () => TodoSettings.IsOnValue(this.AppDefault(TodoSettings.TypedDates)), v => this.sheetDefaults[TodoSettings.TypedDates] = v ? "on" : "off"));
        p.Children.Add(this.AppSwitch(SettingsStrings.Behaviour_Reminders_Name, SettingsStrings.Behaviour_Reminders_Desc, () => this.reminders, v => this.reminders = v));
        return p;
    }

    // The app's choice for a sheet setting, as edited in this window: the spec's default until one is made.
    private string AppDefault(string setting) => this.sheetDefaults.TryGetValue(setting, out string? value) && value.Length > 0
        ? value
        : TodoSettings.Known.First(k => k.Name == setting).Default;

    private Control DisplayPage()
    {
        StackPanel p = NewPage(AppScope(SettingsStrings.Behaviour_Scope));
        p.Children.Add(this.AppSwitch(SettingsStrings.Behaviour_Board_Name, SettingsStrings.Behaviour_Board_Desc, () => !this.hideBoard, v => this.hideBoard = !v));
        p.Children.Add(this.AppSwitch(SettingsStrings.Behaviour_Sections_Name, SettingsStrings.Behaviour_Sections_Desc, () => !this.hideSections, v => this.hideSections = !v));
        p.Children.Add(this.AppChoice(SettingsStrings.Behaviour_DeleteKey_Name, SettingsStrings.Behaviour_DeleteKey_Desc, () => this.deleteKey, v => this.deleteKey = v,
            (TodoAppearance.DeleteKeyDrop, SettingsStrings.Behaviour_DeleteKey_Drop), (TodoAppearance.DeleteKeyDelete, SettingsStrings.Behaviour_DeleteKey_Delete)));
        p.Children.Add(this.AppChoice(SettingsStrings.Behaviour_WeekStart_Name, SettingsStrings.Behaviour_WeekStart_Desc, () => this.sheetDefaults.GetValueOrDefault(TodoSettings.WeekStart, "monday"), v => this.sheetDefaults[TodoSettings.WeekStart] = v,
            ("monday", SettingsStrings.Board_Week_Monday), ("sunday", SettingsStrings.Board_Week_Sunday)));
        return p;
    }

    private Control TrayPage()
    {
        StackPanel p = NewPage(AppScope(SettingsStrings.Behaviour_Scope));
        bool mac = OperatingSystem.IsMacOS();
        p.Children.Add(this.AppSwitch(mac ? SettingsStrings.Behaviour_Tray_Name_Mac : SettingsStrings.Behaviour_Tray_Name, mac ? SettingsStrings.Behaviour_Tray_Desc_Mac : SettingsStrings.Behaviour_Tray_Desc, () => this.closeToTray, v => this.closeToTray = v));

        // The taskbar is Windows': on a Mac a minimized window belongs in the Dock, and Linux trays are not always shown.
        if (OperatingSystem.IsWindows())
        {
            p.Children.Add(this.AppSwitch(SettingsStrings.Behaviour_Minimize_Name, SettingsStrings.Behaviour_Minimize_Desc, () => this.minimizeToTray, v => this.minimizeToTray = v));

            // Typed, not captured: pressing a shortcut that Windows or another app owns would run it instead.
            TextBox keys = new() { Text = this.quickAddHotKey, Width = 200, PlaceholderText = SettingsStrings.Behaviour_QuickAdd_None, [AutomationProperties.NameProperty] = SettingsStrings.Behaviour_QuickAdd_Name };
            TextBlock problem = new() { Classes = { "caption" }, Text = SettingsStrings.Behaviour_QuickAdd_Problem, TextWrapping = TextWrapping.Wrap, IsVisible = false };
            keys.TextChanged += (_, _) =>
            {
                this.quickAddHotKey = keys.Text ?? string.Empty;
                problem.IsVisible = !string.IsNullOrWhiteSpace(this.quickAddHotKey) && !TodoHotKey.TryParse(this.quickAddHotKey, out _);
            };
            p.Children.Add(this.Row(SettingsStrings.Behaviour_QuickAdd_Name, SettingsStrings.Behaviour_QuickAdd_Desc, keys, null, problem));
        }

        return p;
    }

    private Control AdvancedPage()
    {
        StackPanel p = NewPage(AppScope(SettingsStrings.Behaviour_Scope));
        p.Children.Add(this.AppSwitch(SettingsStrings.Behaviour_Software_Name, SettingsStrings.Behaviour_Software_Desc, () => this.softwareRendering, v => this.softwareRendering = v));
        return p;
    }

    // ---------- search ----------

    // Every row of every page whose name or description holds all the words, accents ignored, under its page's title.
    private void ShowSearch(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            if (this.beforeSearch is { } back)
            {
                this.beforeSearch = null;
                this.ShowPage(back);
            }

            return;
        }

        this.beforeSearch ??= this.page;
        this.ShowPage(new Page("Search", SettingsStrings.Search_Title, "search", () => this.SearchResults(query)));
    }

    // Rows carry their words in Tag; saved views sit one panel deeper than the page.
    private static void Collect(Panel panel, List<Control> rows, Func<string, bool> matches)
    {
        foreach (Control child in panel.Children)
        {
            if (child.Tag is string text)
            {
                if (matches(text))
                {
                    rows.Add(child);
                }
            }
            else if (child is Panel inner)
            {
                Collect(inner, rows, matches);
            }
        }
    }

    private Control SearchResults(string query)
    {
        string[] words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        StackPanel results = new();
        foreach (Page p in this.nav.Items.OfType<ListBoxItem>().Select(i => i.Tag).OfType<Page>())
        {
            if (p.Build() is not Panel built)
            {
                continue;
            }

            bool Matches(string text) => words.All(w => CultureInfo.CurrentCulture.CompareInfo.IndexOf(text, w, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);
            List<Control> rows = [];
            Collect(built, rows, Matches);

            // A page whose title or own words match, with nothing to show as a row (statuses), is offered as a link.
            Button? open = null;
            if (rows.Count == 0 && (Matches(p.Title) || (p.Words != null && Matches(p.Words()))))
            {
                open = LinkButton(string.Format(CultureInfo.CurrentCulture, SettingsStrings.Search_Open, p.Title), 13);
                Page target = p;
                open.Click += (_, _) => this.nav.SelectedItem = this.nav.Items.OfType<ListBoxItem>().First(i => ReferenceEquals(i.Tag, target));
            }

            if (rows.Count == 0 && open == null)
            {
                continue;
            }

            TextBlock group = new() { Text = p.Title.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeight.Bold, Margin = new Thickness(0, results.Children.Count == 0 ? 12 : 22, 0, 0) };
            Res(group, TextBlock.ForegroundProperty, "text-300");
            results.Children.Add(group);
            foreach (Control row in rows)
            {
                ((Panel)row.Parent!).Children.Remove(row);
                results.Children.Add(row);
            }

            if (open != null)
            {
                open.Margin = new Thickness(0, 8, 0, 0);
                results.Children.Add(open);
            }
        }

        if (results.Children.Count == 0)
        {
            results.Children.Add(Note(string.Format(CultureInfo.CurrentCulture, SettingsStrings.Search_None, query.Trim())));
        }

        return results;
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

    // What the sheet gets when it says nothing: the app's default (Settings > This app), else the spec's. Choosing it
    // removes the line, so the sheet follows the app; anything else is written.
    // A sheet's line as TodoSettings.Get reads it: empty or "default" is the fallback.
    private static string SheetValue(string? value, string fallback) =>
        value is { } v && v.Trim().Length > 0 && !v.Trim().Equals("default", StringComparison.OrdinalIgnoreCase) ? v.Trim() : fallback;

    public static string Fallback(string setting) =>
        TodoSettings.AppDefaults.TryGetValue(setting, out string? app) && app.Trim().Length > 0 && !app.Trim().Equals("default", StringComparison.OrdinalIgnoreCase)
            ? app.Trim().ToLowerInvariant()
            : TodoSettings.Known.First(k => k.Name == setting).Default;

    private Control SwitchRow(string setting, string name, string description)
    {
        string fallback = Fallback(setting);
        ToggleSwitch toggle = new()
        {
            IsChecked = SheetValue(TodoHeaderLines.Value(this.lines, setting), fallback).Equals("on", StringComparison.OrdinalIgnoreCase),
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
        string fallback = options.Any(static o => o.Value == "default") ? TodoSettings.Known.First(k => k.Name == setting).Default : Fallback(setting);
        string? value = TodoHeaderLines.Value(this.lines, setting);
        Segmented seg = new(options, options.Any(o => o.Value == value) ? value! : SheetValue(value, fallback), v => this.Change(TodoHeaderLines.Set(this.lines, setting, v == fallback ? null : v)), name);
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

    public Control PageRow(string name, string? description, Control? control, Control? below = null) => this.Row(name, description, control, null, below);

    public static Control PageScope(string text) => AppScope(text);

    public static Control PageNote(string text) => Note(text);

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
                    Button resetLink = LinkButton(info.Default.Length > 0 ? string.Format(CultureInfo.CurrentCulture, SettingsStrings.Row_Reset, info.Default) : SettingsStrings.Row_ResetDefault, 12);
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
                    Border badge = new() { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = SettingsStrings.Row_Default, FontSize = 11 } };
                    Res(badge, Border.BorderBrushProperty, "border-200");
                    meta.Children.Add(badge);
                    TextBlock not = new() { Text = SettingsStrings.Row_NotWritten, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
                    Res(not, TextBlock.ForegroundProperty, "text-200");
                    meta.Children.Add(not);
                }
            });
        }

        Control separated = Separated(grid, false);
        separated.Tag = name + " " + description;
        return separated;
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

    private Control SheetScope(string text) => Scope(SettingsStrings.Scope_Sheet, "text-brand", "accent-brand-100", text);

    private Control EveryoneScope() => this.SheetScope(string.Format(CultureInfo.CurrentCulture, SettingsStrings.Scope_Everyone, this.sheetName));

    private static Control AppScope(string text) => Scope(SettingsStrings.Scope_App, "text-300", "fill-200", text);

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

// A page of the app settings that the host supplies; Name is its identity for StartPage.
public sealed record TodoSettingsPage(string Name, string Title, string Icon, Func<TodoSettingsWindow, Control> Build);
