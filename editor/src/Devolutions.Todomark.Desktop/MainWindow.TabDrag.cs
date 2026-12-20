namespace Devolutions.Todomark.Desktop;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Devolutions.Todomark.Desktop.Resources;
using Devolutions.Todomark.Views;

// Drag a sheet tab sideways to reorder the tabs, as in a browser: the tab moves under the pointer as soon as it passes the
// middle of its neighbour. The order is the one saved with the open sheets, so it comes back on the next start.
public partial class MainWindow
{
    // How far the pointer moves before a press on a tab becomes a drag rather than a click.
    private const double TabDragThreshold = 6;

    private SheetTab? pressedTab;

    private Point pressedAt;

    private bool draggingTab;

    private void WireTabDrag()
    {
        // Tunnel: the tab is a Button, which handles the press itself.
        this.TabStrip.AddHandler(PointerPressedEvent, this.OnTabStripPressed, RoutingStrategies.Tunnel);
        this.TabStrip.AddHandler(PointerMovedEvent, this.OnTabStripMoved, RoutingStrategies.Tunnel);
        this.TabStrip.AddHandler(PointerReleasedEvent, this.OnTabStripReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        // Only the strip's own loss (switching windows ends the drag): a tab button losing it to the strip bubbles here too.
        this.TabStrip.AddHandler(PointerCaptureLostEvent, (_, e) =>
        {
            if (ReferenceEquals(e.Source, this.TabStrip))
            {
                this.EndTabDrag();
            }
        }, RoutingStrategies.Direct | RoutingStrategies.Bubble);

        // The panel exists once the first tab is made.
        this.TabStrip.ContainerPrepared += (_, _) =>
        {
            if (this.TabStrip.ItemsPanelRoot is TabStripPanel panel && !ReferenceEquals(panel, this.tabPanel))
            {
                this.tabPanel = panel;
                panel.HiddenChanged += count => Dispatcher.UIThread.Post(() => this.ShowHiddenTabs(count));
            }
        };
    }

    private TabStripPanel? tabPanel;

    // Outside layout (posted): the button's own size changes the room the tabs get.
    private void ShowHiddenTabs(int count)
    {
        this.AllSheetsButton.IsVisible = count > 0;
        this.AllSheetsButton.Content = "+" + count;
        AutomationProperties.SetName(this.AllSheetsButton, string.Format(CultureInfo.CurrentCulture, WindowStrings.Tab_AllSheets_Name, count));
    }

    private void OnAllSheets(object? sender, RoutedEventArgs e)
    {
        MenuFlyout menu = new() { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (SheetTab tab in this.model.Tabs)
        {
            MenuItem item = new() { Header = tab.Title, ToggleType = MenuItemToggleType.Radio, IsChecked = tab.IsActive, GroupName = "sheets" };
            ToolTip.SetTip(item, tab.ToolTip);
            item.Click += (_, _) => this.Activate(tab);
            menu.Items.Add(item);
        }

        menu.ShowAt(this.AllSheetsButton);
    }

    // Right-click on a tab, as in a browser: close it, the others or those to its right (pinned sheets stay, and each
    // unsaved sheet still asks), pin it, or reach its file.
    private void ShowTabMenu(SheetTab tab, Control target)
    {
        int index = this.model.Tabs.IndexOf(tab);
        List<SheetTab> others = [.. this.model.Tabs.Where(t => !ReferenceEquals(t, tab) && !t.IsPinned)];
        List<SheetTab> right = [.. this.model.Tabs.Skip(index + 1).Where(static t => !t.IsPinned)];
        MenuFlyout menu = new() { Placement = PlacementMode.Pointer };
        MenuItem close = new() { Header = WindowStrings.Tab_Close, InputGesture = new KeyGesture(Key.W, TodoKeys.Command), IsEnabled = !tab.IsPinned };
        close.Click += (_, _) => _ = this.RequestClose(tab);
        menu.Items.Add(close);
        MenuItem closeOthers = new() { Header = WindowStrings.Tab_CloseOthers, IsEnabled = others.Count > 0 };
        closeOthers.Click += (_, _) => _ = this.CloseSheets(others);
        menu.Items.Add(closeOthers);
        MenuItem closeRight = new() { Header = WindowStrings.Tab_CloseRight, IsEnabled = right.Count > 0 };
        closeRight.Click += (_, _) => _ = this.CloseSheets(right);
        menu.Items.Add(closeRight);
        menu.Items.Add(new Separator());
        MenuItem pin = new() { Header = tab.IsPinned ? WindowStrings.Tab_Unpin : WindowStrings.Tab_Pin, Icon = new TodoIcon { Kind = "pin" } };
        pin.Click += (_, _) => this.SetPinned(tab, !tab.IsPinned);
        menu.Items.Add(pin);
        if (SheetTab.EncryptionRule?.Invoke(tab.FilePath, null) is bool libraryChoice)
        {
            // Written in the sheet's header, so every device decides the same; a value equal to the library's choice
            // comes out again, leaving the header as it was.
            MenuItem encrypt = new() { Header = WindowStrings.Tab_Encrypt, ToggleType = MenuItemToggleType.CheckBox, IsChecked = tab.IsEncrypted, Icon = new TodoIcon { Kind = "lock" } };
            encrypt.Click += (_, _) =>
            {
                bool wanted = !tab.IsEncrypted;
                tab.View.SetHeaderSetting(TodoSettings.SyncEncrypt, libraryChoice == wanted ? null : wanted ? "on" : "off");
                tab.ViewModel.Status = wanted ? WindowStrings.Status_Encrypted : WindowStrings.Status_Readable;
            };
            menu.Items.Add(encrypt);
        }

        // A new sheet with no file yet: saved into the sync folder now, under the name Save would offer.
        if (this.sync.IsOn && tab.Store == null)
        {
            MenuItem saveToSync = new() { Header = WindowStrings.Tab_SaveToSync, Icon = new TodoIcon { Kind = "reopen" } };
            saveToSync.Click += (_, _) =>
            {
                try
                {
                    string path = this.sync.NewSheetPath(tab.SuggestedFileName);
                    SaveTextTo(path, tab.ViewModel.Text);
                    this.GiveFile(tab, path);
                    this.sync.SyncNow();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    this.ShowMessage(WindowStrings.Tab_SaveToSync, ex.Message);
                }
            };
            menu.Items.Add(saveToSync);
        }

        // A sheet outside the sync folder says so, with the way in: moved or copied with its pasted images (asked each
        // time), and the tab follows to the synced one.
        if (this.sync.IsOn && tab.FilePath is { } outside && !this.sync.InLibrary(outside))
        {
            menu.Items.Add(new MenuItem { Header = WindowStrings.Tab_NotSynced, IsEnabled = false, Icon = new TodoIcon { Kind = "reopen" } });
            MenuItem move = new() { Header = WindowStrings.Tab_MoveToSync };
            move.Click += async (_, _) =>
            {
                try
                {
                    if (await this.AskMoveOrCopy(Path.GetFileName(outside)) is not { } copy)
                    {
                        return;
                    }

                    tab.SaveNow();
                    string target = this.sync.MoveIntoLibrary(outside, copy);
                    List<(string Old, string New)> moves =
                    [
                        (outside, target),
                        (Path.Combine(Path.GetDirectoryName(outside)!, TodoImages.SheetStem(Path.GetFileName(outside)) + ".assets"), Path.Combine(Path.GetDirectoryName(target)!, TodoImages.SheetStem(Path.GetFileName(target)) + ".assets")),
                    ];
                    tab.AttachFile(target);
                    int others = this.FollowLinks(tab, outside, target, moves, copy);
                    if (copy)
                    {
                        this.settings.AddRecent(target);
                    }
                    else
                    {
                        this.settings.ReplacePath(outside, target);
                    }

                    this.RefreshRecent();
                    this.PersistOpenSheets();
                    if (others > 0)
                    {
                        tab.ViewModel.Status = string.Format(CultureInfo.CurrentCulture, others == 1 ? WindowStrings.Move_DoneLinks_One : WindowStrings.Move_DoneLinks, others);
                    }

                    this.sync.SyncNow();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    this.ShowMessage(WindowStrings.Tab_MoveToSync, ex.Message);
                }
            };
            menu.Items.Add(move);
        }

        menu.Items.Add(new Separator());
        MenuItem rename = new() { Header = WindowStrings.Tab_Rename, IsEnabled = tab.FilePath != null && !tab.HasConflict, Icon = new TodoIcon { Kind = "edit" } };
        rename.Click += async (_, _) => await this.RenameSheet(tab);
        menu.Items.Add(rename);
        MenuItem copyPath = new() { Header = WindowStrings.Tab_CopyPath, IsEnabled = tab.FilePath != null };
        copyPath.Click += async (_, _) =>
        {
            if (this.Clipboard is { } clipboard && tab.FilePath is { } path)
            {
                await clipboard.SetTextAsync(path);
                tab.ViewModel.Status = string.Format(CultureInfo.CurrentCulture, WindowStrings.Status_Copied, path);
            }
        };
        menu.Items.Add(copyPath);
        MenuItem showInFolder = new() { Header = OperatingSystem.IsMacOS() ? WindowStrings.Menu_ShowInFinder : WindowStrings.Menu_ShowInFolder, IsEnabled = tab.FilePath != null, Icon = new TodoIcon { Kind = "open" } };
        showInFolder.Click += (_, _) => this.ShowInFolder(tab.FilePath);
        menu.Items.Add(showInFolder);
        menu.ShowAt(target, showAtPointer: true);
    }

    // Renames the sheet's file in its folder, with its pasted images folder (name.assets), and keeps the tab as it is:
    // caret, scroll and undo stay. A name already taken in the folder is refused rather than overwritten.
    private async Task RenameSheet(SheetTab tab)
    {
        if (tab.FilePath is not { } path || tab.HasConflict)
        {
            return;
        }

        string folder = Path.GetDirectoryName(path)!;
        string stem = TodoImages.SheetStem(Path.GetFileName(path));
        string extension = Path.GetFileName(path)[stem.Length..];
        if (await this.AskName(stem) is not { } name)
        {
            return;
        }

        // "roadmap.todomark" typed in full: the extension stays the sheet's own.
        name = name.Trim();
        if (TodoLinks.Extensions.FirstOrDefault(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase)) is { } typed)
        {
            name = name[..^typed.Length];
        }

        if (name.Length == 0 || name == stem)
        {
            return;
        }

        string target = Path.Combine(folder, name + extension);
        // Windows drops a trailing dot or space without a word, which would give another name than the one asked.
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.EndsWith('.') || name.EndsWith(' '))
        {
            this.ShowMessage(WindowStrings.Tab_Rename, WindowStrings.Rename_Invalid);
            return;
        }

        // A change of case only ("plans" to "Plans") is the same file on Windows and macOS, so it is not "taken"; on a
        // file system that tells them apart, another file with exactly that name is.
        // Each move done, undone in reverse when a later one fails: the sheet keeps its name, its photos and its tab.
        List<(string Done, string Back, bool IsFolder)> undo = [];
        try
        {
            bool caseOnly = string.Equals(target, path, StringComparison.OrdinalIgnoreCase);
            if (File.Exists(target) && (!caseOnly || Directory.EnumerateFiles(folder).Any(f => Path.GetFileName(f) == name + extension)))
            {
                this.ShowMessage(WindowStrings.Tab_Rename, string.Format(CultureInfo.CurrentCulture, WindowStrings.Rename_Taken, name + extension));
                return;
            }

            // Unsaved edits stay unsaved when autosave is off: the file moves as it is on disk, the tab stays marked.
            tab.SaveIfAutosave();
            File.Move(path, target);
            undo.Add((target, path, false));
            string assets = Path.Combine(folder, stem + ".assets");
            string assetsTarget = Path.Combine(folder, name + ".assets");
            List<(string Old, string New)> moves = [(path, target)];
            bool assetsCaseOnly = string.Equals(assets, assetsTarget, StringComparison.OrdinalIgnoreCase);

            // A folder the sheet names itself ("set images") stays where it is: only the default name.assets follows.
            bool ownFolder = TodoSettings.Get(tab.ViewModel.Document, TodoSettings.Images).Trim().Length > 0;
            if (!ownFolder && Directory.Exists(assets) && (assetsCaseOnly || !Directory.Exists(assetsTarget)))
            {
                // A change of case alone goes through another name, or the file system sees nothing to do.
                if (assetsCaseOnly)
                {
                    string through = assets + ".renaming";
                    Directory.Move(assets, through);
                    undo.Add((through, assets, true));
                    Directory.Move(through, assetsTarget);
                    undo[^1] = (assetsTarget, assets, true);
                }
                else
                {
                    Directory.Move(assets, assetsTarget);
                    undo.Add((assetsTarget, assets, true));
                }

                moves.Add((assets, assetsTarget));
            }

            tab.AttachFile(target);
            undo.Clear();
            int others = this.FollowLinks(tab, path, target, moves, copied: false);
            this.settings.ReplacePath(path, target);
            this.PersistOpenSheets();
            this.RefreshRecent();
            tab.ViewModel.Status = string.Format(CultureInfo.CurrentCulture, others switch { 0 => WindowStrings.Rename_Done, 1 => WindowStrings.Rename_DoneLinks_One, _ => WindowStrings.Rename_DoneLinks }, name + extension, others);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            for (int k = undo.Count - 1; k >= 0; k--)
            {
                try
                {
                    if (undo[k].IsFolder)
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
                    Program.Log(back);
                }
            }

            this.ShowMessage(WindowStrings.Tab_Rename, ex.Message);
        }
    }

    // Links follow a sheet that was renamed or moved: its own (relative ones are measured from its new folder, its images
    // folder follows it) and, when it moved rather than was copied, those of the other open sheets pointing at it. Sheets
    // that aren't open keep their links as they are. Returns how many other sheets changed.
    private int FollowLinks(SheetTab moved, string oldPath, string newPath, IReadOnlyList<(string Old, string New)> moves, bool copied)
    {
        string own = TodoLinkRewriter.Rewrite(moved.ViewModel.Text, oldPath, newPath, moves);
        if (own != moved.ViewModel.Text)
        {
            moved.View.ReplaceText(own);
            moved.SaveIfAutosave();
        }

        if (copied)
        {
            return 0;
        }

        int changed = 0;
        foreach (SheetTab other in this.model.Tabs.Where(t => !ReferenceEquals(t, moved) && t.FilePath != null && !t.HasConflict))
        {
            string text = TodoLinkRewriter.Rewrite(other.ViewModel.Text, other.FilePath!, other.FilePath!, moves);
            if (text != other.ViewModel.Text)
            {
                other.View.ReplaceText(text);
                other.SaveIfAutosave();
                changed++;
            }
        }

        return changed;
    }

    // The new name, without the extension; null when cancelled or left empty.
    private Task<string?> AskName(string current)
    {
        TaskCompletionSource<string?> result = new();
        Window dialog = new()
        {
            Title = WindowStrings.Tab_Rename,
            Width = 400,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        TextBox box = new() { Text = current, [AutomationProperties.NameProperty] = WindowStrings.Rename_Name };
        Button ok = new() { Content = WindowStrings.Tab_Rename, IsDefault = true };
        Button cancel = new() { Content = WindowStrings.Common_Cancel, IsCancel = true };
        ok.Click += (_, _) =>
        {
            string name = (box.Text ?? string.Empty).Trim();
            result.TrySetResult(name.Length == 0 ? null : name);
            dialog.Close();
        };
        cancel.Click += (_, _) => dialog.Close();
        dialog.Closed += (_, _) => result.TrySetResult(null);
        dialog.Opened += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            box.Focus();
            box.SelectAll();
        }, DispatcherPriority.Input);
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = WindowStrings.Rename_Name },
                box,
                TodoDialogButtons.Row(ok, cancel),
            },
        };
        _ = dialog.ShowDialog(this);
        return result.Task;
    }

    // Pinned sheets sit together at the front, in the order they were pinned; unpinning puts the sheet right after them.
    private void SetPinned(SheetTab tab, bool pinned)
    {
        int from = this.model.Tabs.IndexOf(tab);
        tab.IsPinned = false;
        int to = this.model.Tabs.Count(static t => t.IsPinned);
        if (from >= 0 && from != to)
        {
            this.model.Tabs.Move(from, to);
        }

        tab.IsPinned = pinned;
        this.tabPanel?.InvalidateMeasure();
        this.PersistOpenSheets();
    }

    private async Task CloseSheets(List<SheetTab> tabs)
    {
        foreach (SheetTab tab in tabs)
        {
            await this.RequestClose(tab);
        }
    }

    private void OnTabStripPressed(object? sender, PointerPressedEventArgs e)
    {
        this.EndTabDrag();
        if (!e.GetCurrentPoint(this.TabStrip).Properties.IsLeftButtonPressed || e.Source is not Visual source || IsOnCloseButton(source))
        {
            return;
        }

        // The press lands on a visual inside the tab; its DataContext is the tab.
        if (source is StyledElement { DataContext: SheetTab tab } && this.model.Tabs.Count > 1)
        {
            this.pressedTab = tab;
            this.pressedAt = e.GetPosition(this.TabStrip);
        }
    }

    private void OnTabStripMoved(object? sender, PointerEventArgs e)
    {
        if (this.pressedTab is not { } tab)
        {
            return;
        }

        Point at = e.GetPosition(this.TabStrip);
        if (!this.draggingTab)
        {
            if (Math.Abs(at.X - this.pressedAt.X) < TabDragThreshold)
            {
                return;
            }

            // The strip takes the pointer: the moved tab's own button is rebuilt on every move and would lose it. The
            // button then sees no release, so the drag ends without a click.
            this.draggingTab = true;
            e.Pointer.Capture(this.TabStrip);
            this.Activate(tab);
        }

        // Only the tabs in the strip count (some may be in the "+N" list): the tab moves when the pointer passes the middle
        // of a shown neighbour, to just past that neighbour in the collection. Right after a move the rebuilt tabs have no
        // size until the next layout: a move in that gap waits, or every tab would count as passed.
        int from = this.model.Tabs.IndexOf(tab);
        List<int> shown = [];
        int passed = 0;
        for (int i = 0; i < this.model.Tabs.Count; i++)
        {
            if (i == from || this.tabPanel?.IsShown(i) == false || this.TabStrip.ContainerFromIndex(i) is not Control container || container.TranslatePoint(default, this.TabStrip) is not { } origin)
            {
                continue;
            }

            if (container.Bounds.Width <= 0)
            {
                e.Handled = true;
                return;
            }

            shown.Add(i);
            if (at.X > origin.X + (container.Bounds.Width / 2))
            {
                passed++;
            }
        }

        // Where it is now among the shown tabs: the shown neighbours to its left.
        int left = shown.Count(i => i < from);
        int to = passed > left ? shown[passed - 1] : passed < left ? shown[passed] : from;

        // Pinned sheets stay together at the front: a pinned tab moves among them, any other only after them.
        int pinnedCount = this.model.Tabs.Count(static t => t.IsPinned);
        to = tab.IsPinned ? Math.Min(to, pinnedCount - 1) : Math.Max(to, pinnedCount);
        if (to != from)
        {
            this.model.Tabs.Move(from, to);
        }

        e.Handled = true;
    }

    private void OnTabStripReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (this.draggingTab)
        {
            e.Handled = true;
            e.Pointer.Capture(null);
            this.EndTabDrag();
            this.PersistOpenSheets();
        }

        this.pressedTab = null;
    }

    private void EndTabDrag()
    {
        this.draggingTab = false;
        this.pressedTab = null;
    }

    // A task dragged out of a sheet's list: the other sheet whose tab is under the pointer, that tab marked as the place it
    // will land; a null pointer (the drag ended) clears the mark.
    private TodoWorkspaceViewModel? SheetTabAt(SheetTab from, PointerEventArgs? e)
    {
        SheetTab? target = null;
        if (e != null)
        {
            Point at = e.GetPosition(this.TabStrip);
            if (new Rect(this.TabStrip.Bounds.Size).Contains(at) && this.TabStrip.InputHitTest(at) is Visual hit
                && hit.GetSelfAndVisualAncestors().OfType<StyledElement>().FirstOrDefault(static s => s.DataContext is SheetTab)?.DataContext is SheetTab tab
                && !ReferenceEquals(tab, from))
            {
                target = tab;
            }
        }

        // The tab buttons are walked only when the target changes, not on every pointer move.
        if (!ReferenceEquals(target, this.dropTargetTab))
        {
            this.dropTargetTab = target;
            foreach (Button button in this.TabStrip.GetVisualDescendants().OfType<Button>().Where(static b => b.Classes.Contains("tab")))
            {
                button.Classes.Set("droptarget", target != null && ReferenceEquals(button.DataContext, target));
            }
        }

        return target?.ViewModel;
    }

    private SheetTab? dropTargetTab;

    private static bool IsOnCloseButton(Visual source)
    {
        for (Visual? v = source; v != null; v = v.GetVisualParent())
        {
            if (v is Button button && button.Classes.Contains("tabclose"))
            {
                return true;
            }
        }

        return false;
    }
}
