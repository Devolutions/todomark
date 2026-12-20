namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.Linq;
using Devolutions.Todomark.Views.Resources;
using static Devolutions.Todomark.Views.ViewText;
using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Input;
using global::Avalonia.Interactivity;
using global::Avalonia.Media;
using global::Avalonia.Media.Imaging;
using global::Avalonia.VisualTree;

// Board: dragging a card onto another column gives the task that column's status, the same edit as the status menu.
// Within its own column it moves to the gap nearest the pointer, shown by a line while dragging.
public partial class TodoWorkspaceView
{
    private const double BoardDragThreshold = 6;

    // Half the space below a card (its bottom margin): the drop line sits in the middle of the gap.
    private const double BoardCardGap = 4;

    private (TodoRowViewModel Row, Border Card, Point Start)? boardPress;

    // A finger that moves at once is scrolling the board; one that rests on a card this long first picks the card up.
    private static readonly TimeSpan BoardTouchHold = TimeSpan.FromMilliseconds(350);

    // When a finger pressed the card, or null for a mouse or a pen.
    private DateTime? boardTouchStart;

    private bool boardDragging;

    private Border? boardTarget;

    private Thickness boardTargetPadding;

    // A picture of the dragged card that follows the pointer, held where it was grabbed.
    private Border? boardGhost;

    private Point boardGrab;

    private Point? boardPointer;

    // Hit-tested now rather than kept from the last move: after a key edits a card the board is rebuilt under a pointer
    // that has not moved, and the wheel scrolls other cards under it.
    private Border? HoveredCard() =>
        this.boardPointer is { } at && !this.boardDragging && FindClassed(this.BoardScroller.InputHitTest(at) as Visual, "card") is { DataContext: TodoRowViewModel } card ? card : null;

    private sealed record BoardGap(TodoRowViewModel Target, bool After, Point Line, double Width);

    private void InitializeBoardDrag()
    {
        // Tunnel and handled-too: the card's buttons would otherwise keep the press for their own click.
        this.BoardScroller.AddHandler(PointerPressedEvent, this.OnBoardPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        this.BoardScroller.AddHandler(PointerMovedEvent, this.OnBoardMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        this.BoardScroller.AddHandler(PointerReleasedEvent, this.OnBoardReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        this.BoardScroller.AddHandler(PointerCaptureLostEvent, (_, _) => this.EndBoardDrag(), RoutingStrategies.Direct);

        // Where the pointer is over the board, for the keys of the card under it.
        this.BoardScroller.AddHandler(PointerMovedEvent, (_, e) => this.boardPointer = e.GetPosition(this.BoardScroller), RoutingStrategies.Tunnel, handledEventsToo: true);
        this.BoardScroller.PointerExited += (_, _) => this.boardPointer = null;

        // A selection holds line numbers of one version of the sheet: any edit, or leaving the board, drops it, but an edit
        // of the selected cards alone (a colour from the panel, the bar or the keys) keeps it (ApplyLines).
        this.Editor.TextChanged += (_, _) =>
        {
            if (this.boardSelection.Count > 0 && !this.keepBoardSelection)
            {
                this.ClearBoardSelection();
            }
        };
        this.BoardScroller.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && !this.BoardScroller.IsVisible && this.boardSelection.Count > 0)
            {
                this.ClearBoardSelection();
            }
        };

        // The window resizes or the columns change: both end in a layout pass.
        this.BoardLanes.LayoutUpdated += (_, _) => this.SetBoardWidth();

        // Shown again after another view: its width was unknown while hidden, so the columns were measured against no width
        // at all and took the widest card's line. The width is set as soon as the board has a size again.
        this.BoardScroller.SizeChanged += (_, _) => this.SetBoardWidth();
        this.BoardScroller.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && this.BoardScroller.IsVisible)
            {
                global::Avalonia.Threading.Dispatcher.UIThread.Post(this.SetBoardWidth, global::Avalonia.Threading.DispatcherPriority.Loaded);
            }
        };
    }

    // Narrowest a column gets, its margin included, before the board scrolls sideways instead of squeezing the words.
    private const double MinBoardColumn = 210;

    // The columns share the visible width, but never get narrower than MinBoardColumn.
    private void SetBoardWidth()
    {
        int columns = this.viewModel?.Lanes.Select(static l => l.Columns.Count).DefaultIfEmpty(0).Max() ?? 0;
        double visible = this.BoardScroller.Bounds.Width - this.BoardLanes.Margin.Left - this.BoardLanes.Margin.Right;
        double width = columns == 0 || visible <= 0 ? double.NaN : Math.Floor(Math.Max(visible, columns * MinBoardColumn));
        double current = this.BoardLanes.Width;
        bool same = double.IsNaN(width) ? double.IsNaN(current) : Math.Abs(width - current) <= 0.5;
        if (!same)
        {
            this.BoardLanes.Width = width;
        }
    }

    private void OnBoardPressed(object? sender, PointerPressedEventArgs e)
    {
        // Keyboard focus stays in the sheet, so Ctrl+Z after a drop or a status change reaches the view's undo.
        if (!this.BoardScroller.IsKeyboardFocusWithin)
        {
            this.BoardScroller.Focus();
        }

        if (e.GetCurrentPoint(this.BoardScroller).Properties.IsLeftButtonPressed
            && FindClassed(e.Source as Visual, "card") is { DataContext: TodoRowViewModel row } card)
        {
            // Ctrl/Shift+click selects instead of opening; the card's own buttons must not see that press or its release.
            if (this.ToggleBoardSelection(row, e.KeyModifiers))
            {
                this.boardToggled = true;
                e.Handled = true;
                return;
            }

            // A double-click anywhere on the card edits it, as a click on its words does; its box and badges keep theirs.
            if (e.ClickCount == 2 && !row.IsEditing && this.viewModel != null
                && !((e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<Button>().Any(static b => b.Classes.Contains("box") || b.Classes.Contains("badge")) ?? false))
            {
                this.boardPress = null;
                this.viewModel.StartEdit(row);
                e.Handled = true;
                return;
            }

            this.boardPress = (row, card, e.GetPosition(this.BoardScroller));
            this.boardTouchStart = e.Pointer.Type == PointerType.Touch ? DateTime.UtcNow : null;
        }
    }

    private bool boardToggled;

    private void OnBoardMoved(object? sender, PointerEventArgs e)
    {
        if (this.boardPress is not { } press)
        {
            return;
        }

        Point at = e.GetPosition(this.BoardScroller);
        if (!this.boardDragging)
        {
            Vector moved = at - press.Start;
            if (System.Math.Abs(moved.X) < BoardDragThreshold && System.Math.Abs(moved.Y) < BoardDragThreshold)
            {
                return;
            }

            // A swipe: the board scrolls under the finger and the card stays where it is.
            if (this.boardTouchStart is { } touched && DateTime.UtcNow - touched < BoardTouchHold)
            {
                this.boardPress = null;
                this.boardTouchStart = null;
                return;
            }

            this.boardDragging = true;
            this.ShowBoardGhost(press.Card, press.Start);
            if (press.Card.Child is Control content)
            {
                content.Opacity = 0.3;
            }

            this.BoardScroller.Cursor = new Cursor(StandardCursorType.DragMove);
            e.Pointer.Capture(this.BoardScroller);
        }

        if (this.boardGhost != null && this.BoardScroller.TranslatePoint(at, this.BoardDragLayer) is { } onLayer)
        {
            Canvas.SetLeft(this.boardGhost, onLayer.X - this.boardGrab.X);
            Canvas.SetTop(this.boardGhost, onLayer.Y - this.boardGrab.Y);
        }

        // The line shows where it lands; another column, of another status or lane, also lights up.
        Border? column = this.ColumnAt(at);
        BoardGap? gap = this.BoardGapAt(column, at, press.Row);
        this.HighlightBoardTarget(column != null && !ReferenceEquals(column, FindClassed(press.Card, "column")) ? column : null);
        this.ShowBoardDropLine(gap);
        e.Handled = true;
    }

    private void ShowBoardGhost(Border card, Point start)
    {
        double scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        PixelSize size = new(Math.Max(1, (int)Math.Ceiling(card.Bounds.Width * scale)), Math.Max(1, (int)Math.Ceiling(card.Bounds.Height * scale)));
        RenderTargetBitmap picture = new(size, new Vector(96 * scale, 96 * scale));
        picture.Render(card);
        this.boardGrab = this.BoardScroller.TranslatePoint(start, card) ?? default;
        this.boardGhost = new Border
        {
            Width = card.Bounds.Width,
            Height = card.Bounds.Height,
            CornerRadius = card.CornerRadius,
            BoxShadow = BoxShadows.Parse("0 8 20 0 #40000000"),
            Opacity = 0.95,
            RenderTransform = new RotateTransform(3),
            Child = new Image { Source = picture, Stretch = Stretch.Fill },
        };
        this.BoardDragLayer.Children.Add(this.boardGhost);
    }

    // The gap of the column nearest the pointer, as the card to land beside. None when the card would not move, or in a
    // closed column: it is sorted by when its cards were closed, so a manual order would not show.
    private BoardGap? BoardGapAt(Border? column, Point at, TodoRowViewModel dragged)
    {
        if (column is not { DataContext: TodoBoardColumnViewModel { IsClosed: false } }
            || dragged.Owner != null || (this.boardSelection.Count > 1 && this.boardSelection.Contains(dragged.Task.Line)))
        {
            return null;
        }

        List<(Border Card, TodoRowViewModel Row, Point Top)> cards = [];
        foreach (Border card in column.GetVisualDescendants().OfType<Border>())
        {
            if (card.Classes.Contains("card") && card.IsEffectivelyVisible && card.DataContext is TodoRowViewModel row && row.Owner == null
                && card.TranslatePoint(default, this.BoardScroller) is { } top)
            {
                cards.Add((card, row, top));
            }
        }

        cards.Sort(static (a, b) => a.Top.Y.CompareTo(b.Top.Y));
        if (cards.Count == 0)
        {
            return null;
        }

        int gap = cards.FindIndex(c => at.Y < c.Top.Y + (c.Card.Bounds.Height / 2));
        gap = gap < 0 ? cards.Count : gap;
        int from = cards.FindIndex(c => c.Row.Task.Line == dragged.Task.Line);
        if (from >= 0 && (gap == from || gap == from + 1))
        {
            return null;
        }

        bool after = gap == cards.Count;
        (Border anchor, TodoRowViewModel anchorRow, Point anchorTop) = after ? cards[^1] : cards[gap];
        double y = after ? anchorTop.Y + anchor.Bounds.Height + BoardCardGap : anchorTop.Y - BoardCardGap;
        return new BoardGap(anchorRow, after, new Point(anchorTop.X, y), anchor.Bounds.Width);
    }

    private void ShowBoardDropLine(BoardGap? gap)
    {
        if (gap == null || this.BoardScroller.TranslatePoint(gap.Line, this.BoardDragLayer) is not { } at)
        {
            this.BoardDropLine.IsVisible = false;
            return;
        }

        this.BoardDropLine.Width = gap.Width;
        Canvas.SetLeft(this.BoardDropLine, at.X);
        Canvas.SetTop(this.BoardDropLine, at.Y - (this.BoardDropLine.Height / 2));
        this.BoardDropLine.IsVisible = true;
    }

    private void OnBoardReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (this.boardToggled)
        {
            this.boardToggled = false;
            e.Handled = true;
            return;
        }

        if (!this.boardDragging || this.boardPress is not { } press)
        {
            TodoRowViewModel? clicked = this.boardPress?.Row;
            Border? clickedCard = this.boardPress?.Card;
            this.boardPress = null;
            if (this.boardSelection.Count > 0)
            {
                this.ClearBoardSelection();
            }

            if (clicked != null && clickedCard != null && !this.cardPressedOnButton)
            {
                this.FocusCard(clickedCard);
            }

            return;
        }

        e.Handled = true;
        Point drop = e.GetPosition(this.BoardScroller);
        Border? column = this.ColumnAt(drop);
        BoardGap? gap = this.BoardGapAt(column, drop, press.Row);
        this.EndBoardDrag();
        if (column is not { DataContext: TodoBoardColumnViewModel target } || this.viewModel == null)
        {
            return;
        }

        // Dragging one of the selected cards moves all of them, in one edit.
        if (this.boardSelection.Count > 1 && this.boardSelection.Contains(press.Row.Task.Line))
        {
            List<int> lines = [.. this.boardSelection];
            if (this.ApplyBulk(TodoBulkAction.Status, target.Status.ToString(), lines))
            {
                this.viewModel.Status = TodoWorkspaceViewModel.Undoable(Fmt(ViewStrings.Status_Moved_Tasks_To, Plural.Pick(lines.Count, ViewStrings.Tasks_One, ViewStrings.Tasks_Other), target.StatusName));
            }

            this.ClearBoardSelection();
        }
        else if (press.Row.Owner != null || FindClassed(press.Card, "column") is not { DataContext: TodoBoardColumnViewModel source })
        {
            // Another sheet's card: its status only, in its own file.
            this.viewModel.SetRowStatus(press.Row, target.Status);
            this.viewModel.Status = TodoWorkspaceViewModel.Undoable(Fmt(ViewStrings.Status_Moved_To, target.StatusName));
        }
        else if (this.viewModel.MoveCard(press.Row, source.Lane, target, gap?.Target.Task, gap?.After ?? false))
        {
            // Into the gap the line showed, and into the drop column's lane and status.
            bool sameColumn = source.Lane == target.Lane && source.Status == target.Status;
            string where = source.Lane == target.Lane ? target.StatusName : target.Lane + " · " + target.StatusName;
            this.viewModel.Status = TodoWorkspaceViewModel.Undoable(sameColumn ? ViewStrings.Status_Card_Reordered : Fmt(ViewStrings.Status_Moved_To, where));
        }
    }

    private void EndBoardDrag()
    {
        if (this.boardPress is { Card.Child: Control content })
        {
            content.Opacity = 1;
        }

        if (this.boardGhost != null)
        {
            ((this.boardGhost.Child as Image)?.Source as IDisposable)?.Dispose();
            this.BoardDragLayer.Children.Remove(this.boardGhost);
            this.boardGhost = null;
        }

        this.BoardDropLine.IsVisible = false;
        this.boardPress = null;
        this.boardTouchStart = null;
        this.boardDragging = false;
        this.HighlightBoardTarget(null);
        this.BoardScroller.Cursor = null;
    }

    private void HighlightBoardTarget(Border? column)
    {
        if (ReferenceEquals(column, this.boardTarget))
        {
            return;
        }

        if (this.boardTarget != null)
        {
            this.boardTarget.ClearValue(Border.BorderBrushProperty);
            this.boardTarget.ClearValue(Border.BorderThicknessProperty);
            this.boardTarget.Padding = this.boardTargetPadding;
        }

        this.boardTarget = column;
        if (column != null)
        {
            // The padding gives back what the border takes, so the cards don't shift while hovering. It is a local value
            // from the markup, so it is put back rather than cleared.
            this.boardTargetPadding = column.Padding;
            column.BorderBrush = this.FindBrush("accent-brand-500") ?? Brushes.DodgerBlue;
            column.BorderThickness = new Thickness(2);
            column.Padding = new Thickness(column.Padding.Left - 2, column.Padding.Top - 2, column.Padding.Right - 2, column.Padding.Bottom - 2);
        }
    }

    // The column under the pointer, or the one whose width it is in, below it in the same lane: an empty column is short.
    private Border? ColumnAt(Point point)
    {
        if (FindClassed(this.BoardScroller.InputHitTest(point) as Visual, "column") is { } hit)
        {
            return hit;
        }

        return this.BoardScroller.GetVisualDescendants().OfType<Border>()
            .Where(b => b.Classes.Contains("column") && b.IsEffectivelyVisible)
            .Select(b => (Column: b, Top: b.TranslatePoint(default, this.BoardScroller), Lane: b.FindAncestorOfType<StackPanel>()))
            .Where(x => x.Top is { } top && point.X >= top.X && point.X <= top.X + x.Column.Bounds.Width && point.Y >= top.Y
                && x.Lane?.TranslatePoint(new Point(0, x.Lane.Bounds.Height), this.BoardScroller) is { } laneBottom && point.Y <= laneBottom.Y)
            .Select(static x => x.Column)
            .FirstOrDefault();
    }

    private static Border? FindClassed(Visual? from, string className) =>
        from?.GetSelfAndVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains(className));
}
