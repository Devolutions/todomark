namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.Linq;
using Devolutions.Todomark.Views.Resources;
using static Devolutions.Todomark.Views.ViewText;
using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Controls.Primitives;
using global::Avalonia.Input;
using global::Avalonia.Interactivity;
using global::Avalonia.Layout;
using global::Avalonia.Threading;
using global::Avalonia.VisualTree;
using AvaloniaEdit.Document;

// Everything the mouse does has a key: priority, bulk changes on a selection, the views, the board and the task views.
public partial class TodoWorkspaceView
{
    // ---------- the list: a selection of several lines acts on every task in it ----------

    private List<int> TargetLines(TodoTask? task)
    {
        List<int> selected = this.SelectionSpan() is { } span && span.EndLine > span.Line ? this.SelectedTaskLines() : [];
        return selected.Count > 0 ? selected : task != null ? [task.Line] : [];
    }

    // A status picked for a task that is part of a selection of several (lines in the list, cards on the board) goes to
    // all of them; empty when the task stands alone.
    private List<int> StatusTargets(int line, bool fromEditor)
    {
        if (fromEditor)
        {
            List<int> selected = this.SelectionSpan() is { } span && span.EndLine > span.Line ? this.SelectedTaskLines() : [];
            return selected.Count > 1 && selected.Contains(line) ? selected : [];
        }

        return this.boardSelection.Count > 1 && this.boardSelection.Contains(line) ? [.. this.boardSelection] : [];
    }

    // Ctrl+Shift+1…3 sets the priority, Ctrl+Shift+0 removes it; Ctrl+Enter and Ctrl+1…9 reach every selected task.
    private bool HandleSelectionKeys(KeyEventArgs e, TodoTask? task)
    {
        KeyModifiers mods = e.KeyModifiers;
        if (mods == (TodoKeys.Command | KeyModifiers.Shift) && PriorityKey(e.Key) is { } level)
        {
            List<int> targets = this.TargetLines(task);
            this.ApplyKeepingSelection(TodoBulkAction.Priority, this.ToggledLevel(level, targets).ToString(), targets);
            return true;
        }

        if (this.SelectionSpan() is not { } span || span.EndLine == span.Line || this.viewModel == null)
        {
            return false;
        }

        if (e.Key == Key.Enter && mods == TodoKeys.Command)
        {
            List<int> lines = this.SelectedTaskLines();
            TodoDocument doc = this.viewModel.Document;
            bool allClosed = lines.Count > 0 && lines.All(i => doc.LineInfo[i].Task?.IsClosed == true);
            this.ApplyKeepingSelection(TodoBulkAction.Status, allClosed ? " " : "x", lines);
            return true;
        }

        if (mods == TodoKeys.Command && e.Key >= Key.D1 && e.Key <= Key.D9)
        {
            int n = e.Key - Key.D1;
            if (n < this.viewModel.Document.Statuses.Count)
            {
                this.ApplyKeepingSelection(TodoBulkAction.Status, this.viewModel.Document.Statuses[n].Char.ToString(), this.SelectedTaskLines());
            }

            return true;
        }

        return false;
    }

    // The level the tasks already all have turns it off: Windows keeps Ctrl+Shift+0 for switching keyboard layouts.
    private int ToggledLevel(int level, List<int> lines)
    {
        TodoDocument doc = this.viewModel!.Document;
        return level > 0 && lines.Count > 0 && lines.All(i => i < doc.LineInfo.Count && doc.LineInfo[i].Task?.Priority == level) ? 0 : level;
    }

    private static int? PriorityKey(Key key) => key switch
    {
        Key.D0 or Key.NumPad0 => 0,
        Key.D1 or Key.NumPad1 => 1,
        Key.D2 or Key.NumPad2 => 2,
        Key.D3 or Key.NumPad3 => 3,
        _ => null,
    };

    // The same lines stay selected, so several changes can be made in a row without selecting again.
    private void ApplyKeepingSelection(TodoBulkAction action, string value, List<int> lines)
    {
        if (lines.Count == 0)
        {
            return;
        }

        (int Line, int Start, int End, int EndLine)? span = this.SelectionSpan();
        bool multi = span is { } s && s.EndLine > s.Line;
        int first = (span?.Line ?? 0) + 1;
        int last = (span?.EndLine ?? 0) + 1;

        // Shift+↓ ends a selection at the start of the line after: reselected the same way, that line stays out.
        int selectionEnd = this.Editor.SelectionStart + this.Editor.SelectionLength;
        bool endsAtNextLine = multi && last < this.Editor.Document.LineCount && selectionEnd == this.Editor.Document.GetLineByNumber(last + 1).Offset;
        int column = this.ColumnInLine();
        if (!this.ApplyBulk(action, value, lines))
        {
            return;
        }

        TextDocument document = this.Editor.Document;
        if (multi && last <= document.LineCount)
        {
            int from = document.GetLineByNumber(first).Offset;
            int to = endsAtNextLine && last < document.LineCount ? document.GetLineByNumber(last + 1).Offset : document.GetLineByNumber(last).EndOffset;
            this.Editor.Select(from, to - from);
        }
        else if (lines.Count == 1)
        {
            this.MoveCaret(lines[0], column);
        }
    }

    // ---------- outside the text: views, settings, the board and the task views ----------

    private bool HandleWorkspaceKeys(KeyEventArgs e, bool inText)
    {
        if (this.viewModel == null)
        {
            return false;
        }

        KeyModifiers mods = e.KeyModifiers;

        // Alt+1…9 opens the views of the side panel in order: List, Board, Today, Planned...
        if (mods == KeyModifiers.Alt && e.Key >= Key.D1 && e.Key <= Key.D9)
        {
            List<TodoNavItem> views = [.. this.viewModel.NavItems.Where(static n => !n.IsSeparator && !n.IsSearch)];
            int n = e.Key - Key.D1;
            if (n < views.Count)
            {
                this.OpenView(views[n].Key);
            }

            return true;
        }

        // Ctrl+, (Cmd+,) is the app's settings, as in most apps; the sheet's take Shift as well.
        if (mods == (TodoKeys.Command | KeyModifiers.Shift) && e.Key == Key.OemComma)
        {
            this.OnEditHeader(this, new global::Avalonia.Interactivity.RoutedEventArgs());
            return true;
        }

        // F6 reaches the bar of the selection, on the board or in the list.
        if (mods == KeyModifiers.None && e.Key == Key.F6)
        {
            Popup? bar = this.viewModel.IsBoardView ? this.boardBar : this.selectionBar;
            if (bar is not { IsOpen: true, Child: { } child })
            {
                return false;
            }

            // The buttons don't take focus from a click, which would end the selection; F6 lets them take it.
            List<InputElement> buttons = BarActions(child);
            foreach (InputElement button in buttons)
            {
                button.Focusable = true;
            }

            if (child.Tag is not "keys")
            {
                child.Tag = "keys";
                child.KeyDown += this.OnBarKeyDown;
            }

            this.ShowKeyTips(child, buttons, true);

            // The popup puts back the button used last once it takes the keys, so the first one is focused after that.
            InputElement? first = buttons.FirstOrDefault();
            first?.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.Post(() => first?.Focus(NavigationMethod.Tab), DispatcherPriority.Input);
            return buttons.Count > 0;
        }

        if (inText)
        {
            return false;
        }

        if (e.Key == Key.Escape && mods == KeyModifiers.None && this.viewModel.IsTaskView)
        {
            this.OnCloseFilter(this, new global::Avalonia.Interactivity.RoutedEventArgs());
            return true;
        }

        // On the board the card under the pointer takes the one-key shortcuts, as in Trello: no click on it first.
        if (this.viewModel.IsBoardView && this.HoveredCard() is { DataContext: TodoRowViewModel hovered } card && this.HandleBoardCardKeys(e, hovered, card))
        {
            return true;
        }

        if ((e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<Control>().FirstOrDefault(static c => c.DataContext is TodoRowViewModel) is not { DataContext: TodoRowViewModel row })
        {
            return false;
        }

        bool onBoard = this.viewModel.IsBoardView;
        if ((mods == KeyModifiers.Shift && e.Key == Key.F10) || (mods == KeyModifiers.None && e.Key == Key.Apps))
        {
            // On a badge of the row: the badge's own conversions, not the task's status list.
            if (e.Source is Button badge && badge.Classes.Contains("badge"))
            {
                this.ShowRowBadgeMenu(badge, atPointer: false);
                return true;
            }

            Control at = e.Source as Control ?? this;
            this.ShowRowStatusMenu(at, row);
            return true;
        }

        if (mods == (TodoKeys.Command | KeyModifiers.Shift) && PriorityKey(e.Key) is { } level && row.Owner == null)
        {
            List<int> lines = onBoard && this.boardSelection.Contains(row.Task.Line) ? [.. this.boardSelection] : [row.Task.Line];
            this.ApplyBulk(TodoBulkAction.Priority, this.ToggledLevel(level, lines).ToString(), lines);
            this.FocusRowLater(row.Task.Line);
            return true;
        }

        if (e.Key == Key.Enter && mods == TodoKeys.Command)
        {
            this.viewModel.SetRowStatus(row, row.Task.IsClosed ? ' ' : 'x');
            this.FocusRowLater(row.Task.Line, row.Owner);
            return true;
        }

        if (mods == KeyModifiers.None && e.Key is Key.Up or Key.Down)
        {
            return this.MoveRowFocus(row, e.Key == Key.Up ? -1 : 1, 0);
        }

        if (!onBoard)
        {
            if (mods == KeyModifiers.None && e.Key == Key.F2)
            {
                this.viewModel.StartEdit(row);
                return true;
            }

            return false;
        }

        if (mods == KeyModifiers.None && e.Key is Key.Left or Key.Right)
        {
            return this.MoveRowFocus(row, 0, e.Key == Key.Left ? -1 : 1);
        }

        if (mods == TodoKeys.Command && e.Key == Key.Space)
        {
            this.ToggleBoardSelection(row, TodoKeys.Command);
            return true;
        }

        if (mods == TodoKeys.Command && e.Key is Key.Left or Key.Right)
        {
            this.MoveCardsByKey(row, e.Key == Key.Left ? -1 : 1);
            return true;
        }

        return this.HandleBoardCardKeys(e, row);
    }

    // The actions of a bar in order: its buttons, and the accent pill that is drawn as a Border.
    private static List<InputElement> BarActions(Control bar) =>
        [.. bar.GetVisualDescendants().OfType<InputElement>().Where(static c => c.IsVisible && (c is Button || c.Classes.Contains(BarActionClass)))];

    // While a bar has the keys, each action wears its number and the bar's own F6 chip steps aside.
    private void ShowKeyTips(Control bar, List<InputElement> actions, bool show)
    {
        foreach (Border chip in bar.GetVisualDescendants().OfType<Border>().Where(static b => b.Classes.Contains(KeyChipClass)).ToList())
        {
            if (chip.Tag is "tip")
            {
                if (chip.Parent is Panel holder)
                {
                    holder.Children.Remove(chip);
                    if (holder.Parent is Button { Tag: not Action } owner && holder.Children.Count == 1 && holder.Children[0] is TextBlock { Text: { } label })
                    {
                        owner.Content = label;
                    }
                }
            }
            else
            {
                chip.IsVisible = !show;
            }
        }

        if (!show)
        {
            return;
        }

        for (int i = 0; i < actions.Count && i < 9; i++)
        {
            Border tip = this.KeyChip((i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            tip.Tag = "tip";
            tip.Margin = new Thickness(0, 0, 6, 0);
            if (actions[i] is Button { Content: string label } button)
            {
                button.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { tip, new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center } } };
            }
            else if (actions[i] is Decorator { Child: Panel content })
            {
                content.Children.Insert(0, tip);
            }
        }
    }

    // In a bar: ← → move between its buttons, a number applies one, Esc goes back to the list or the board.
    private void OnBarKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not Control bar)
        {
            return;
        }

        List<InputElement> buttons = [.. BarActions(bar).Where(static b => b.Focusable)];
        int at = buttons.FindIndex(static b => b.IsFocused);
        int number = e.Key is >= Key.D1 and <= Key.D9 ? e.Key - Key.D1 : e.Key is >= Key.NumPad1 and <= Key.NumPad9 ? e.Key - Key.NumPad1 : -1;
        if (number >= 0 && number < buttons.Count && e.KeyModifiers == KeyModifiers.None)
        {
            // The number shown on an action applies it at once, like a KeyTip in Office.
            this.ShowKeyTips(bar, buttons, false);
            if (buttons[number] is Control { Tag: Action apply })
            {
                apply();
            }
            else if (buttons[number] is Button button)
            {
                button.Focus(NavigationMethod.Tab);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }

            e.Handled = true;
        }
        else if (e.Key is Key.Left or Key.Right && at >= 0)
        {
            buttons[Math.Clamp(at + (e.Key == Key.Left ? -1 : 1), 0, buttons.Count - 1)].Focus(NavigationMethod.Directional);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && at >= 0)
        {
            this.ShowKeyTips(bar, buttons, false);
            if (this.viewModel?.IsBoardView == true)
            {
                this.FocusFirstRow();
            }
            else
            {
                this.Editor.TextArea.Focus();
            }

            e.Handled = true;
        }
    }

    private void OpenView(string key)
    {
        this.viewModel!.CurrentView = key;
        if (key == TodoWorkspaceViewModel.ListKey)
        {
            this.FocusEditor();
        }
        else
        {
            Dispatcher.UIThread.Post(() => this.FocusFirstRow(), DispatcherPriority.Background);
        }
    }

    private Control? RowsHost() => this.viewModel?.IsBoardView == true ? this.BoardScroller : this.TaskViewScroller;

    private void FocusFirstRow()
    {
        if (this.RowsHost() is { } host && RowButtons(host).FirstOrDefault() is { } first)
        {
            first.Focus(NavigationMethod.Directional);
        }
    }

    // The button that opens the task (the card's title, the row's text) stands for the row.
    private static IEnumerable<Button> RowButtons(Visual host) =>
        host.GetVisualDescendants().OfType<Button>().Where(static b => b.Classes.Contains("link") && b.IsEffectivelyVisible && b.DataContext is TodoRowViewModel);

    // The board and task views are rebuilt after an edit; waits for the new row, then focuses it.
    // Owner: the sheet of the row in an "All open sheets" view, where two sheets can have a task on the same line.
    private void FocusRowLater(int line, TodoWorkspaceViewModel? owner = null, int tries = 8) => Dispatcher.UIThread.Post(() =>
    {
        if (this.RowsHost() is not { } host)
        {
            return;
        }

        Button? button = RowButtons(host).FirstOrDefault(b => b.DataContext is TodoRowViewModel r && r.Task.Line == line && r.Owner == owner && b.IsAttachedToVisualTree());
        if (button != null && button.Focus(NavigationMethod.Directional))
        {
            return;
        }

        if (tries > 0)
        {
            this.FocusRowLater(line, owner, tries - 1);
        }
        else
        {
            this.FocusFirstRow();
        }
    }, DispatcherPriority.Background);

    // For the window: a key pressed while the focus is on nothing (a card removed by an edit) still reaches the sheet.
    public bool HandleLostKey(KeyEventArgs e)
    {
        this.FocusEditor();
        return this.HandleWorkspaceKeys(e, inText: false);
    }

    // Last line of defence: a hidden editor that still has the focus takes no key and no text, and hands the focus on.
    private void RefuseKeysWhenHidden(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (this.viewModel is { IsListView: false })
        {
            e.Handled = true;
            this.KeepFocusOutOfHiddenEditor();
        }
    }

    // The editor is hidden on the board and in the task views: keys it kept would change the file unseen.
    private void KeepFocusOutOfHiddenEditor()
    {
        // Back on the list with the focus on rows that are gone: the keys go to the text again.
        // Not on a phone, where focusing the text brings up the soft keyboard: a tap in the text does that.
        IInputElement? focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (this.viewModel is { IsListView: true } && !this.IsCompact && (focused is not Visual visual || !visual.IsEffectivelyVisible || !visual.IsAttachedToVisualTree()))
        {
            this.Editor.TextArea.Focus();
            return;
        }

        if (this.viewModel is { IsListView: false } && this.Editor.TextArea.IsKeyboardFocusWithin)
        {
            this.FocusFirstRow();
            if (this.Editor.TextArea.IsKeyboardFocusWithin)
            {
                (this.RowsHost() ?? this.NavList).Focus();
            }
        }
    }

    // Rows are rebuilt after every edit, so the focused one may be a new object for the same task line.
    private static bool IsRow(Button button, TodoRowViewModel row) =>
        button.DataContext is TodoRowViewModel other && (ReferenceEquals(other, row) || (other.Task.Line == row.Task.Line && other.Owner == row.Owner));

    // Up and down within the column (or the task list); left and right to the same place in the next column.
    private bool MoveRowFocus(TodoRowViewModel row, int down, int across)
    {
        if (this.RowsHost() is not { } host)
        {
            return false;
        }

        if (!this.viewModel!.IsBoardView)
        {
            List<Button> rows = [.. RowButtons(host)];
            int at = rows.FindIndex(b => IsRow(b, row));
            int next = Math.Clamp(at + down, 0, rows.Count - 1);
            if (at >= 0 && next != at)
            {
                rows[next].Focus(NavigationMethod.Directional);
                rows[next].BringIntoView();
            }

            return true;
        }

        List<Border> columns = [.. host.GetVisualDescendants().OfType<Border>().Where(static b => b.Classes.Contains("column"))];
        List<List<Button>> cards = [.. columns.Select(static c => RowButtons(c).ToList())];
        int column = cards.FindIndex(c => c.Any(b => IsRow(b, row)));
        if (column < 0)
        {
            this.FocusFirstRow();
            return true;
        }

        int index = cards[column].FindIndex(b => IsRow(b, row));
        Button? target = null;
        if (across == 0)
        {
            int next = index + down;
            target = next >= 0 && next < cards[column].Count ? cards[column][next] : null;
        }
        else
        {
            // Skips empty columns and stays in the same lane.
            // Each column sits in its own item container; the lane is the list that holds them.
            ItemsControl? lane = columns[column].FindAncestorOfType<ItemsControl>();
            for (int c = column + across; c >= 0 && c < columns.Count && target == null; c += across)
            {
                if (cards[c].Count > 0 && ReferenceEquals(columns[c].FindAncestorOfType<ItemsControl>(), lane))
                {
                    target = cards[c][Math.Min(index, cards[c].Count - 1)];
                }
            }
        }

        if (target != null)
        {
            target.Focus(NavigationMethod.Directional);
            target.BringIntoView();
        }

        return true;
    }

    // Ctrl+← → moves the card, or all the selected cards, to the next status column, like a drag.
    private void MoveCardsByKey(TodoRowViewModel row, int step)
    {
        List<TodoBoardColumnViewModel> columns = [.. this.BoardScroller.GetVisualDescendants().OfType<Border>()
            .Where(static b => b.Classes.Contains("column")).Select(static b => b.DataContext).OfType<TodoBoardColumnViewModel>()];
        List<char> statuses = [.. columns.Select(static c => c.Status).Distinct()];
        int at = statuses.IndexOf(row.Task.Status.Char);
        int next = at + step;
        if (at < 0 || next < 0 || next >= statuses.Count)
        {
            return;
        }

        char status = statuses[next];
        string name = columns.First(c => c.Status == status).StatusName;
        if (this.boardSelection.Count > 1 && this.boardSelection.Contains(row.Task.Line))
        {
            List<int> lines = [.. this.boardSelection];
            if (this.ApplyBulk(TodoBulkAction.Status, status.ToString(), lines))
            {
                this.viewModel!.Status = TodoWorkspaceViewModel.Undoable(Fmt(ViewStrings.Status_Moved_Tasks_To, Plural.Pick(lines.Count, ViewStrings.Tasks_One, ViewStrings.Tasks_Other), name));
            }

            this.ClearBoardSelection();
        }
        else
        {
            this.viewModel!.SetTaskStatus(row.Task, status);
            this.viewModel.Status = TodoWorkspaceViewModel.Undoable(Fmt(ViewStrings.Status_Moved_To, name));
        }

        this.FocusRowLater(row.Task.Line);
    }
}
