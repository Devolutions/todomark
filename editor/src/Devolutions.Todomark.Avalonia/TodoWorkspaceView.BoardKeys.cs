namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Devolutions.Todomark.Views.Resources;
using static Devolutions.Todomark.Views.ViewText;
using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Controls.Primitives;
using global::Avalonia.Controls.Shapes;
using global::Avalonia.Input;
using global::Avalonia.Interactivity;
using global::Avalonia.Layout;
using global::Avalonia.Media;
using global::Avalonia.Threading;
using global::Avalonia.VisualTree;

// The board's one-key shortcuts, on the card that has the keys (or on every selected card): the ones Trello users
// know. In the list a letter or a digit is text, so these exist on the board only.
public partial class TodoWorkspaceView
{
    private static readonly int[] ProgressSteps = [0, 25, 50, 75, 100];

    private Popup? cardPrompt;

    // Where the pointer went down on the board: a click on a card's words edits it, one on its padding only selects it.
    private bool cardPressedOnText;

    private bool cardPressedOnButton;

    private bool cardPressed;

    private void InitCardClicks()
    {
        this.BoardScroller.AddHandler(PointerPressedEvent, (_, e) =>
        {
            this.cardPressed = true;
            Visual? source = e.Source as Visual;
            this.cardPressedOnText = source is TextBlock || (source as Control)?.GetSelfAndVisualAncestors().OfType<TextBlock>().Any() == true;
            this.cardPressedOnButton = source?.GetSelfAndVisualAncestors().OfType<Button>().Any() == true;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        // After the click the release raises, so a later Enter is the keyboard's.
        this.BoardScroller.AddHandler(PointerReleasedEvent, (_, _) => Dispatcher.UIThread.Post(() => this.cardPressed = false, DispatcherPriority.Background), RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    // The card's title button holds the keyboard focus for the card: a click on the padding around it selects the card.
    private void FocusCard(Control card)
    {
        if (card.GetVisualDescendants().OfType<Button>().FirstOrDefault(static b => b.Classes.Contains("link")) is { } button)
        {
            button.Focus(NavigationMethod.Pointer);
        }
    }

    // Anchor: where a menu or prompt opens; the hovered card when the keys came to it, else the focused one.
    private bool HandleBoardCardKeys(KeyEventArgs e, TodoRowViewModel row, Control? anchor = null)
    {
        // While a card is edited in place, every key is text. A card of another open sheet has that sheet's line numbers.
        if (this.viewModel == null || e.Source is TextBox || e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift) || row.Owner != null)
        {
            return false;
        }

        bool shift = e.KeyModifiers == KeyModifiers.Shift;
        Control at = anchor ?? e.Source as Control ?? this;
        List<int> lines = this.boardSelection.Contains(row.Task.Line) ? [.. this.boardSelection] : [row.Task.Line];
        int line = row.Task.Line;

        // < and > by the character, where the layout gives one: they are not on the same keys everywhere.
        int move = e.KeySymbol switch { "<" => -1, ">" => 1, _ => !shift && e.Key == Key.OemComma ? -1 : !shift && e.Key == Key.OemPeriod ? 1 : 0 };
        if (move != 0)
        {
            this.MoveCardsByKey(row, move);
            return true;
        }

        if (shift)
        {
            return false;
        }

        int digit = e.Key is >= Key.D1 and <= Key.D6 ? e.Key - Key.D1 : e.Key is >= Key.NumPad1 and <= Key.NumPad6 ? e.Key - Key.NumPad1 : -1;
        if (digit >= 0)
        {
            this.ApplyBulk(TodoBulkAction.Color, TodoTaskStyle.Colors[digit], lines);
            this.FocusRowLater(line);
            return true;
        }

        switch (e.Key)
        {
            case Key.D0 or Key.NumPad0:
                this.ApplyBulk(TodoBulkAction.Color, TodoUpdate.None, lines);
                this.FocusRowLater(line);
                return true;
            case Key.L:
                this.ShowColorMenu(at, lines, line);
                return true;
            case Key.P:
                this.ShowProgressMenu(at, lines, line);
                return true;
            case Key.D:
                this.ShowCardPrompt(at, TodoBulkAction.Due, ViewStrings.Bulk_Due_Prompt, lines, line);
                return true;
            case Key.C:
                // Every selected card follows the one that has the keys: all closed, or all reopened.
                if (lines.Count > 1)
                {
                    this.ApplyBulk(TodoBulkAction.Status, (row.Task.IsClosed ? ' ' : TodoActions.DoneChar(this.viewModel.Document)).ToString(), lines);
                    this.ClearBoardSelection();
                }
                else
                {
                    this.viewModel.ToggleDone(row.Task);
                }

                this.FocusRowLater(line);
                return true;
            case Key.Delete when TodoAppearance.DeleteKey == TodoAppearance.DeleteKeyDelete:
                this.DeleteCards(lines);
                return true;
            case Key.A or Key.Delete:
                this.DropCards(lines, line);
                return true;
            case Key.T or Key.E or Key.F2:
                this.viewModel.StartEdit(row);
                return true;
            case Key.J:
                return this.MoveRowFocus(row, 1, 0);
            case Key.K:
                return this.MoveRowFocus(row, -1, 0);
            case Key.N:
                this.AddCardAfter(row);
                return true;
            case Key.Space:
                this.ToggleMe(row, lines);
                return true;
            default:
                return false;
        }
    }

    // Dropped, not erased: the card leaves the board's columns but stays in the file, and Ctrl+Z brings it back.
    private void DropCards(List<int> lines, int focusLine)
    {
        this.ApplyBulk(TodoBulkAction.Status, "~", lines);
        this.ClearBoardSelection();
        this.viewModel!.Status = TodoWorkspaceViewModel.Undoable(ViewStrings.Status_Card_Dropped);
        this.FocusRowLater(focusLine);
    }

    // Out of the file, with its subtasks and notes. Ctrl+Z (or Undo in the status bar) brings it back.
    private void DeleteCards(List<int> lines)
    {
        this.viewModel!.DeleteTasks(lines);
        this.ClearBoardSelection();
        this.viewModel.Status = TodoWorkspaceViewModel.Undoable(lines.Count == 1
            ? ViewStrings.Status_Card_Deleted
            : Fmt(ViewStrings.Status_Cards_Deleted, Plural.Pick(lines.Count, ViewStrings.Tasks_One, ViewStrings.Tasks_Other)));
        this.BoardScroller.Focus();
    }

    // The colour as the menu names it; the file keeps the English name.
    internal static string ColorName(string color) => color switch
    {
        "green" => ViewStrings.Color_Green,
        "yellow" => ViewStrings.Color_Yellow,
        "orange" => ViewStrings.Color_Orange,
        "red" => ViewStrings.Color_Red,
        "purple" => ViewStrings.Color_Purple,
        "blue" => ViewStrings.Color_Blue,
        _ => char.ToUpperInvariant(color[0]) + color[1..],
    };

    private void ShowColorMenu(Control at, List<int> lines, int focusLine) => ShowItems(at, this.ColorItems(() => lines, () => this.FocusRowLater(focusLine)));

    private void ShowProgressMenu(Control at, List<int> lines, int focusLine) => ShowItems(at, this.ProgressItems(() => lines, () => this.FocusRowLater(focusLine)));

    private static void ShowItems(Control at, List<Control> items)
    {
        MenuFlyout menu = new() { Placement = PlacementMode.BottomEdgeAlignedLeft };
        foreach (Control item in items)
        {
            menu.Items.Add(item);
        }

        menu.ShowAt(at);
    }

    // The colour menu, shared by the board (L), the selection bar and the editor's right-click menu.
    private List<Control> ColorItems(Func<List<int>> lines, Action? after = null)
    {
        List<Control> items = [];
        for (int i = 0; i < TodoTaskStyle.Colors.Length; i++)
        {
            string color = TodoTaskStyle.Colors[i];
            MenuItem item = new()
            {
                Header = ColorName(color),
                InputGesture = new KeyGesture(Key.D1 + i),
                Icon = new Ellipse { Width = 12, Height = 12, Fill = TodoRowViewModel.BrushOf(color) },
            };
            item.Click += (_, _) =>
            {
                this.ApplyBulk(TodoBulkAction.Color, color, lines());
                after?.Invoke();
            };
            items.Add(item);
        }

        items.Add(new Separator());
        MenuItem none = new() { Header = ViewStrings.Color_None, InputGesture = new KeyGesture(Key.D0) };
        none.Click += (_, _) =>
        {
            this.ApplyBulk(TodoBulkAction.Color, TodoUpdate.None, lines());
            after?.Invoke();
        };
        items.Add(none);
        return items;
    }

    // The progress menu, shared like the colour menu (P on the board).
    private List<Control> ProgressItems(Func<List<int>> lines, Action? after = null)
    {
        List<Control> items = [];
        foreach (int step in ProgressSteps)
        {
            MenuItem item = new() { Header = step.ToString(CultureInfo.InvariantCulture) + "%" };
            item.Click += (_, _) =>
            {
                this.ApplyBulk(TodoBulkAction.Progress, step.ToString(CultureInfo.InvariantCulture), lines());
                after?.Invoke();
            };
            items.Add(item);
        }

        items.Add(new Separator());
        MenuItem none = new() { Header = ViewStrings.Progress_None };
        none.Click += (_, _) =>
        {
            this.ApplyBulk(TodoBulkAction.Progress, TodoUpdate.None, lines());
            after?.Invoke();
        };
        items.Add(none);
        return items;
    }

    // A field under the card: Enter applies it to the card (or the selection), Esc closes it.
    private void ShowCardPrompt(Control at, TodoBulkAction action, string prompt, List<int> lines, int focusLine)
    {
        this.cardPrompt ??= new Popup { Placement = PlacementMode.Bottom, IsLightDismissEnabled = true };
        if (this.cardPrompt.Parent == null)
        {
            ((ISetLogicalParent)this.cardPrompt).SetParent(this);
        }

        Popup host = this.cardPrompt;
        TextBox box = new() { PlaceholderText = prompt, Width = 200, FontSize = 12, MinHeight = 26, Padding = new Thickness(6, 3) };
        TextBlock hint = new() { Text = ViewStrings.Bulk_Hint, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0), Foreground = this.FindBrush("text-200") };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                host.IsOpen = false;
                this.FocusRowLater(focusLine);
            }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                if (this.ApplyBulk(action, box.Text ?? string.Empty, lines))
                {
                    host.IsOpen = false;
                    this.FocusRowLater(focusLine);
                }
                else
                {
                    hint.Text = ViewStrings.Bulk_BadDate;
                }
            }
        };
        box.AttachedToVisualTree += (_, _) => box.Focus();
        host.PlacementTarget = at;
        SetBarChild(host, this.BarChrome(new StackPanel { Orientation = Orientation.Horizontal, Children = { box, hint } }));
    }

    // A new card right under this one, in the same column, opened for typing.
    private void AddCardAfter(TodoRowViewModel row)
    {
        TodoDocument doc = this.viewModel!.Document;
        if (row.Task.Line >= doc.Lines.Count)
        {
            return;
        }

        string source = doc.Lines[row.Task.Line];
        string indent = source[..TodoParser.IndentOf(source).Length];
        List<string> lines = [.. doc.Lines];
        int at = Math.Min(row.Task.End, lines.Count);
        // Under a closed card the new one is open: a task is not born done, and a closed column shows only its
        // latest cards, so the new one could be out of sight.
        lines.Insert(at, indent + "[" + (row.Task.IsClosed ? ' ' : row.Task.Char) + "] ");
        this.ApplyLines(lines, at);
        this.EditRowLater(at);
    }

    private void EditRowLater(int line, int tries = 8) => Dispatcher.UIThread.Post(() =>
    {
        TodoRowViewModel? row = this.BoardScroller.GetVisualDescendants().OfType<Border>().Where(static b => b.Classes.Contains("card"))
            .Select(static b => b.DataContext).OfType<TodoRowViewModel>().FirstOrDefault(r => r.Task.Line == line && r.Owner == null);
        if (row != null)
        {
            this.viewModel?.StartEdit(row);
        }
        else if (tries > 0)
        {
            this.EditRowLater(line, tries - 1);
        }
    }, DispatcherPriority.Background);

    // Space: assign the card to me, or take me off it. Every selected card follows the one that has the keys.
    private void ToggleMe(TodoRowViewModel row, List<int> targets)
    {
        string me = this.viewModel!.Me;
        bool mine = row.Task.People.Any(p => string.Equals(p.Name, me, StringComparison.OrdinalIgnoreCase));
        if (TodoBulk.SetPerson(this.viewModel.Document, targets, me, !mine) is not { } lines)
        {
            return;
        }

        this.ApplyLines(lines, row.Task.Line);
        string onTasks = Plural.Pick(targets.Count, ViewStrings.Tasks_One, ViewStrings.Tasks_Other);
        this.viewModel.Status = TodoWorkspaceViewModel.Undoable(targets.Count > 1
            ? Fmt(mine ? ViewStrings.Status_Person_RemovedOn : ViewStrings.Status_Person_AssignedOn, me, onTasks)
            : Fmt(mine ? ViewStrings.Status_Person_Removed : ViewStrings.Status_Person_Assigned, me));
        this.FocusRowLater(row.Task.Line);
    }
}
