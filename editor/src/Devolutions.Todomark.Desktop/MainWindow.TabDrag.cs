namespace Devolutions.Todomark.Desktop;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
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
        AutomationProperties.SetName(this.AllSheetsButton, "All open sheets, " + count + " not shown");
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

    // Right-click on a tab: close it, the others, or those to its right, as in a browser. Each unsaved sheet still asks.
    private void ShowTabMenu(SheetTab tab, Control target)
    {
        int index = this.model.Tabs.IndexOf(tab);
        List<SheetTab> others = [.. this.model.Tabs.Where(t => !ReferenceEquals(t, tab))];
        List<SheetTab> right = [.. this.model.Tabs.Skip(index + 1)];
        MenuFlyout menu = new() { Placement = PlacementMode.Pointer };
        MenuItem close = new() { Header = "Close", InputGesture = new KeyGesture(Key.W, TodoKeys.Command) };
        close.Click += (_, _) => _ = this.RequestClose(tab);
        menu.Items.Add(close);
        MenuItem closeOthers = new() { Header = "Close other sheets", IsEnabled = others.Count > 0 };
        closeOthers.Click += (_, _) => _ = this.CloseSheets(others);
        menu.Items.Add(closeOthers);
        MenuItem closeRight = new() { Header = "Close sheets to the right", IsEnabled = right.Count > 0 };
        closeRight.Click += (_, _) => _ = this.CloseSheets(right);
        menu.Items.Add(closeRight);
        menu.ShowAt(target, showAtPointer: true);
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
        if (passed > left)
        {
            this.model.Tabs.Move(from, shown[passed - 1]);
        }
        else if (passed < left)
        {
            this.model.Tabs.Move(from, shown[passed]);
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
