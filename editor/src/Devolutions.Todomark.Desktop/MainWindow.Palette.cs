namespace Devolutions.Todomark.Desktop;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Devolutions.Todomark.Views;

// Ctrl+K: the command palette over the window. Its items are built at each opening from the open sheets, so it always
// lists what is there now; the commands are the menus' actions plus a few the menus don't reach.
public partial class MainWindow
{
    private Panel? paletteHost;

    private CommandPalette? palette;

    // Keys of the last places and commands chosen, newest first, for the palette's Recent group (this session only).
    private readonly List<string> paletteRecent = [];

    private void TogglePalette()
    {
        if (this.palette is { IsVisible: true })
        {
            this.ClosePalette();
            return;
        }

        if (this.paletteHost == null)
        {
            // The window's content moves into a panel so the palette can lie over it.
            Control content = (Control)this.Content!;
            this.Content = null;
            this.paletteHost = new Panel();
            this.paletteHost.Children.Add(content);
            this.Content = this.paletteHost;
        }

        // Built again at each opening, so it takes the current theme's colours.
        if (this.palette != null)
        {
            this.paletteHost.Children.Remove(this.palette);
        }

        this.palette = new CommandPalette(this.PaletteItems, this.paletteRecent, this.RunPaletteItem, this.ClosePalette, this.ThemeBrush, this.FilterSheet);
        this.paletteHost.Children.Add(this.palette);
        this.pausedView = this.model.ActiveTab?.View;
        this.pausedView?.PausePopups(true);

        // The filter in use comes back in the box, so it can be changed rather than typed again.
        this.palette.Open(this.model.ActiveSheet?.SearchText ?? string.Empty);
    }

    // The palette's first row: the words typed become the sheet's filter, as the search box used to do.
    private void FilterSheet(string query)
    {
        if (this.model.ActiveSheet is { } sheet)
        {
            sheet.SearchText = query;
        }
    }

    // The app menu's "Command palette…".
    private void OnPalette(object? sender, RoutedEventArgs e) => this.TogglePalette();

    // A click anywhere on the title bar's search box but its Pin and clear buttons.
    private void OnSearchBarClick(object? sender, Avalonia.Input.PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == Avalonia.Input.MouseButton.Left)
        {
            e.Handled = true;
            this.TogglePalette();
        }
    }

    private void OnClearSearch(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        this.FilterSheet(string.Empty);
        this.model.ActiveTab?.View.FocusEditor();
    }

    private void ClosePalette()
    {
        if (this.palette is not { IsVisible: true } open)
        {
            return;
        }

        // Taken out, so the items it listed (every sheet's tasks) are not kept until the next opening.
        open.IsVisible = false;
        this.paletteHost?.Children.Remove(open);
        this.palette = null;
        this.pausedView?.PausePopups(false);
        this.pausedView = null;
        this.model.ActiveTab?.View.FocusEditor();
    }

    private bool IsPaletteOpen => this.palette is { IsVisible: true };

    // The sheet whose popups wait while the palette is open; a choice may switch tabs, so it is kept, not looked up.
    private TodoWorkspaceView? pausedView;

    private IBrush? ThemeBrush(string key) => this.TryFindResource(key, this.ActualThemeVariant, out object? value) switch
    {
        _ when value is IBrush brush => brush,
        _ when value is Color color => new SolidColorBrush(color),
        _ => null,
    };

    private List<TodoPaletteItem> PaletteItems()
    {
        List<TodoPaletteItem> items = [];
        SheetTab? active = this.model.ActiveTab;
        bool several = this.model.Tabs.Count > 1;

        if (active != null)
        {
            items.AddRange(active.ViewModel.NavItems
                .Where(static n => n.Key != TodoWorkspaceViewModel.SearchKey)
                .Select(static n => new TodoPaletteItem(TodoPaletteKind.View, n.Name, "view") { Tag = n.Key }));
        }

        foreach (SheetTab tab in this.model.Tabs)
        {
            string where = tab.IsActive ? "this sheet" : tab.FilePath is { } path ? Path.GetDirectoryName(path) ?? "sheet" : "not saved";
            items.Add(new TodoPaletteItem(TodoPaletteKind.Sheet, tab.Title, where) { Tag = tab });
        }

        // Sections and tasks of every open sheet, the active one first.
        Dictionary<string, int> tags = new(StringComparer.OrdinalIgnoreCase);
        List<TodoPaletteItem> tasks = [];
        foreach (SheetTab tab in this.model.Tabs.OrderByDescending(static t => t.IsActive))
        {
            TodoDocument doc = tab.ViewModel.Document;
            string sheet = several ? tab.Title : string.Empty;
            foreach (TodoOutlineEntry entry in TodoOutline.Build(doc))
            {
                string open = entry.Open == 1 ? "1 open" : entry.Open + " open";
                items.Add(new TodoPaletteItem(TodoPaletteKind.Section, entry.Name.Trim(), several ? open + " · " + sheet : open) { Tag = (tab, entry.Line) });
            }

            // Closed tasks stay out: the palette is for what is still to do.
            foreach (TodoTask task in doc.AllTasks().Where(static t => !t.IsClosed))
            {
                string section = task.Section?.Name.Trim() ?? string.Empty;
                string detail = several && section.Length > 0 ? section + " · " + sheet : section.Length > 0 ? section : sheet;
                tasks.Add(new TodoPaletteItem(TodoPaletteKind.Task, task.Title, detail) { Tag = (tab, task.Line) });
                foreach (TodoMarker tag in task.Tags)
                {
                    if (tag.Name is { Length: > 0 } name)
                    {
                        tags[name] = tags.GetValueOrDefault(name) + 1;
                    }
                }
            }
        }

        items.AddRange(tasks);
        items.AddRange(tags.OrderByDescending(static t => t.Value).Select(static t => new TodoPaletteItem(TodoPaletteKind.Tag, "@" + t.Key, t.Value == 1 ? "1 open task" : t.Value + " open tasks") { Tag = "@" + t.Key }));
        items.AddRange(this.PaletteCommands());
        return items;
    }

    private IEnumerable<TodoPaletteItem> PaletteCommands()
    {
        static TodoPaletteItem Command(string title, Action action, string? shortcut = null) =>
            new(TodoPaletteKind.Command, title, string.Empty, shortcut) { Tag = action };

        RoutedEventArgs args = new();
        SheetTab? tab = this.model.ActiveTab;
        TodoWorkspaceViewModel? sheet = this.model.ActiveSheet;

        if (sheet is { SearchText.Length: > 0 })
        {
            yield return Command("Clear the filter", () => this.FilterSheet(string.Empty));
        }

        yield return Command("New sheet", () => this.OnNew(this, args), "Ctrl+Shift+N");
        yield return Command("Open sheet…", () => this.OnOpen(this, args), "Ctrl+O");
        yield return Command("Reopen closed sheet", () => this.OnReopenClosed(this, args), "Ctrl+Shift+T");
        yield return Command("Import from another app…", () => this.OnImport(this, args));
        if (tab != null && sheet != null)
        {
            yield return Command("Find and replace", tab.View.OpenFindReplace, OperatingSystem.IsMacOS() ? "Cmd+Option+F" : "Ctrl+H");
            yield return Command("Move this section to a new sheet", tab.View.MoveSectionAtCaretToNewSheet);
            yield return Command("Move completed tasks to Done", () => tab.View.MoveCompletedToDone());
            yield return Command("Save", () => _ = this.SaveTab(tab), "Ctrl+S");
            yield return Command("Save as…", () => this.OnSaveAs(this, args), "Ctrl+Shift+S");
            yield return Command(sheet.ShowSidePanel ? "Hide the views panel" : "Show the views panel", () => sheet.ShowSidePanel = !sheet.ShowSidePanel, "Ctrl+B");
            yield return Command(sheet.ShowRaw ? "Turn raw text off" : "Turn raw text on", () => sheet.ShowRaw = !sheet.ShowRaw, "Ctrl+R");
            yield return Command(TodoAppearance.WordWrap ? "Turn word wrap off" : "Turn word wrap on", () => TodoAppearance.SetWordWrap(!TodoAppearance.WordWrap), "Alt+Z");
            yield return Command(sheet.ShowGuide ? "Hide the guide" : "Show the guide", () => sheet.ShowGuide = !sheet.ShowGuide, "F1");
            yield return Command(tab.IsPinned ? "Unpin this tab" : "Pin this tab", () => this.SetPinned(tab, !tab.IsPinned));
            yield return Command("Sheet settings…", tab.View.OpenSettings);
            if (tab.FilePath is { } path)
            {
                yield return Command("Copy the sheet's path", async () =>
                {
                    if (this.Clipboard is { } clipboard)
                    {
                        await clipboard.SetTextAsync(path);
                        sheet.Status = "Copied " + path;
                    }
                });
                yield return Command(OperatingSystem.IsMacOS() ? "Show in Finder" : "Show in folder", () => this.ShowInFolder(path));
                yield return Command("Show backups of this sheet", () => this.OnShowBackups(this, args));
            }

            yield return Command("Close sheet", () => this.OnCloseActive(this, args), "Ctrl+W");
        }

        yield return Command("Theme: light", () => this.OnTheme(this.ThemeLight, args));
        yield return Command("Theme: dark", () => this.OnTheme(this.ThemeDark, args));
        yield return Command("Theme: match the system", () => this.OnTheme(this.ThemeSystem, args));
        yield return Command("Open the walkthrough", () => this.OnWalkthrough(this, args));
        yield return Command("Open the sample sheet", () => this.OnSample(this, args));
        yield return Command("About Todomark", () => this.OnAbout(this, args));
        yield return Command("Exit", () => this.OnExit(this, args));
    }

    private void RunPaletteItem(TodoPaletteItem item)
    {
        this.paletteRecent.Remove(item.Key);
        this.paletteRecent.Insert(0, item.Key);
        if (this.paletteRecent.Count > 8)
        {
            this.paletteRecent.RemoveAt(this.paletteRecent.Count - 1);
        }

        switch (item.Tag)
        {
            case SheetTab tab:
                this.Activate(tab);
                tab.View.FocusEditor();
                break;
            case (SheetTab tab, int line):
                // A section or a task: its sheet, the list, the caret on its line (a folded section opens).
                this.Activate(tab);
                tab.ViewModel.RevealLine(line);
                tab.View.FocusEditor();
                break;
            case string key when item.Kind == TodoPaletteKind.View && this.model.ActiveSheet is { } sheet:
                sheet.CurrentView = key;
                break;
            case string tag when item.Kind == TodoPaletteKind.Tag && this.model.ActiveSheet is { } sheet:
                sheet.SearchText = tag;
                break;
            case Action action:
                action();
                break;
        }
    }

    // A section moved out of a sheet (the palette or the line menu) becomes a new, unsaved sheet; the old sheet keeps a
    // Ctrl+Z that puts it back.
    private void OpenMovedSection(SheetTab from, string name, List<string> lines)
    {
        string eol = from.ViewModel.Document.Eol;
        this.OpenSheet(null, newText: string.Empty);
        if (this.model.ActiveSheet is { } created)
        {
            this.model.ActiveTab?.View.ReplaceText(string.Join(eol, lines) + eol);
            created.Status = "From " + from.Title + ": " + name + ". Save it (Ctrl+S) to give it a file.";
        }
    }
}
