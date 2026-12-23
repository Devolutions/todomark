namespace Devolutions.Todomark.Desktop;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Devolutions.Todomark.Desktop.Resources;
using Devolutions.Todomark.Views;
using Devolutions.Todomark.Views.Resources;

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

        this.palette = new CommandPalette(this.PaletteItems, this.paletteRecent, this.RunPaletteItem, this.ClosePalette, this.ThemeBrush, this.FilterSheet, this.model.ActiveSheet != null);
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
                .Select(static n => new TodoPaletteItem(TodoPaletteKind.View, n.Name, WindowStrings.Palette_View_Detail) { Tag = n.Key }));
        }

        foreach (SheetTab tab in this.model.Tabs)
        {
            string where = tab.IsActive ? WindowStrings.Palette_ThisSheet : tab.FilePath is { } path ? Path.GetDirectoryName(path) ?? WindowStrings.Palette_SheetFallback : WindowStrings.Palette_NotSaved;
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
                string open = string.Format(CultureInfo.CurrentCulture, WindowStrings.Palette_Section_Open, entry.Open);
                items.Add(new TodoPaletteItem(TodoPaletteKind.Section, entry.Name.Trim(), several ? open + " · " + sheet : open) { Tag = (tab, entry.Line) });
            }

            // Closed tasks stay out: the palette is for what is still to do.
            foreach (TodoTask task in doc.AllTasks().Where(static t => !t.IsClosed))
            {
                string section = task.Section?.Name.Trim() ?? string.Empty;
                string detail = several && section.Length > 0 ? section + " · " + sheet : section.Length > 0 ? section : sheet;
                tasks.Add(new TodoPaletteItem(TodoPaletteKind.Task, task.Title, detail) { Tag = (tab, task.Line), BadgesAtEnd = TodoLabels.CountAtEnd(task.Text) });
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
        items.AddRange(tags.OrderByDescending(static t => t.Value).Select(static t => new TodoPaletteItem(TodoPaletteKind.Tag, "@" + t.Key, Plural.Pick(t.Value, WindowStrings.Palette_Tag_One, WindowStrings.Palette_Tag_Other)) { Tag = "@" + t.Key }));
        items.AddRange(this.PaletteCommands());
        return items;
    }

    private IEnumerable<TodoPaletteItem> PaletteCommands()
    {
        static TodoPaletteItem Command(string title, Action action, string? shortcut = null) =>
            new(TodoPaletteKind.Command, title, string.Empty, shortcut == null ? null : TodoKeyText.Here(shortcut.Replace("Ctrl", WindowStrings.Key_Ctrl).Replace("Shift", WindowStrings.Key_Shift))) { Tag = action };

        RoutedEventArgs args = new();
        SheetTab? tab = this.model.ActiveTab;
        TodoWorkspaceViewModel? sheet = this.model.ActiveSheet;

        if (sheet is { SearchText.Length: > 0 })
        {
            yield return Command(WindowStrings.Palette_ClearFilter, () => this.FilterSheet(string.Empty));
        }

        yield return Command(WindowStrings.Palette_NewSheet, () => this.OnNew(this, args), "Ctrl+Shift+N");
        yield return Command(WindowStrings.Menu_OpenSheet, () => this.OnOpen(this, args), "Ctrl+O");
        yield return Command(WindowStrings.Menu_ReopenClosed, () => this.OnReopenClosed(this, args), "Ctrl+Shift+T");
        yield return Command(WindowStrings.Menu_Import, () => this.OnImport(this, args));
        if (tab != null && sheet != null)
        {
            yield return Command(WindowStrings.Palette_FindReplace, tab.View.OpenFindReplace, OperatingSystem.IsMacOS() ? "Cmd+Option+F" : "Ctrl+H");
            yield return Command(WindowStrings.Palette_MoveSection, tab.View.MoveSectionAtCaretToNewSheet);
            yield return Command(WindowStrings.Palette_MoveCompleted, () => tab.View.MoveCompletedToDone());
            yield return Command(WindowStrings.Common_Save, () => _ = this.SaveTab(tab), "Ctrl+S");
            yield return Command(WindowStrings.Menu_SaveAs, () => this.OnSaveAs(this, args), "Ctrl+Shift+S");
            yield return Command(sheet.ShowSidePanel ? WindowStrings.Palette_HidePanel : WindowStrings.Palette_ShowPanel, () => sheet.ShowSidePanel = !sheet.ShowSidePanel, "Ctrl+B");
            if (sheet.IsListView)
            {
                // Raw text is the List's editor: the other views have nothing it could change.
                yield return Command(sheet.ShowRaw ? WindowStrings.Palette_RawOff : WindowStrings.Palette_RawOn, () => sheet.ShowRaw = !sheet.ShowRaw, "Ctrl+R");
                yield return Command(sheet.HideClosed ? WindowStrings.Palette_ClosedShow : WindowStrings.Palette_ClosedHide, () => sheet.HideClosed = !sheet.HideClosed, "Ctrl+Shift+H");
            }
            yield return Command(TodoAppearance.WordWrap ? WindowStrings.Palette_WrapOff : WindowStrings.Palette_WrapOn, () => TodoAppearance.SetWordWrap(!TodoAppearance.WordWrap), "Alt+Z");
            yield return Command(sheet.ShowGuide ? WindowStrings.Palette_GuideHide : WindowStrings.Palette_GuideShow, () => sheet.ShowGuide = !sheet.ShowGuide, "F1");
            yield return Command(Devolutions.Todomark.Views.TodoAppearance.TaskPanel ? WindowStrings.Palette_PanelHide : WindowStrings.Palette_PanelShow, () => Devolutions.Todomark.Views.TodoAppearance.SetTaskPanel(!Devolutions.Todomark.Views.TodoAppearance.TaskPanel), Devolutions.Todomark.Views.TodoKeys.Command == global::Avalonia.Input.KeyModifiers.Meta ? "Cmd+I" : "Ctrl+I");
            yield return Command(tab.IsPinned ? WindowStrings.Palette_UnpinTab : WindowStrings.Palette_PinTab, () => this.SetPinned(tab, !tab.IsPinned));
            yield return Command(WindowStrings.Palette_SheetSettings, tab.View.OpenSettings);
            if (tab.FilePath is { } path)
            {
                yield return Command(WindowStrings.Palette_CopyPath, async () =>
                {
                    if (this.Clipboard is { } clipboard)
                    {
                        await clipboard.SetTextAsync(path);
                        sheet.Status = string.Format(CultureInfo.CurrentCulture, WindowStrings.Status_Copied, path);
                    }
                });
                yield return Command(OperatingSystem.IsMacOS() ? WindowStrings.Menu_ShowInFinder : WindowStrings.Menu_ShowInFolder, () => this.ShowInFolder(path));
                yield return Command(WindowStrings.Palette_ShowBackups, () => this.OnShowBackups(this, args));
            }

            yield return Command(WindowStrings.Menu_CloseSheet, () => this.OnCloseActive(this, args), "Ctrl+W");
        }

        yield return Command(WindowStrings.Palette_ThemeLight, () => this.OnTheme(this.ThemeLight, args));
        yield return Command(WindowStrings.Palette_ThemeDark, () => this.OnTheme(this.ThemeDark, args));
        yield return Command(WindowStrings.Palette_ThemeSystem, () => this.OnTheme(this.ThemeSystem, args));
        yield return Command(WindowStrings.Palette_AppSettings, this.OpenAppSettings, Devolutions.Todomark.Views.TodoKeys.Command == global::Avalonia.Input.KeyModifiers.Meta ? "Cmd+," : "Ctrl+,");
        yield return Command(WindowStrings.Palette_Walkthrough, () => this.OnWalkthrough(this, args));
        yield return Command(WindowStrings.Menu_OpenSample, () => this.OnSample(this, args));
        yield return Command(WindowStrings.Menu_About, () => this.OnAbout(this, args));
        yield return Command(WindowStrings.Palette_Exit, () => this.OnExit(this, args));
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
            created.Status = string.Format(CultureInfo.CurrentCulture, WindowStrings.Status_SectionMoved, from.Title, name);
        }
    }
}
