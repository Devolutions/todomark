namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.Linq;
using Devolutions.Todomark.Views.Resources;
using static Devolutions.Todomark.Views.ViewText;
using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Controls.Primitives;
using global::Avalonia.Controls.Primitives.PopupPositioning;
using global::Avalonia.Input;
using global::Avalonia.Layout;
using global::Avalonia.Media;
using global::Avalonia.VisualTree;

// Several tasks at once: Ctrl+click cards on the board (or select several lines in the list), then tag, categorize,
// assign, date or change the status of all of them in one edit that one Ctrl+Z reverts.
public partial class TodoWorkspaceView
{
    private static readonly (TodoBulkAction Action, string Label, string Prompt, string Tip)[] BulkButtons =
    [
        (TodoBulkAction.Tag, ViewStrings.Bulk_Tag, ViewStrings.Bulk_Tag_Prompt, ViewStrings.Bulk_Tag_Tip),
        (TodoBulkAction.Category, ViewStrings.Bulk_Category, ViewStrings.Bulk_Category_Prompt, ViewStrings.Bulk_Category_Tip),
        (TodoBulkAction.Person, ViewStrings.Bulk_Person, ViewStrings.Bulk_Person_Prompt, ViewStrings.Bulk_Person_Tip),
        (TodoBulkAction.Due, ViewStrings.Bulk_Due, ViewStrings.Bulk_Due_Prompt, ViewStrings.Bulk_Due_Tip),
        (TodoBulkAction.Status, ViewStrings.Bulk_Status, string.Empty, ViewStrings.Bulk_Status_Tip),
    ];

    // Task lines selected on the board, as line indexes of the parse the board was built from.
    private readonly HashSet<int> boardSelection = [];

    private Popup? boardBar;

    // The card last selected, where the keys return when the bar closes.
    private int lastBoardRow;

    // ---------- board selection ----------

    // Ctrl+click (or Shift+click) toggles a card. A plain press keeps the selection so it can be dragged; a plain click
    // that ends without a drag clears it (OnBoardReleased).
    private bool ToggleBoardSelection(TodoRowViewModel row, KeyModifiers modifiers)
    {
        if ((modifiers & (TodoKeys.Command | KeyModifiers.Shift)) == 0)
        {
            return false;
        }

        if (!this.boardSelection.Remove(row.Task.Line))
        {
            this.boardSelection.Add(row.Task.Line);
        }

        this.lastBoardRow = row.Task.Line;

        this.RefreshBoardSelection();
        return true;
    }

    private void ClearBoardSelection()
    {
        this.boardSelection.Clear();
        this.RefreshBoardSelection();
    }

    private void RefreshBoardSelection()
    {
        this.QueueTaskPanel();
        foreach (Border card in this.BoardScroller.GetVisualDescendants().OfType<Border>().Where(static b => b.Classes.Contains("card")))
        {
            card.Classes.Set("selected", card.DataContext is TodoRowViewModel row && this.boardSelection.Contains(row.Task.Line));
        }

        if (this.boardSelection.Count == 0)
        {
            if (this.boardBar != null)
            {
                // Closing the bar that had the keys would leave them nowhere: they go back to the board.
                bool hadFocus = this.boardBar.Child?.IsKeyboardFocusWithin == true;
                this.boardBar.IsOpen = false;
                if (hadFocus)
                {
                    this.FocusRowLater(this.lastBoardRow);
                }
            }

            return;
        }

        this.boardBar ??= new Popup
        {
            PlacementTarget = this.BoardScroller,
            Placement = PlacementMode.AnchorAndGravity,
            PlacementAnchor = PopupAnchor.Bottom,
            PlacementGravity = PopupGravity.Top,
            IsLightDismissEnabled = false,
        };

        // At the bottom of the board, where it covers no column header.
        this.boardBar.PlacementRect = new Rect(this.BoardScroller.Bounds.Width / 2, this.BoardScroller.Bounds.Height - 12, 1, 1);
        int count = this.boardSelection.Count;
        if (this.boardBar.Parent == null)
        {
            ((ISetLogicalParent)this.boardBar).SetParent(this);
        }

        SetBarChild(this.boardBar, this.BulkPanel(this.boardBar, Plural.Pick(count, ViewStrings.Selected_One, ViewStrings.Selected_Other), () => [.. this.boardSelection], this.ClearBoardSelection, closable: true, keepAfterEdit: true));
    }

    // An open popup does not redraw when its content is swapped, and clicks then reach the old buttons: reopen it.
    private static void SetBarChild(Popup host, Control child)
    {
        host.IsOpen = false;
        host.Child = child;
        host.IsOpen = true;
    }

    // ---------- the bar ----------

    // Buttons for each bulk action; Tag, Category, Person and Due swap the bar for a field, Enter applies, Esc goes back.
    // keepAfterEdit: the cards stay selected after an edit (the board), so the next one applies to them too; the bar's
    // close button still dismisses them.
    private Border BulkPanel(Popup host, string? caption, Func<List<int>> lines, Action done, bool closable, bool keepAfterEdit = false)
    {
        Action dismiss = done;
        Border panel = null!;
        Action edited = keepAfterEdit ? () => SetBarChild(host, panel) : done;
        StackPanel row = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
        if (caption != null)
        {
            row.Children.Add(new TextBlock { Text = caption, FontWeight = FontWeight.Bold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 6, 0) });
        }

        panel = this.BarChrome(row);
        foreach ((TodoBulkAction action, string label, string prompt, string tip) in BulkButtons)
        {
            Button button = this.BarButton(label, tip);
            button.Click += (_, _) =>
            {
                if (action == TodoBulkAction.Status)
                {
                    this.ShowBulkStatusMenu(button, lines, edited);
                }
                else
                {
                    SetBarChild(host, this.BulkPrompt(host, panel, action, prompt, lines, edited));
                }
            };
            row.Children.Add(button);
        }

        Button colorButton = this.BarButton(ViewStrings.Bulk_Color, ViewStrings.Bulk_Color_Tip);
        colorButton.Click += (_, _) => ShowItems(colorButton, this.ColorItems(lines, edited));
        row.Children.Add(colorButton);
        Button progressButton = this.BarButton(ViewStrings.Bulk_Progress, ViewStrings.Bulk_Progress_Tip);
        progressButton.Click += (_, _) => ShowItems(progressButton, this.ProgressItems(lines, edited));
        row.Children.Add(progressButton);

        // Only when one of their badges, tags or categories can become another kind.
        if (this.viewModel?.Document is { } doc && this.LabelMoveItems(doc, lines(), wholeSheet: false).Count > 0)
        {
            Button convert = this.BarButton(ViewStrings.Bulk_Convert, ViewStrings.Bulk_Convert_Tip);
            convert.Click += (_, _) =>
            {
                List<MenuItem> moves = this.viewModel?.Document is { } now ? this.LabelMoveItems(now, lines(), wholeSheet: false, edited) : [];
                if (moves.Count == 0)
                {
                    return;
                }

                MenuFlyout menu = new() { Placement = PlacementMode.BottomEdgeAlignedLeft };
                foreach (MenuItem move in moves)
                {
                    menu.Items.Add(move);
                }

                menu.ShowAt(convert);
            };
            row.Children.Add(convert);
        }

        row.Children.Add(this.KeyChip("F6", ViewStrings.Bar_F6Tip));
        if (closable)
        {
            Button close = this.BarButton("✕", ViewStrings.Bulk_Close_Tip);
            close.Click += (_, _) => dismiss();
            row.Children.Add(close);
        }

        return panel;
    }

    private Border BulkPrompt(Popup host, Border back, TodoBulkAction action, string prompt, Func<List<int>> lines, Action done)
    {
        TextBox box = new() { PlaceholderText = prompt, Width = 200, FontSize = 12, MinHeight = 26, Padding = new Thickness(6, 3) };
        TextBlock hint = new() { Text = ViewStrings.Bulk_Hint, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0), Foreground = this.FindBrush("text-200") };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                SetBarChild(host, back);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                if (this.ApplyBulk(action, box.Text ?? string.Empty, lines()))
                {
                    done();
                }
                else
                {
                    hint.Text = action == TodoBulkAction.Due ? ViewStrings.Bulk_BadDate : ViewStrings.Bulk_TypeName;
                }
            }
        };
        Border panel = this.BarChrome(new StackPanel { Orientation = Orientation.Horizontal, Children = { box, hint } });
        box.AttachedToVisualTree += (_, _) => box.Focus();
        return panel;
    }

    private void ShowBulkStatusMenu(Control target, Func<List<int>> lines, Action done)
    {
        if (this.viewModel == null)
        {
            return;
        }

        MenuFlyout menu = new() { Placement = PlacementMode.BottomEdgeAlignedLeft };
        foreach (TodoStatus status in this.viewModel.Document.Statuses)
        {
            MenuItem item = new() { Header = "[" + status.Char + "]  " + status.Name };
            item.Click += (_, _) =>
            {
                if (this.ApplyBulk(TodoBulkAction.Status, status.Char.ToString(), lines()))
                {
                    done();
                }
            };
            menu.Items.Add(item);
        }

        menu.ShowAt(target);
    }

    // The lines are indexes into the current parse; ApplyLines refuses the edit if the sheet changed since.
    private bool ApplyBulk(TodoBulkAction action, string value, List<int> lines)
    {
        if (this.viewModel == null || TodoBulk.Apply(this.viewModel.Document, lines, action, value, this.viewModel.Me, this.viewModel.Now) is not { } edited)
        {
            return false;
        }

        int count = lines.Count;
        this.ApplyLines(edited, lines.Count > 0 ? lines.Min() : 0);
        string what = action switch
        {
            TodoBulkAction.Tag => ViewStrings.Status_Bulk_Tag,
            TodoBulkAction.Category => ViewStrings.Status_Bulk_Category,
            TodoBulkAction.Person => ViewStrings.Status_Bulk_Person,
            TodoBulkAction.Due => ViewStrings.Status_Bulk_Due,
            TodoBulkAction.Priority => value == "0" ? ViewStrings.Status_Bulk_PriorityRemoved : ViewStrings.Status_Bulk_Priority,
            TodoBulkAction.Color => ViewStrings.Status_Bulk_Color,
            TodoBulkAction.Progress => ViewStrings.Status_Bulk_Progress,
            _ => ViewStrings.Status_Bulk_Status,
        };
        this.viewModel.Status = TodoWorkspaceViewModel.Undoable(Fmt(what, Plural.Pick(count, ViewStrings.Tasks_One, ViewStrings.Tasks_Other)));
        return true;
    }

    private Border BarChrome(Control child) => new()
    {
        Background = this.FindBrush("fill-100"),
        BorderBrush = this.FindBrush("border-200"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(3),
        BoxShadow = new BoxShadows(new BoxShadow { OffsetY = 2, Blur = 8, Color = Color.FromArgb(0x33, 0, 0, 0) }),
        Child = child,
    };

    private Button BarButton(string label, string tip) => new()
    {
        Content = label,
        Focusable = false,
        Padding = new Thickness(8, 3),
        FontSize = 12,
        Background = Brushes.Transparent,
        BorderThickness = new Thickness(0),
        [ToolTip.TipProperty] = tip,
        [global::Avalonia.Automation.AutomationProperties.NameProperty] = label,
    };

    // Task lines touched by the editor selection, for the list's bar.
    private List<int> SelectedTaskLines()
    {
        if (this.viewModel == null || this.SelectionSpan() is not { } span)
        {
            return [];
        }

        TodoDocument doc = this.viewModel.Document;
        return [.. Enumerable.Range(span.Line, span.EndLine - span.Line + 1).Where(i => i < doc.LineInfo.Count && doc.LineInfo[i].Kind == TodoLineKind.Task)];
    }
}
