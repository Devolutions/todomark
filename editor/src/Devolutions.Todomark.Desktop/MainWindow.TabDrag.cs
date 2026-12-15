namespace Devolutions.Todomark.Desktop;

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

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

        // The new place is the number of other tabs whose middle the pointer has passed. Right after a move the rebuilt tabs
        // have no size until the next layout: a move in that gap waits, or every tab would count as passed.
        int from = this.model.Tabs.IndexOf(tab);
        int to = 0;
        for (int i = 0; i < this.model.Tabs.Count; i++)
        {
            if (i == from || this.TabStrip.ContainerFromIndex(i) is not Control container || container.TranslatePoint(default, this.TabStrip) is not { } origin)
            {
                continue;
            }

            if (container.Bounds.Width <= 0)
            {
                e.Handled = true;
                return;
            }

            if (at.X > origin.X + (container.Bounds.Width / 2))
            {
                to++;
            }
        }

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
