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
using global::Avalonia.VisualTree;

// Board: dragging a card onto another column gives the task that column's status, the same edit as the status menu.
public partial class TodoWorkspaceView
{
    private const double BoardDragThreshold = 6;

    private (TodoRowViewModel Row, Border Card, Point Start)? boardPress;

    private bool boardDragging;

    private Border? boardTarget;

    private Thickness boardTargetPadding;

    private void InitializeBoardDrag()
    {
        // Tunnel and handled-too: the card's buttons would otherwise keep the press for their own click.
        this.BoardScroller.AddHandler(PointerPressedEvent, this.OnBoardPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        this.BoardScroller.AddHandler(PointerMovedEvent, this.OnBoardMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        this.BoardScroller.AddHandler(PointerReleasedEvent, this.OnBoardReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        this.BoardScroller.AddHandler(PointerCaptureLostEvent, (_, _) => this.EndBoardDrag(), RoutingStrategies.Direct);

        // A selection holds line numbers of one version of the sheet: any edit, or leaving the board, drops it.
        this.Editor.TextChanged += (_, _) =>
        {
            if (this.boardSelection.Count > 0)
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

            this.boardPress = (row, card, e.GetPosition(this.BoardScroller));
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

            this.boardDragging = true;
            if (press.Card.Child is Control content)
            {
                content.Opacity = 0.4;
            }

            this.BoardScroller.Cursor = new Cursor(StandardCursorType.DragMove);
            e.Pointer.Capture(this.BoardScroller);
        }

        this.HighlightBoardTarget(this.ColumnAt(at));
        e.Handled = true;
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
        Border? column = this.ColumnAt(e.GetPosition(this.BoardScroller));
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
        else if (target.Status == press.Row.Task.Status.Char)
        {
            // Same column: dropped on a card, it goes above it or below it, whichever half the pointer is in.
            Point drop = e.GetPosition(this.BoardScroller);
            // A closed column is sorted by when its cards were closed, so a manual order would not show.
            if (!press.Row.Task.IsClosed && FindClassed(this.BoardScroller.GetVisualAt(drop), "card") is { DataContext: TodoRowViewModel over } card && over.Owner == null && press.Row.Owner == null
                && over.Task.Line != press.Row.Task.Line)
            {
                bool after = e.GetPosition(card).Y > card.Bounds.Height / 2;
                if (this.viewModel.MoveTaskNextTo(press.Row.Task, over.Task, after))
                {
                    this.viewModel.Status = TodoWorkspaceViewModel.Undoable(ViewStrings.Status_Card_Reordered);
                }
            }
        }
        else
        {
            this.viewModel.SetTaskStatus(press.Row.Task, target.Status);
            this.viewModel.Status = TodoWorkspaceViewModel.Undoable(Fmt(ViewStrings.Status_Moved_To, target.StatusName));
        }
    }

    private void EndBoardDrag()
    {
        if (this.boardPress is { Card.Child: Control content })
        {
            content.Opacity = 1;
        }

        this.boardPress = null;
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
