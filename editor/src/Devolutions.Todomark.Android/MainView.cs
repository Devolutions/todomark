namespace Devolutions.Todomark.Mobile;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Devolutions.Todomark.Desktop;
using Devolutions.Todomark.Import;
using Devolutions.Todomark.Mobile.Resources;
using Devolutions.Todomark.Views;

// The whole app on one screen: a bar with the sheet's name and the menu of sheets and files, the shared editor and its
// views below it, in the layout for small screens. One sheet is open at a time.
public sealed partial class MainView : UserControl
{
    // The sheet created when the folder has none, on the first start or once the last one is deleted, with one empty section.
    public const string DefaultSheet = "tasks.todomark";

    private readonly MobileSettings settings = MobileSettings.Load();

    private readonly TextBlock title = new() { FontSize = 17, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };

    private readonly Button menuButton;

    // The desktop's search sits in its title bar: here it takes the title's place, and shows while a filter is on, so
    // a filter set from the status bar or a label can always be seen and cleared.
    private readonly TextBox searchBox = new() { PlaceholderText = AppStrings.Search_Placeholder, VerticalAlignment = VerticalAlignment.Center, IsVisible = false, Margin = new Thickness(0, 4, 0, 4) };

    private readonly Button searchButton;

    private bool searchOpen;

    private readonly ContentControl sheetHost = new();

    private readonly Panel overlay = new() { IsVisible = false };

    private MobileSheet? sheet;

    private readonly MobileSync sync;

    public MainView()
    {
        TodoAppearance.Load(this.settings.FontSize > 0 ? this.settings.FontSize : TodoAppearance.DefaultFontSize, this.settings.BadgeColors, null, this.settings.WordWrap);
        TodoAppearance.Changed += (_, _) =>
        {
            this.settings.FontSize = TodoAppearance.FontSize;
            this.settings.WordWrap = TodoAppearance.WordWrap;
            this.settings.BadgeColors = new(TodoAppearance.CustomColors);
            this.settings.Save();
        };
        this.ApplyTheme(this.settings.Theme);

        this.menuButton = new Button
        {
            Classes = { "ghost" },
            Padding = new Thickness(12),
            Content = new TodoIcon { Kind = "menu", Width = 20, Height = 20 },
            VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTip.SetTip(this.menuButton, AppStrings.Menu_Tip);
        Avalonia.Automation.AutomationProperties.SetName(this.menuButton, AppStrings.Menu_Tip);
        this.menuButton.Click += (_, _) => this.ShowMenu(this.menuButton);

        this.searchButton = new Button
        {
            Classes = { "ghost" },
            Padding = new Thickness(12),
            Content = new TodoIcon { Kind = "search", Width = 20, Height = 20 },
            VerticalAlignment = VerticalAlignment.Center,
        };
        this.searchButton.Click += (_, _) => this.SetSearchOpen(!this.searchOpen);
        this.searchBox.TextChanged += (_, _) =>
        {
            if (this.sheet != null && this.searchOpen)
            {
                this.sheet.ViewModel.SearchText = this.searchBox.Text ?? string.Empty;
            }
        };
        this.searchBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                // Done on the keyboard: the results stay, the keyboard goes.
                this.Focus();
                e.Handled = true;
            }
        };
        this.UpdateSearchButton();

        this.Content = this.BuildShell();

        // Takes the focus off a text box to put the soft keyboard away.
        this.Focusable = true;
        this[!BackgroundProperty] = new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("fill-100");

        this.sync = new MobileSync(this.settings);
        this.sync.StatusChanged += this.OnSyncStatus;
        if (this.settings.NotesOpen)
        {
            // The list opens where it was left, ready to type.
            this.screen = Screen.List;
            this.notesResume = true;
        }

        this.OpenStartSheet();
        this.sync.Start();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (TopLevel.GetTopLevel(this) is { } top)
        {
            // The system's back gesture closes what is open over the sheet first: a dialog, the views list, the task
            // panel, a filtered view. With nothing left, Android takes the app to the background as usual.
            top.BackRequested += this.OnBackRequested;
            top.AddHandler(KeyDownEvent, this.OnWindowKeyDown, RoutingStrategies.Tunnel);
            // Each window's own keyboard: Android gives the app a new one when it comes back after Back took it away.
            this.WatchKeyboard(top);

            this.OnAttachedTo(top);
        }

        // A menu that took the focus (the sheets menu) gets its keys from its own popup host, not through the window.
        this.popupKeys = KeyDownEvent.AddClassHandler<OverlayPopupHost>((_, e) => this.OnWindowKeyDown(this, e), RoutingStrategies.Tunnel);

        this.OpenPending();
        this.OpenPendingSyncLink();
        this.ResumeNotes();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is { } top)
        {
            top.BackRequested -= this.OnBackRequested;
            top.RemoveHandler(KeyDownEvent, this.OnWindowKeyDown);
            if (top.InputPane is { } keyboard)
            {
                keyboard.StateChanged -= this.OnKeyboardState;
            }
        }

        this.popupKeys?.Dispose();
        this.popupKeys = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnBackRequested(object? sender, RoutedEventArgs e)
    {
        if (this.backClosedPopup || this.ClosePopups())
        {
            this.backClosedPopup = false;
            e.Handled = true;
        }
        else if (this.sheetLayer.IsVisible)
        {
            this.CloseSheet();
            e.Handled = true;
        }
        else if (this.overlay.IsVisible)
        {
            this.CloseOverlay();
            e.Handled = true;
        }
        else if (this.searchOpen)
        {
            this.SetSearchOpen(false);
            e.Handled = true;
        }
        else if (this.notesPanel.IsVisible)
        {
            this.CloseNotesPanel(type: false);
            e.Handled = true;
        }
        else if (this.NotesTyping)
        {
            this.EndNotesTyping();
            e.Handled = true;
        }
        else if (this.screen is Screen.Text or Screen.Calendar)
        {
            this.SetScreen(Screen.List);
            e.Handled = true;
        }
        else if (this.screen == Screen.Board && this.sheet?.View.CloseOverlays() == true)
        {
            e.Handled = true;
        }
        else if (this.screen is Screen.List or Screen.Board or Screen.Search)
        {
            // A sheet, or the search, goes back to Home; Back on Home leaves the app, as on any first screen.
            this.SetScreen(Screen.Home);
            e.Handled = true;
        }
    }

    // Back comes as Escape first, to the element with the focus: with a card's menu open, still the card, whose view would
    // take it to leave the Board. Ahead of the view, Escape (or Back) closes the menu and does nothing else; the Back
    // request that Android raises after the key, handled or not, then only says so.
    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        this.backClosedPopup = false;
        if (e.Key == Key.Escape && this.ClosePopups())
        {
            this.backClosedPopup = true;
            e.Handled = true;
        }
    }

    private bool backClosedPopup;

    private IDisposable? popupKeys;

    // A menu or another popup open over the view (a card's status menu, the sheets menu): Back closes it and does
    // nothing else, as Escape does on a desktop.
    private bool ClosePopups()
    {
        // On a phone, popups are hosts in the window's own popup layer, each holding its popup's content.
        bool closed = false;
        if (TopLevel.GetTopLevel(this) is { } top)
        {
            foreach (OverlayPopupHost host in top.GetVisualDescendants().OfType<OverlayPopupHost>().ToList())
            {
                if (host.IsVisible && host.Content is Control { Parent: Popup { IsOpen: true } popup })
                {
                    popup.IsOpen = false;
                    closed = true;
                }
            }
        }

        return closed;
    }

    public MobileSheet? Sheet => this.sheet;

    public void SaveAll()
    {
        this.sheet?.SaveNow();
        this.settings.Save();
    }

    private void OpenStartSheet()
    {
        Directory.CreateDirectory(MobileSettings.SheetsFolder);
        string? last = this.settings.LastSheet;
        if (last != null && this.TryOpenLastDocument(last))
        {
            return;
        }

        string name = last != null && !last.Contains(':') && File.Exists(Path.Combine(MobileSettings.SheetsFolder, last)) ? last : FirstSheet();
        this.OpenLocal(name);
    }

    // The tour of the format the desktop's menu opens: a sheet of its own here, to keep, change or delete. Opened again,
    // it is the same one.
    private void OpenSample()
    {
        string name = AppStrings.Sheet_Sample + ".todomark";
        // Read from its first line, where any other sheet opens at its end, to add to it.
        this.settings.NotesPlaces.TryAdd(name, 0);
        this.OpenLocal(name, TodoSample.Create(DateTime.Now));
        this.SetScreen(Screen.List);
    }

    private void OpenLocal(string fileName, string? text = null)
    {
        string path = Path.Combine(MobileSettings.SheetsFolder, fileName);
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(MobileSettings.SheetsFolder);
            // One section to add to: the sheet's name is already its title, so the heading is not that again.
            string first = text ?? "# " + AppStrings.Sheet_FirstSection + "\n\n";
            TodoFileStore.WriteTextSafely(path, first);
            if (fileName == DefaultSheet)
            {
                this.settings.SampleHash = MobileSettings.Hash(first);
            }

            this.sync.Edited();
        }

        this.Show(MobileSheet.OpenLocal(path, this.settings.Me));
        this.settings.LastSheet = fileName;
        this.settings.Save();
    }

    // The platform's part (MainView.Android.cs, MainView.iOS.cs): a file handed over before the view was on screen, the
    // document open at the last stop, and the documents behind what the system's pickers return.
    private partial void OpenPending();

    // What the platform sets up on the window the view is shown in: on iOS, room for the keyboard.
    partial void OnAttachedTo(TopLevel top);

    // Where taking the focus off the text is not enough to put the keyboard away: iOS is asked itself.
    partial void PutKeyboardAway();

    private partial bool TryOpenLastDocument(string last);

    // A photo from the phone's camera for the capture line, as JPEG at most 1600 pixels across; null when cancelled.
    private partial Task<byte[]?> TakePhoto();

    private partial void OpenPicked(IStorageFile file);

    private partial ISheetDocument DocumentOf(IStorageFile file);

    // Writes a copy where the user picked, and returns the name it got.
    private partial string WriteCopy(IStorageFile target, string text);

    private void Show(MobileSheet next)
    {
        bool switching = this.sheet != null;
        if (this.sheet != null)
        {
            this.sheet.ViewModel.PropertyChanged -= this.OnSheetPropertyChanged;
            this.sheet.Saved -= this.sync.Edited;
            this.RememberNotesPlace();
            this.sheet.SaveNow();
            if (this.sheet.Store != null)
            {
                // Its last save (here, or one still finishing) has no Saved handler any more.
                this.sync.Edited();
            }

            this.sheet.Dispose();
        }

        this.sheet = next;
        this.notesSection = null;
        next.View.IsCompact = true;
        // The sheet's text has many lines: Return on a phone's keyboard starts a new one. Left as a one-line field, iOS
        // shows Done in its place and puts the keyboard away at each line.
        Avalonia.Input.TextInput.TextInputOptions.SetMultiline(next.View.TextEditor.TextArea, true);
        Avalonia.Input.TextInput.TextInputOptions.SetReturnKeyType(next.View.TextEditor.TextArea, Avalonia.Input.TextInput.TextInputReturnKeyType.Return);
        // What the list shows and lets take the focus depends on whether its text is being typed in.
        next.View.TextEditor.TextArea.GotFocus += (_, _) => this.OnNotesTextFocused();
        next.View.NotesScrolled += this.OnNotesScrolled;
        next.View.NotesBoxHeld += this.OnNotesBoxHeld;
        next.View.NotesLineChanged += this.UpdateNotesKeys;
        next.View.NotesSuggested += this.ShowNotesNames;
        this.ShowNotesNames([]);
        next.View.TextEditor.TextArea.LostFocus += (_, _) => Dispatcher.UIThread.Post(this.UpdateNotes);
        next.View.NotesSelectionChanged += this.UpdateNotesKeys;
        next.View.NotesCaret = this.CurrentLocal() is { } local && this.settings.NotesPlaces.TryGetValue(local, out int place) ? place : int.MaxValue;
        next.ViewModel.PropertyChanged += this.OnSheetPropertyChanged;
        next.Saved += this.sync.Edited;
        // Another sheet opened: the capture line follows it, so a line typed while looking at it lands in it. The first
        // sheet of a launch keeps the place picked before.
        if (switching && this.settings.AddSheet is { } picked && picked != this.CurrentLocal())
        {
            this.settings.AddSheet = null;
            this.settings.AddSection = null;
            this.settings.Save();
        }

        this.edits.Attach(next);
        this.SetScreen(this.screen);
        ToolTip.SetTip(this.title, next.Document != null ? AppStrings.Sheet_File_Tip : null);
        this.SetSearchOpen(false);
    }

    private void OnSheetPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // The list's pills follow the sheet's sections as they are typed.
        if (e.PropertyName == nameof(TodoWorkspaceViewModel.Text) && this.screen == Screen.List)
        {
            this.RefreshNotesChips();
            if (this.notesPanel.IsVisible)
            {
                // Once the panel's own change, if it was one, has filled it again.
                Dispatcher.UIThread.Post(
                    () =>
                    {
                        if (this.notesPanel.IsVisible)
                        {
                            this.NotesPanelIsCurrent();
                        }
                    },
                    DispatcherPriority.Background);
            }
        }

        if (e.PropertyName != nameof(TodoWorkspaceViewModel.SearchText) || this.sheet == null)
        {
            return;
        }

        // A filter set elsewhere (the status bar's counts, a label) opens the search to show it.
        string text = this.sheet.ViewModel.SearchText;
        if (text.Length > 0 && !this.searchOpen)
        {
            this.searchOpen = true;
            this.UpdateSearchButton();
        }
        else if (text.Length == 0 && this.searchOpen && !this.searchBox.IsKeyboardFocusWithin)
        {
            // Cleared from the view (its close button): the search folds away too, unless it is being typed in.
            this.searchOpen = false;
            this.UpdateSearchButton();
        }

        if (this.searchBox.Text != text)
        {
            this.searchBox.Text = text;
        }
    }

    private void SetSearchOpen(bool open)
    {
        this.searchOpen = open;
        if (!open)
        {
            this.searchBox.Text = string.Empty;
            if (this.sheet != null)
            {
                this.sheet.ViewModel.SearchText = string.Empty;
            }
        }

        this.UpdateSearchButton();
        if (open)
        {
            this.searchBox.Focus();
        }
    }

    private void UpdateSearchButton()
    {
        this.searchBox.IsVisible = this.searchOpen;
        this.titleButton.IsVisible = !this.searchOpen;
        this.UpdateSyncLine();
        ((TodoIcon)this.searchButton.Content!).Kind = this.searchOpen ? "close" : "search";
        string tip = this.searchOpen ? AppStrings.Search_Close : AppStrings.Search_Tip;
        ToolTip.SetTip(this.searchButton, tip);
        Avalonia.Automation.AutomationProperties.SetName(this.searchButton, tip);
    }

    private static string LocalTitle(string path) => Path.GetFileName(path) == DefaultSheet ? AppStrings.Sheet_Default : MobileSheet.TrimExtension(Path.GetFileName(path));

    private void Status(string text)
    {
        if (this.sheet != null)
        {
            this.sheet.ViewModel.Status = text;
        }

        // The list hides the editor's status bar, and Home has none: what it says shows in a toast.
        if (this.screen is Screen.List or Screen.Home)
        {
            this.ShowToast(text, undo: false);
        }
    }

    // Every sheet of the folder, as a path inside it ("Work/plans.todomark"): a synced library can hold folders and the
    // other kinds of sheets the desktop app opens. Hidden folders (the sync's own) are left out.
    private static List<string> LocalSheets() => Directory.Exists(MobileSettings.SheetsFolder)
        ? [.. Directory.EnumerateFiles(MobileSettings.SheetsFolder, "*", SearchOption.AllDirectories)
            .Select(static f => Path.GetRelativePath(MobileSettings.SheetsFolder, f).Replace('\\', '/'))
            .Where(static r => Devolutions.Todomark.Sync.SyncPaths.IsText(r) && Devolutions.Todomark.Sync.SyncPaths.IsVisible(r))
            .OrderBy(static n => n == DefaultSheet ? 0 : 1).ThenBy(static n => n, StringComparer.CurrentCultureIgnoreCase)]
        : [DefaultSheet];

    // The sheet to show when none is chosen: the first of the folder, so a synced library that has no "tasks.todomark"
    // does not get one written back into it. Only an empty folder starts with that one.
    private static string FirstSheet() => LocalSheets().FirstOrDefault() ?? DefaultSheet;

    // A new menu each time: the sheets and the file's commands change between openings, and a flyout keeps the items its
    // first opening showed.
    private void ShowMenu(Control from)
    {
        MenuFlyout menu = new() { Placement = PlacementMode.BottomEdgeAlignedLeft };
        this.FillMenu(menu);
        menu.Opened += (_, _) =>
        {
            // Taller than the screen (a phone on its side), it scrolls in the height there is, rather than run off its end.
            if (menu.Items.OfType<MenuItem>().FirstOrDefault()?.FindAncestorOfType<MenuFlyoutPresenter>() is { } shown)
            {
                shown.MaxHeight = Math.Max(120, this.Bounds.Height - this.Padding.Top - this.Padding.Bottom);
            }
        };
        menu.ShowAt(from);
    }

    private void FillMenu(MenuFlyout menu)
    {
        List<object> items = [new MenuItem { Header = AppStrings.Menu_Sheets, IsEnabled = false, FontSize = 11, FontWeight = FontWeight.Bold }];
        string? current = this.sheet?.Store?.Path is { } open ? Path.GetRelativePath(MobileSettings.SheetsFolder, open).Replace('\\', '/') : null;
        foreach (string name in LocalSheets())
        {
            MenuItem item = new() { Header = LocalTitle(name), ToggleType = MenuItemToggleType.Radio, IsChecked = name == current, Icon = new TodoIcon { Kind = "file" } };
            item.Click += (_, _) => this.OpenSheet(name, null);
            items.Add(item);
        }

        if (this.sheet?.Document is { } document)
        {
            items.Add(new MenuItem { Header = MobileSheet.TrimExtension(document.Name), ToggleType = MenuItemToggleType.Radio, IsChecked = true, Icon = new TodoIcon { Kind = "open" } });
        }

        items.Add(new Separator());
        items.Add(this.Item(AppStrings.Menu_NewSheet, "new", this.NewSheet));
        items.Add(this.Item(AppStrings.Menu_OpenFile, "open", () => _ = this.PickAndOpen()));
        items.Add(this.Item(AppStrings.Menu_Import, "import", () => _ = this.PickAndImport()));
        items.Add(this.Item(AppStrings.Menu_SaveCopy, "save", () => _ = this.SaveCopy()));
        if (this.sheet?.Document != null)
        {
            items.Add(this.Item(AppStrings.Menu_CloseFile, "close", () => this.OpenLocal(FirstSheet())));
        }
        else if (current != null)
        {
            items.Add(this.Item(AppStrings.Menu_RenameSheet, "edit", () => this.AskRename(current)));
            items.Add(this.Item(AppStrings.Menu_DeleteSheet, "close", () => this.AskDelete(current)));
        }

        items.Add(new Separator());
        this.AddSyncItems(items);
        items.Add(new Separator());
        MenuItem dark = new() { Header = AppStrings.Menu_Theme, ToggleType = MenuItemToggleType.CheckBox, IsChecked = this.ActualThemeVariant != ThemeVariant.Light, Icon = new TodoIcon { Kind = "theme" } };
        dark.Click += (_, _) => this.ToggleTheme();
        items.Add(dark);
        items.Add(this.Item(AppStrings.Menu_Sample, "sample", this.OpenSample));
        items.Add(this.Item(AppStrings.Menu_About, "help", this.ShowAbout));
        menu.ItemsSource = items;
    }

    private MenuItem Item(string header, string icon, Action click)
    {
        MenuItem item = new() { Header = header, Icon = new TodoIcon { Kind = icon } };
        item.Click += (_, _) => click();
        return item;
    }

    private bool followingSystem;

    // The Theme row: the other of light and dark. Picking what the phone already shows means following it again; a
    // theme saved earlier is kept as it was chosen.
    private void ToggleTheme()
    {
        string theme = this.ActualThemeVariant == ThemeVariant.Light ? "Dark" : "Light";
        bool phoneDark = Avalonia.Application.Current?.PlatformSettings?.GetColorValues().ThemeVariant == Avalonia.Platform.PlatformThemeVariant.Dark;
        this.ApplyTheme((theme == "Dark") == phoneDark ? "System" : theme);
        this.settings.Save();
    }

    private void ApplyTheme(string theme)
    {
        this.settings.Theme = theme;
        if (Avalonia.Application.Current is { } app)
        {
            // Following the phone: when it turns dark or light, so does the app, at once, as native apps do.
            if (!this.followingSystem && app.PlatformSettings is { } platform)
            {
                this.followingSystem = true;
                platform.ColorValuesChanged += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (this.settings.Theme is not ("Light" or "Dark"))
                    {
                        this.ApplyTheme(this.settings.Theme);
                    }
                });
            }

            app.RequestedThemeVariant = theme switch
            {
                "Light" => ThemeVariant.Light,
                "Dark" => ThemeVariants.DarkBlue,
                _ => app.PlatformSettings?.GetColorValues().ThemeVariant == Avalonia.Platform.PlatformThemeVariant.Dark ? ThemeVariants.DarkBlue : ThemeVariant.Light,
            };
        }
    }

    // "Sheet 2", "Sheet 3"...: the lowest number not taken.
    public static string NewSheetName(IEnumerable<string> taken)
    {
        HashSet<string> names = new(taken, StringComparer.OrdinalIgnoreCase);
        for (int n = 2; ; n++)
        {
            string name = string.Format(CultureInfo.CurrentCulture, AppStrings.Sheet_NewName, n) + ".todomark";
            if (!names.Contains(name))
            {
                return name;
            }
        }
    }

    // A new sheet is named first, with the next free "Sheet n" offered, then opens in the list last used.
    private void NewSheet()
    {
        string suggested = NewSheetName(LocalSheets());
        this.AskSheetName(MobileSheet.TrimExtension(suggested), AppStrings.Name_Create, typed =>
        {
            (string? name, string? problem) = CheckName(typed, string.Empty, ".todomark", null);
            if (problem != null)
            {
                return problem;
            }

            this.OpenLocal(name ?? suggested);
            this.SetScreen(Screen.List);
            return null;
        });
    }

    private void AskRename(string fileName)
    {
        string folder = (Path.GetDirectoryName(fileName) ?? string.Empty).Replace('\\', '/');
        string leaf = Path.GetFileName(fileName);
        string stem = TodoImages.SheetStem(leaf);
        string extension = leaf[stem.Length..];
        // The first sheet is shown under a name that is not its file's: left as it is, nothing is renamed.
        string shown = leaf == DefaultSheet ? AppStrings.Sheet_Default : stem;
        this.AskSheetName(shown, AppStrings.Name_Rename, typed =>
        {
            if (typed.Trim() == shown)
            {
                return null;
            }

            (string? name, string? problem) = CheckName(typed, folder, extension, fileName);
            return problem ?? (name == null || name == fileName ? null : this.RenameSheet(fileName, name));
        });
    }

    // A box for a sheet's name. apply gets the words typed and returns what is wrong with them, or null once done.
    private void AskSheetName(string initial, string action, Func<string, string?> apply)
    {
        TextBox box = new() { Text = initial, FontSize = MobileUi.Native(16), Margin = new Thickness(0, 10, 0, 0) };
        Avalonia.Automation.AutomationProperties.SetName(box, AppStrings.Name_Label);
        TextBlock problem = new() { IsVisible = false, TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(0, 8, 0, 0) };
        problem.Res(TextBlock.ForegroundProperty, "accent-danger-500");
        Button yes = new() { Content = action, Classes = { "accent" } };
        Button no = new() { Content = AppStrings.Name_Cancel };
        void Go()
        {
            if (apply(box.Text ?? string.Empty) is { } wrong)
            {
                problem.Text = wrong;
                problem.IsVisible = true;
            }
            else
            {
                this.CloseOverlay();
            }
        }

        yes.Click += (_, _) => Go();
        no.Click += (_, _) => this.CloseOverlay();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Go();
            }
        };
        this.ShowOverlay(
            new StackPanel { Children = { new TextBlock { Text = AppStrings.Name_Label, FontSize = 15 }, box, problem } },
            TodoDialogButtons.ActionFirst ? [yes, no] : [no, yes]);
        Dispatcher.UIThread.Post(() =>
        {
            box.Focus();
            box.SelectAll();
        });
    }

    // The name typed, as a path in the sheets folder (in the same folder, with the sheet's extension), or what is wrong
    // with it. Nothing typed: no name and no problem. A name taken by another sheet is refused, not overwritten; a change
    // of case of the sheet's own name is not "taken".
    private static (string? Name, string? Problem) CheckName(string typed, string folder, string extension, string? current)
    {
        string name = typed.Trim();
        if (TodoLinks.Extensions.FirstOrDefault(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase)) is { } given)
        {
            name = name[..^given.Length].TrimEnd();
        }

        if (name.Length == 0)
        {
            return (null, null);
        }

        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) >= 0 || name.EndsWith('.') || name.StartsWith('.'))
        {
            return (null, AppStrings.Name_Invalid);
        }

        string path = (folder.Length > 0 ? folder + "/" : string.Empty) + name + extension;
        if (LocalSheets().Any(s => string.Equals(s, path, StringComparison.OrdinalIgnoreCase) && !string.Equals(s, current, StringComparison.Ordinal)))
        {
            return (null, string.Format(CultureInfo.CurrentCulture, AppStrings.Name_Taken, name));
        }

        return (path, null);
    }

    // Moves the open sheet to its new name, with its photos folder (name.assets) and its own links to them, and keeps what
    // this phone remembers of it (tile, order, quick add, last sheet). Returns what went wrong, or null.
    private string? RenameSheet(string from, string to)
    {
        string path = Path.Combine(MobileSettings.SheetsFolder, from);
        string target = Path.Combine(MobileSettings.SheetsFolder, to);
        bool open = from == this.CurrentLocal();
        if (open && this.sheet != null)
        {
            // Its last edits on disk first: the move takes the file as it is there.
            this.sheet.View.FinishNotesLine();
            this.sheet.SaveNow();
            if (this.sheet.IsDirty)
            {
                return AppStrings.Status_Unsaved;
            }

            this.sheet.ViewModel.PropertyChanged -= this.OnSheetPropertyChanged;
            this.sheet.Saved -= this.sync.Edited;
            this.RememberNotesPlace();
            this.sheet.Dispose();
            this.sheet = null;
        }

        // Each move done, to be undone in reverse when a later step fails: the sheet keeps its name and photos then.
        List<(string Done, string Back, bool Folder)> undo = [];
        bool renamed = false;
        try
        {
            string text = File.ReadAllText(path);
            MoveCaseSafe(path, target, File.Move, undo, folder: false);
            List<(string Old, string New)> moves = [(path, target)];

            // A folder the sheet names itself ("set images") stays where it is: only the default name.assets follows.
            string assets = Path.Combine(Path.GetDirectoryName(path)!, TodoImages.SheetStem(Path.GetFileName(path)) + ".assets");
            string assetsTarget = Path.Combine(Path.GetDirectoryName(target)!, TodoImages.SheetStem(Path.GetFileName(target)) + ".assets");
            bool ownFolder = TodoSettings.Get(TodoParser.Parse(text), TodoSettings.Images).Trim().Length > 0;
            if (!ownFolder && Directory.Exists(assets) && (string.Equals(assets, assetsTarget, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(assetsTarget)))
            {
                MoveCaseSafe(assets, assetsTarget, Directory.Move, undo, folder: true);
                moves.Add((assets, assetsTarget));
            }

            string rewritten = TodoLinkRewriter.Rewrite(text, path, target, moves);
            if (rewritten != text)
            {
                TodoFileStore.WriteTextSafely(target, rewritten);
            }

            renamed = true;
            this.Rekey(from, to);
            this.sync.Edited();
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            App.Log(ex);
            for (int k = undo.Count - 1; k >= 0; k--)
            {
                try
                {
                    if (undo[k].Folder)
                    {
                        Directory.Move(undo[k].Done, undo[k].Back);
                    }
                    else
                    {
                        File.Move(undo[k].Done, undo[k].Back);
                    }
                }
                catch (Exception back) when (back is IOException or UnauthorizedAccessException)
                {
                    App.Log(back);
                }
            }

            return ex.Message;
        }
        finally
        {
            if (open && this.sheet == null)
            {
                // Reopened only where the file is: never a fresh empty sheet in place of one that could not move back.
                string reopen = renamed ? to : from;
                this.OpenLocal(File.Exists(Path.Combine(MobileSettings.SheetsFolder, reopen)) ? reopen : FirstSheet());
                if (renamed)
                {
                    this.Status(string.Format(CultureInfo.CurrentCulture, AppStrings.Status_Renamed, MobileSheet.TrimExtension(Path.GetFileName(to))));
                }
            }

            this.RefreshHome();
        }
    }

    // A change of case alone goes through another name: on a file system that ignores case there is nothing to move.
    // Each move is noted in undo as it lands.
    private static void MoveCaseSafe(string from, string to, Action<string, string> move, List<(string Done, string Back, bool Folder)> undo, bool folder)
    {
        if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
        {
            string through = from + ".renaming";
            move(from, through);
            undo.Add((through, from, folder));
            move(through, to);
            undo[^1] = (to, from, folder);
        }
        else
        {
            move(from, to);
            undo.Add((to, from, folder));
        }
    }

    // A deleted sheet's size on Home and its caret's place, so a new sheet given its name starts fresh.
    private void Forget(string fileName)
    {
        MobileSettings s = this.settings;
        s.TileSizes.Remove(fileName);
        s.NotesPlaces.Remove(fileName);
        if (s.AddSheet == fileName)
        {
            s.AddSheet = null;
            s.AddSection = null;
        }

        s.Save();
    }

    // What this phone keeps by a sheet's path follows it to its new one.
    private void Rekey(string from, string to)
    {
        MobileSettings s = this.settings;
        if (s.LastSheet == from)
        {
            s.LastSheet = to;
        }

        if (s.AddSheet == from)
        {
            s.AddSheet = to;
        }

        if (s.TileSizes.Remove(from, out string? size))
        {
            s.TileSizes[to] = size;
        }

        if (s.NotesPlaces.Remove(from, out int place))
        {
            s.NotesPlaces[to] = place;
        }

        s.Save();
    }

    private static readonly FilePickerFileType SheetFiles = new(AppStrings.Picker_Filter)
    {
        Patterns = ["*.todomark", "*.todo", "*.txt", "*.md"],
        MimeTypes = ["text/*", "application/octet-stream"],
    };

    private async Task<IStorageFile?> PickFile(string title, bool sheetsOnly)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanOpen: true } storage)
        {
            return null;
        }

        IReadOnlyList<IStorageFile> files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = sheetsOnly ? [SheetFiles, FilePickerFileTypes.All] : [FilePickerFileTypes.All],
        });
        return files.Count > 0 ? files[0] : null;
    }

    private async Task PickAndOpen()
    {
        if (await this.PickFile(AppStrings.Picker_Open_Title, sheetsOnly: true) is { } file)
        {
            this.OpenPicked(file);
        }
    }

    // Converted into a new sheet in the app's storage; the original file is never changed.
    private async Task PickAndImport()
    {
        if (await this.PickFile(AppStrings.Picker_Import_Title, sheetsOnly: false) is not { } file)
        {
            return;
        }

        try
        {
            ISheetDocument source = this.DocumentOf(file);
            string text = source.Read();
            if (TodoImporters.Guess(source.Name, text) is not { } importer)
            {
                this.Status(string.Format(CultureInfo.CurrentCulture, AppStrings.Status_ImportUnknown, source.Name));
                return;
            }

            TodoImportResult result = importer.Import(text, DateTime.Now);
            string stem = string.Concat(Path.GetFileNameWithoutExtension(source.Name).Select(static c => Path.GetInvalidFileNameChars().Contains(c) ? ' ' : c)).Trim();
            List<string> taken = LocalSheets();
            string name = (stem.Length == 0 ? "Import" : stem) + ".todomark";
            if (taken.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                name = NewSheetName(taken);
            }

            TodoFileStore.WriteTextSafely(Path.Combine(MobileSettings.SheetsFolder, name), result.Text);
            this.OpenLocal(name);
            this.Status(string.Format(CultureInfo.CurrentCulture, AppStrings.Status_Imported, source.Name));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException || MobilePlatform.IsError(ex))
        {
            this.Status(string.Format(CultureInfo.CurrentCulture, AppStrings.Status_OpenFailed, ex.Message));
        }
    }

    private async Task SaveCopy()
    {
        if (this.sheet is not { } open || TopLevel.GetTopLevel(this)?.StorageProvider is not { CanSave: true } storage)
        {
            return;
        }

        // Without its extension: the picker adds the default one, ".todomark".
        string suggested = MobileSheet.TrimExtension(open.Document?.Name ?? (open.Store is { } store ? Path.GetFileName(store.Path) : DefaultSheet));
        IStorageFile? target = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = AppStrings.Picker_Save_Title,
            SuggestedFileName = suggested,
            DefaultExtension = "todomark",
            FileTypeChoices = [SheetFiles],
        });
        if (target == null)
        {
            return;
        }

        try
        {
            string name = this.WriteCopy(target, open.ViewModel.Text);
            this.Status(string.Format(CultureInfo.CurrentCulture, AppStrings.Status_Copied, name));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException || MobilePlatform.IsError(ex))
        {
            this.Status(string.Format(CultureInfo.CurrentCulture, AppStrings.Status_SaveFailed, ex.Message));
        }
    }

    private void AskDelete(string fileName)
    {
        // The name the menu shows: the first sheet's is not its file's.
        string title = fileName == DefaultSheet ? AppStrings.Sheet_Default : MobileSheet.TrimExtension(fileName);
        Button yes = new() { Content = AppStrings.Delete_Yes, Classes = { "accent" } };
        Button no = new() { Content = AppStrings.Delete_No };
        yes.Click += (_, _) =>
        {
            this.CloseOverlay();

            // Saved before it moves, so what was typed last goes with it.
            this.sheet?.SaveNow();

            // Into the backups folder rather than gone: the desktop app's backups keep earlier versions the same way.
            // Its photos go with it, so the folder beside it is not left behind.
            string path = Path.Combine(MobileSettings.SheetsFolder, fileName);
            string assets = Path.Combine(Path.GetDirectoryName(path)!, TodoImages.SheetStem(Path.GetFileName(path)) + ".assets");
            string? failed = null;
            string? keptAssets = null;
            try
            {
                string trash = Path.Combine(MobileSettings.Root, "deleted");
                Directory.CreateDirectory(trash);
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + " ";

                // The photos first, and back if the sheet itself cannot move: never a sheet gone with its photos left, or
                // the reverse. A folder the sheet names itself ("set images") may hold more than its photos: it stays.
                bool ownFolder = File.Exists(path) && TodoSettings.Get(TodoParser.Parse(File.ReadAllText(path)), TodoSettings.Images).Trim().Length > 0;
                if (!ownFolder && Directory.Exists(assets))
                {
                    string kept = Path.Combine(trash, stamp + Path.GetFileName(assets));
                    if (Directory.Exists(kept))
                    {
                        Directory.Delete(kept, recursive: true);
                    }

                    Directory.Move(assets, kept);
                    keptAssets = kept;
                }

                File.Move(path, Path.Combine(trash, stamp + fileName.Replace('/', ' ')), overwrite: true);
                this.sync.Edited();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                App.Log(ex);
                failed = ex.Message;
                if (keptAssets != null && File.Exists(path))
                {
                    try
                    {
                        Directory.Move(keptAssets, assets);
                    }
                    catch (Exception back) when (back is IOException or UnauthorizedAccessException)
                    {
                        App.Log(back);
                    }
                }
            }

            if (File.Exists(path))
            {
                this.Status(string.Format(CultureInfo.CurrentCulture, AppStrings.Status_DeleteFailed, failed ?? fileName));
                return;
            }

            this.sheet?.Dispose();
            this.sheet = null;
            this.Forget(fileName);
            // Another sheet of the folder; with none left, a new empty one.
            this.OpenLocal(FirstSheet());
            this.Status(string.Format(CultureInfo.CurrentCulture, AppStrings.Status_Deleted, title));
        };
        no.Click += (_, _) => this.CloseOverlay();
        this.ShowOverlay(
            new TextBlock { Text = string.Format(CultureInfo.CurrentCulture, AppStrings.Delete_Question, title), TextWrapping = TextWrapping.Wrap, FontSize = 15 },
            TodoDialogButtons.ActionFirst ? [yes, no] : [no, yes]);
    }

    private void ShowAbout()
    {
        Button close = new() { Content = AppStrings.About_Close };
        close.Click += (_, _) => this.CloseOverlay();
        string version = typeof(MainView).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? string.Empty;
        StackPanel text = new()
        {
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = string.Format(CultureInfo.CurrentCulture, AppStrings.About_Text, version, MobilePlatform.Name), FontSize = 18, FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = AppStrings.About_Note, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = "© Devolutions inc. · MIT", Opacity = 0.7, FontSize = 12 },
            },
        };
        this.ShowOverlay(text, [close]);
    }

    private void ShowOverlay(Control body, IReadOnlyList<Button> buttons)
    {
        StackPanel row = new() { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        foreach (Button button in buttons)
        {
            button.MinWidth = 88;
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
            row.Children.Add(button);
        }

        // The buttons first: a body taller than the screen gets what is left, and they stay in reach.
        DockPanel.SetDock(row, Dock.Bottom);
        Border card = new()
        {
            Child = new DockPanel { Children = { row, body } },
            Padding = new Thickness(24),
            MaxWidth = 440,
            CornerRadius = new CornerRadius(12),
            VerticalAlignment = VerticalAlignment.Center,
            BoxShadow = BoxShadows.Parse("0 8 32 0 #40000000"),
        };
        card[!Border.BackgroundProperty] = new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("fill-100");
        Border scrim = new() { Background = new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0)) };
        scrim.PointerPressed += (_, e) =>
        {
            if (e.Source == scrim)
            {
                this.CloseOverlay();
            }
        };
        this.overlayCard = card;
        this.ReachEdges();
        this.overlay.Children.Clear();
        this.overlay.Children.Add(scrim);
        this.overlay.Children.Add(card);
        this.overlay.IsVisible = true;
    }

    private void CloseOverlay()
    {
        this.overlay.IsVisible = false;
        this.overlayCard = null;
        this.overlay.Children.Clear();
    }
}
