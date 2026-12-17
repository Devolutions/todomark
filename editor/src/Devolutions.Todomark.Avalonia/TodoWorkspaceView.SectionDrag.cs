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
using global::Avalonia.VisualTree;

// Dragging a name in the side panel's Sections list moves the whole section in the sheet, sub-sections included, before
// the section it is dropped on (or to the end, below the last one). A line shows where it lands.
public partial class TodoWorkspaceView
{
    private TodoSectionItem? sectionPressed;

    private Point sectionPressPoint;

    private bool sectionDragging;

    // Set when a drag ends, so the Tapped that follows the release does not also jump to the section.
    private bool sectionJustDragged;

    private void InitializeSectionDrag()
    {
        this.SectionList.AddHandler(PointerPressedEvent, this.OnSectionPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        this.SectionList.AddHandler(PointerMovedEvent, this.OnSectionPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        this.SectionList.AddHandler(PointerReleasedEvent, this.OnSectionPointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        this.SectionList.AddHandler(PointerCaptureLostEvent, (_, _) => this.EndSectionDrag(), RoutingStrategies.Bubble, handledEventsToo: true);
        this.SectionList.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (this.sectionDragging && e.Key == Key.Escape)
            {
                this.EndSectionDrag();
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
    }

    private void OnSectionPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        this.sectionJustDragged = false;
        this.sectionPressed = e.GetCurrentPoint(this.SectionList).Properties.IsLeftButtonPressed
            ? (e.Source as Control)?.DataContext as TodoSectionItem
            : null;
        this.sectionPressPoint = e.GetPosition(this.SectionList);
    }

    private void OnSectionPointerMoved(object? sender, PointerEventArgs e)
    {
        if (this.sectionPressed == null || !e.GetCurrentPoint(this.SectionList).Properties.IsLeftButtonPressed)
        {
            return;
        }

        Point point = e.GetPosition(this.SectionList);
        if (!this.sectionDragging)
        {
            if (Math.Abs(point.Y - this.sectionPressPoint.Y) < 6 && Math.Abs(point.X - this.sectionPressPoint.X) < 6)
            {
                return;
            }

            this.sectionDragging = true;
            e.Pointer.Capture(this.SectionList);
            this.SectionList.Cursor = new Cursor(StandardCursorType.Hand);
        }

        this.ShowSectionDropLine(this.SectionDropTarget(point));
        e.Handled = true;
    }

    private void OnSectionPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!this.sectionDragging || this.sectionPressed is not { } moving || this.viewModel == null)
        {
            this.sectionPressed = null;
            return;
        }

        (TodoSectionItem? before, _) = this.SectionDropTarget(e.GetPosition(this.SectionList));
        this.EndSectionDrag();
        this.sectionJustDragged = true;
        e.Handled = true;

        this.viewModel.SetText(this.Editor.Text);
        TodoDocument doc = this.viewModel.Document;
        int source = this.viewModel.CurrentLineOf(moving);
        int? target = before == null ? null : this.viewModel.CurrentLineOf(before);
        (List<string> lines, int line) = TodoEdits.MoveSection(doc, source, target);
        if (lines.SequenceEqual(doc.Lines))
        {
            return;
        }

        this.ApplyLines(lines, line, 0);

        // Back to the sheet, so Ctrl+Z undoes the move as the status line says.
        this.Editor.TextArea.Focus();
        this.viewModel.Status = TodoWorkspaceViewModel.Undoable(before == null ? Fmt(ViewStrings.Status_SectionMoved_End, moving.Name) : Fmt(ViewStrings.Status_SectionMoved_Before, moving.Name, before.Name));
    }

    private void EndSectionDrag()
    {
        if (this.sectionDragging)
        {
            this.sectionDragging = false;
            this.SectionList.Cursor = null;
            this.SectionDropLine.IsVisible = false;
        }

        this.sectionPressed = null;
    }

    // The item the pointer is above the middle of, or none past the last one: the section lands before it.
    private (TodoSectionItem? Before, double Y) SectionDropTarget(Point point)
    {
        List<(TodoSectionItem Item, Rect Bounds)> rows = [];
        foreach (Control container in this.SectionList.GetRealizedContainers())
        {
            if (container.DataContext is TodoSectionItem item && container.TranslatePoint(default, this.SectionList) is { } top)
            {
                rows.Add((item, new Rect(top, container.Bounds.Size)));
            }
        }

        rows.Sort(static (a, b) => a.Bounds.Y.CompareTo(b.Bounds.Y));
        foreach ((TodoSectionItem item, Rect bounds) in rows)
        {
            if (point.Y < bounds.Center.Y)
            {
                return (item, bounds.Y);
            }
        }

        if (rows.Count == 0)
        {
            return (null, 0);
        }

        // Past the realized rows of a scrolled list there are more sections: end only below the real last one.
        TodoSectionItem last = rows[^1].Item;
        bool isLast = this.viewModel != null && ReferenceEquals(this.viewModel.Sections.LastOrDefault(), last);
        return (isLast ? null : this.viewModel!.Sections[this.viewModel.Sections.IndexOf(last) + 1], rows[^1].Bounds.Bottom);
    }

    private void ShowSectionDropLine((TodoSectionItem? Before, double Y) target)
    {
        bool inPlace = this.sectionPressed is { } moving && (ReferenceEquals(target.Before, moving) || this.IsInsideSection(moving, target.Before));
        if (inPlace)
        {
            this.SectionDropLine.IsVisible = false;
            return;
        }

        // The line shares the list's grid row, so its top margin is measured from that row: the list's own y plus its
        // top margin. Measured from the whole grid it landed lower by the height of the rows above.
        this.SectionDropLine.Margin = new Thickness(14, Math.Max(0, target.Y + this.SectionList.Margin.Top - 1), 14, 0);
        this.SectionDropLine.IsVisible = true;
    }

    // A drop on one of the dragged section's own sub-sections changes nothing, so it shows no line.
    private bool IsInsideSection(TodoSectionItem moving, TodoSectionItem? target)
    {
        if (target == null || this.viewModel == null)
        {
            return false;
        }

        IList<TodoSectionItem> all = this.viewModel.Sections;
        int from = all.IndexOf(moving);
        int to = all.IndexOf(target);
        return to > from && all.Skip(from + 1).Take(to - from).All(s => s.Entry.Level > moving.Entry.Level);
    }
}
