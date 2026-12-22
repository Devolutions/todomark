namespace Devolutions.Todomark.Views;

using System;
using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Input;
using global::Avalonia.Interactivity;
using global::Avalonia.Media;
using global::Avalonia.Threading;
using global::Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;

// Selecting with a finger in the phone's notes: a word held or tapped twice is selected, and a handle at each end moves
// that end, over several lines and past the edge of the screen.
public partial class TodoWorkspaceView
{
    private const double HandleSize = 18;

    // How much around a handle still takes the finger.
    private const double HandleReach = 44;

    // Of which on the other side of the edge, so one at the margin of the page can still be taken.
    private const double HandleInset = 12;

    private readonly Canvas notesHandles = new() { IsVisible = false, ClipToBounds = true };

    private Border? startHandle;

    private Border? endHandle;

    private bool handlesPending;

    // The end that stays while the other is dragged, where the finger is, and how far from the text's middle it took hold.
    private (int Anchor, Point At, Vector Grip)? handleDrag;

    private DispatcherTimer? handleScroll;

    public bool HasNotesSelection => this.IsNotes && this.Editor.SelectionLength > 0;

    // Text was selected, or no longer is: the host changes its bar of keys.
    public event Action? NotesSelectionChanged;

    public void CutNotes() => this.Editor.Cut();

    public void CopyNotes() => this.Editor.Copy();

    // As the desktop pastes: a list copied from Markdown and others arrives as tasks.
    public void PasteNotes() => this.PasteConverted();

    public void SelectAllNotes() => this.Editor.SelectAll();

    private void InitializeHandles(TextArea area)
    {
        if (this.Editor.Parent is not Grid grid)
        {
            return;
        }

        Grid.SetRow(this.notesHandles, Grid.GetRow(this.Editor));
        Grid.SetColumn(this.notesHandles, Grid.GetColumn(this.Editor));
        Grid.SetColumnSpan(this.notesHandles, Grid.GetColumnSpan(this.Editor));
        grid.Children.Insert(grid.Children.IndexOf(this.Editor) + 1, this.notesHandles);
        this.startHandle = this.Handle(start: true);
        this.endHandle = this.Handle(start: false);
        this.handleScroll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        this.handleScroll.Tick += (_, _) => this.ScrollWithHandle();
        area.AddHandler(PointerMovedEvent, this.OnHandleMoved, RoutingStrategies.Tunnel);
        area.AddHandler(PointerReleasedEvent, this.OnHandleReleased, RoutingStrategies.Tunnel);
        area.PointerCaptureLost += (_, _) => this.EndHandle();
        area.SelectionChanged += (_, _) =>
        {
            if (this.IsNotes)
            {
                this.QueueHandles();
                this.NotesSelectionChanged?.Invoke();
            }
        };
        area.TextView.ScrollOffsetChanged += (_, _) => this.QueueHandles();
        area.TextView.VisualLinesChanged += (_, _) => this.QueueHandles();
    }

    private Border Handle(bool start)
    {
        // A drop hanging from the text, its corner on the selection's edge.
        double r = HandleSize / 2;
        Border drop = new()
        {
            Width = HandleSize,
            Height = HandleSize,
            Margin = start ? new Thickness(0, 0, HandleInset, 0) : new Thickness(HandleInset, 0, 0, 0),
            CornerRadius = start ? new CornerRadius(r, 0, r, r) : new CornerRadius(0, r, r, r),
            HorizontalAlignment = start ? global::Avalonia.Layout.HorizontalAlignment.Right : global::Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Top,
        };
        Border handle = new() { Width = HandleReach, Height = HandleReach, Background = Brushes.Transparent, Child = drop };
        handle.PointerPressed += (_, e) =>
        {
            ISegment selected = this.Editor.TextArea.Selection.SurroundingSegment;
            if (selected == null || this.HandlePoint(start ? selected.Offset : selected.EndOffset) is not { } edge)
            {
                return;
            }

            // Held here, a finger drags the handle and never scrolls the page.
            e.Handled = true;
            e.PreventGestureRecognition();

            // The text follows the finger, not the handle: it keeps the focus when the finger lifts, and so the keyboard.
            e.Pointer.Capture(this.Editor.TextArea);
            Point at = e.GetPosition(this.Editor);
            double middle = this.Editor.TextArea.TextView.DefaultLineHeight / 2;
            this.handleDrag = (start ? selected.EndOffset : selected.Offset, at, at - new Point(edge.X, edge.Y - middle));
            this.handleScroll!.Start();
        };
        this.notesHandles.Children.Add(handle);
        return handle;
    }

    private void OnHandleMoved(object? sender, PointerEventArgs e)
    {
        if (this.handleDrag is { } drag)
        {
            e.Handled = true;
            this.handleDrag = (drag.Anchor, e.GetPosition(this.Editor), drag.Grip);
            this.MoveHandle();
        }
    }

    private void OnHandleReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (this.handleDrag != null)
        {
            e.Handled = true;
            e.Pointer.Capture(null);
            this.EndHandle();
        }
    }

    private void EndHandle()
    {
        if (this.handleDrag == null)
        {
            return;
        }

        this.handleDrag = null;
        this.handleScroll?.Stop();
        this.QueueHandles();
    }

    private void MoveHandle()
    {
        if (this.handleDrag is not { } drag || this.Editor.GetPositionFromPoint(drag.At - drag.Grip) is not { } position)
        {
            return;
        }

        int at = this.Editor.Document.GetOffset(position.Location);
        if (at != drag.Anchor)
        {
            this.SelectNotes(Math.Min(at, drag.Anchor), Math.Max(at, drag.Anchor));
        }
    }

    // A handle held near the top or the bottom scrolls the page, and the selection goes on with it.
    private void ScrollWithHandle()
    {
        if (this.handleDrag is not { } drag)
        {
            return;
        }

        const double Edge = 48;
        double step = drag.At.Y < Edge ? -14 : drag.At.Y > this.Editor.Bounds.Height - Edge ? 14 : 0;
        if (step != 0 && this.Editor.TextArea.TextView.FindAncestorOfType<ScrollViewer>() is { } scroller)
        {
            // The editor's own ScrollToVerticalOffset does nothing in AvaloniaEdit 12.
            scroller.Offset = new Vector(0, Math.Clamp(scroller.Offset.Y + step, 0, Math.Max(0, scroller.Extent.Height - scroller.Viewport.Height)));
            this.MoveHandle();
        }
    }

    // Once the lines are laid out: asking for a line's place while it is drawn would build it again.
    private void QueueHandles()
    {
        if (this.handlesPending || (!this.notesHandles.IsVisible && !this.HasNotesSelection))
        {
            return;
        }

        this.handlesPending = true;
        Dispatcher.UIThread.Post(
            () =>
            {
                this.handlesPending = false;
                this.PlaceHandles();
            },
            DispatcherPriority.Loaded);
    }

    private void PlaceHandles()
    {
        this.notesHandles.IsVisible = this.HasNotesSelection;
        if (!this.notesHandles.IsVisible || this.Editor.TextArea.Selection.SurroundingSegment is not { } selected)
        {
            return;
        }

        foreach ((Border? handle, int offset, double shift) in new[] { (this.startHandle, selected.Offset, HandleInset - HandleReach), (this.endHandle, selected.EndOffset, -HandleInset) })
        {
            Point? at = this.HandlePoint(offset);

            // Hidden, not removed, when scrolled away: it may be the one being dragged.
            ((Border)handle!.Child!).Background = this.TokenBrush("accent-brand-500");
            handle.Opacity = at == null ? 0 : 1;
            handle.IsHitTestVisible = at != null;
            if (at is { } point)
            {
                Canvas.SetLeft(handle, point.X + shift);
                Canvas.SetTop(handle, point.Y);
            }
        }
    }

    // The bottom of the text at an offset, in the editor's coordinates; null when that line is not on screen.
    private Point? HandlePoint(int offset)
    {
        TextView view = this.Editor.TextArea.TextView;
        TextLocation location = this.Editor.Document.GetLocation(Math.Min(offset, this.Editor.Document.TextLength));
        if (!view.VisualLinesValid || view.GetVisualLine(location.Line) == null)
        {
            return null;
        }

        Point bottom = view.GetVisualPosition(new TextViewPosition(location), VisualYPosition.TextBottom) - view.ScrollOffset;
        return bottom.Y < 0 || bottom.Y > view.Bounds.Height ? null : view.TranslatePoint(bottom, this.Editor);
    }
}
