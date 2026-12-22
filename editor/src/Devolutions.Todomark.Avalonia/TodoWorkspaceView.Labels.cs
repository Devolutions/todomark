namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.Linq;
using Devolutions.Todomark.Views.Resources;
using static Devolutions.Todomark.Views.ViewText;
using global::Avalonia.Controls;
using global::Avalonia.Input;
using global::Avalonia.Interactivity;
using global::Avalonia.VisualTree;

// Badges, tags and categories turned into one another: the label under the pointer, every label of that name, or every
// label of a kind over the selected tasks or the sheet. Each is one edit that one Ctrl+Z reverts. Only moves that change
// something are offered: a menu never lists one that would do nothing.
public partial class TodoWorkspaceView
{
    private static readonly (TodoLabelKind From, TodoLabelKind To)[] LabelMoves =
    [
        (TodoLabelKind.Badge, TodoLabelKind.Tag),
        (TodoLabelKind.Badge, TodoLabelKind.Category),
        (TodoLabelKind.Tag, TodoLabelKind.Category),
        (TodoLabelKind.Tag, TodoLabelKind.Badge),
        (TodoLabelKind.Category, TodoLabelKind.Tag),
        (TodoLabelKind.Category, TodoLabelKind.Badge),
    ];

    // A badge on a Today, Planned or board row does what the editor's does. It is a button of its own inside the row's, so
    // a click (or Enter) shows the tasks that have it without opening the task.
    private void OnRowBadgeClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: string name } && this.viewModel is { } vm)
        {
            e.Handled = true;
            vm.SearchText = "\"{" + name + "}\"";
        }
    }

    // Right-click, the menu key or Shift+F10: its conversions.
    private void OnRowBadgeContext(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is Button badge)
        {
            e.Handled = true;
            this.ShowRowBadgeMenu(badge, e.TryGetPosition(badge, out _));
        }
    }

    // The menu key and Shift+F10 come through the rows' own key handling, which sends them here for a badge.
    private void ShowRowBadgeMenu(Button badge, bool atPointer)
    {
        if (badge.DataContext is not string name || this.viewModel is not { } vm
            || badge.GetVisualAncestors().OfType<Control>().Select(static c => c.DataContext).OfType<TodoRowViewModel>().FirstOrDefault() is not { } row)
        {
            return;
        }

        // A row of another open sheet: its line number means nothing in this sheet, and the conversions edit this editor.
        if (row.Owner != null)
        {
            vm.Status = Fmt(ViewStrings.Status_ConvertOtherSheet, name, row.SheetName ?? string.Empty);
            return;
        }

        TodoDocument doc = vm.Document;
        if (row.Line >= doc.Lines.Count || TodoLabels.On(doc.Lines[row.Line]).FirstOrDefault(l => l.Kind == TodoLabelKind.Badge && l.Name == name) is not { } label)
        {
            return;
        }

        // A column inside the braces: with "{A}{B}" B starts where A ends, and the edge would pick A.
        List<MenuItem> items = this.LabelItems(doc, row.Line, label.Start + 1);
        if (items.Count > 0)
        {
            MenuFlyout menu = new();
            foreach (MenuItem item in items)
            {
                menu.Items.Add(item);
            }

            menu.ShowAt(badge, showAtPointer: atPointer);
        }
    }

    // For the label under the pointer: turn it into each other kind, here and, when other tasks have it, in the whole sheet.
    private List<MenuItem> LabelItems(TodoDocument doc, int index, int column)
    {
        string line = doc.Lines[index];
        if (doc.LineInfo[index].Kind != TodoLineKind.Task || TodoLabels.On(line).FirstOrDefault(l => column >= l.Start && column <= l.End) is not { } label)
        {
            return [];
        }

        string shown = TodoLabels.Display(label.Kind, label.Name);
        List<int> holders = [.. TaskLines(doc).Where(i => Holds(doc, i, label.Kind, label.Name))];
        List<MenuItem> here = [];
        List<MenuItem> everywhere = [];
        foreach (TodoLabelKind to in TodoLabels.TargetsOf(label.Kind))
        {
            if (TodoLabels.NameAs(label, to) is not { } name)
            {
                continue;
            }

            string target = TodoLabels.Display(to, name);
            string after = TodoLabels.Convert(line, label, to);
            if (after != line)
            {
                // One category per task: the one it had stays on the task as a tag.
                string header = Fmt(ViewStrings.Label_Turn, shown, target);
                if (to == TodoLabelKind.Category && TodoLabels.CategoryOf(line) is { } old && !TodoLabels.SameName(old.Name, name))
                {
                    header = Fmt(ViewStrings.Label_Turn_BecomesTag, shown, target, TodoLabels.Display(old.Kind, old.Name));
                }

                MenuItem one = new() { Header = header };
                one.Click += (_, _) => this.ApplyLabelEdits(doc, new Dictionary<int, string> { [index] = after }, Fmt(ViewStrings.Label_Turned, shown, target));
                here.Add(one);
            }

            if (holders.Count > 1)
            {
                Dictionary<int, string> edits = Edits(doc, holders, l => TodoLabels.ConvertNamed(l, label.Kind, label.Name, to));
                if (edits.Count > 1)
                {
                    MenuItem all = new() { Header = Fmt(ViewStrings.Label_Turn_All, shown, target, edits.Count) };
                    all.Click += (_, _) => this.ApplyLabelEdits(doc, edits, Fmt(ViewStrings.Label_Turned_All, shown, target, edits.Count));
                    everywhere.Add(all);
                }
            }
        }

        return [.. here, .. everywhere];
    }

    // Every label of a kind turned into another over some tasks, one item per move that changes at least one of them.
    // The sheet offers no tag moves: a task often has several tags, and one name is better picked from its tag's own menu.
    private List<MenuItem> LabelMoveItems(TodoDocument doc, IReadOnlyCollection<int> lines, bool wholeSheet, Action? done = null)
    {
        List<MenuItem> items = [];
        foreach ((TodoLabelKind from, TodoLabelKind to) in LabelMoves)
        {
            if (wholeSheet && from == TodoLabelKind.Tag)
            {
                continue;
            }

            Dictionary<int, string> edits = Edits(doc, lines.Where(i => Holds(doc, i, from)), l => TodoLabels.ConvertKind(l, from, to));
            if (edits.Count == 0)
            {
                continue;
            }

            (string what, string turned) = LabelMoveTexts(from, to);
            string tasks = Plural.Pick(edits.Count, ViewStrings.Tasks_One, ViewStrings.Tasks_Other);
            MenuItem item = new() { Header = what + "  ·  " + tasks };
            item.Click += (_, _) =>
            {
                this.ApplyLabelEdits(doc, edits, Fmt(turned, tasks));
                done?.Invoke();
            };
            items.Add(item);
        }

        return items;
    }

    // A submenu of LabelMoveItems, or null when no move applies.
    private MenuItem? LabelMovesMenu(TodoDocument doc, IReadOnlyCollection<int> lines, bool wholeSheet, string header)
    {
        List<MenuItem> moves = this.LabelMoveItems(doc, lines, wholeSheet);
        if (moves.Count == 0)
        {
            return null;
        }

        MenuItem menu = new() { Header = header };
        foreach (MenuItem move in moves)
        {
            menu.Items.Add(move);
        }

        return menu;
    }

    // The caret stays where it was; the lines the menu read must still be there, unchanged.
    private void ApplyLabelEdits(TodoDocument doc, Dictionary<int, string> edits, string done)
    {
        if (this.viewModel?.Document is not { } now || now.Lines.Count != doc.Lines.Count || edits.Keys.Any(i => now.Lines[i] != doc.Lines[i]))
        {
            return;
        }

        List<string> lines = [.. now.Lines];
        foreach ((int index, string line) in edits)
        {
            lines[index] = line;
        }

        this.ApplyLines(lines, this.Editor.TextArea.Caret.Line - 1, this.Editor.TextArea.Caret.Column - 1);
        this.viewModel.Status = TodoWorkspaceViewModel.Undoable(done);
    }

    // Read from the parse the menu opened on, so a right-click on a large sheet reads no line again: only the lines that
    // hold the label are converted to count them.
    private static bool Holds(TodoDocument doc, int index, TodoLabelKind kind, string? name = null)
    {
        if (index >= doc.LineInfo.Count || doc.LineInfo[index] is not { Kind: TodoLineKind.Task, Task: { } task } || task.Line != index)
        {
            return false;
        }

        return kind switch
        {
            TodoLabelKind.Badge => TodoLabels.Badges(task.Text).Any(b => name == null || TodoLabels.SameName(b.Name, name)),
            TodoLabelKind.Tag => task.Markers.Any(m => m is { Type: TodoMarkerType.Tag, Value: null, Name: { } tag } && (name == null || TodoLabels.SameName(tag, name))),
            _ => task.Markers.Any(m => m is { Type: TodoMarkerType.Category, Name: { } category } && (name == null || TodoLabels.SameName(category, name))),
        };
    }

    // "Move the N completed tasks to Done": the closed tasks of the selection, of a section, or of the whole sheet, into the section that
    // "set done-section" names (Done by default), created when the sheet has none. Absent when none would move.
    private MenuItem? MoveClosedItem(TodoDocument doc, IReadOnlyCollection<int>? only, bool selection)
    {
        int count = TodoActions.ClosedOutsideDone(doc, only).Count;
        if (count == 0)
        {
            return null;
        }

        string doneName = TodoActions.DoneSectionName(doc);
        string completed = !selection
            ? Plural.Pick(count, ViewStrings.Tasks_Completed_One, ViewStrings.Tasks_Completed_Other)
            : Plural.Pick(count, ViewStrings.Tasks_SelectedCompleted_One, ViewStrings.Tasks_SelectedCompleted_Other);
        MenuItem item = new() { Header = Fmt(ViewStrings.Closed_Move, completed, doneName) };
        item.Click += (_, _) =>
        {
            // The lines the menu counted must still be the sheet's.
            if (this.viewModel?.Document is not { } current || !current.Lines.SequenceEqual(doc.Lines))
            {
                return;
            }

            (List<string> lines, int moved) = TodoActions.MoveClosedToDone(current, this.viewModel.Now, only);
            int caret = Math.Min(this.Editor.TextArea.Caret.Line - 1, lines.Count - 1);
            this.ApplyLines(lines, caret, 0);
            this.viewModel.Status = TodoWorkspaceViewModel.Undoable(Fmt(ViewStrings.Status_Moved_Tasks_To, Plural.Pick(moved, ViewStrings.Tasks_Completed_One, ViewStrings.Tasks_Completed_Other), doneName));
        };

        return item;
    }

    private static IEnumerable<int> TaskLines(TodoDocument doc) =>
        Enumerable.Range(0, Math.Min(doc.Lines.Count, doc.LineInfo.Count)).Where(i => doc.LineInfo[i].Kind == TodoLineKind.Task);

    private static Dictionary<int, string> Edits(TodoDocument doc, IEnumerable<int> lines, Func<string, string> convert)
    {
        Dictionary<int, string> edits = [];
        foreach (int i in lines)
        {
            if (i < doc.LineInfo.Count && doc.LineInfo[i].Kind == TodoLineKind.Task && convert(doc.Lines[i]) is var after && after != doc.Lines[i])
            {
                edits[i] = after;
            }
        }

        return edits;
    }

    // The menu item's words, and the status message's (a format for the number of tasks), for one move of labels.
    private static (string Menu, string Turned) LabelMoveTexts(TodoLabelKind from, TodoLabelKind to) => (from, to) switch
    {
        (TodoLabelKind.Badge, TodoLabelKind.Tag) => (ViewStrings.Label_Move_Badges_Tags, ViewStrings.Label_Turned_Badges_Tags),
        (TodoLabelKind.Badge, TodoLabelKind.Category) => (ViewStrings.Label_Move_Badges_Categories, ViewStrings.Label_Turned_Badges_Categories),
        (TodoLabelKind.Tag, TodoLabelKind.Category) => (ViewStrings.Label_Move_Tags_Categories, ViewStrings.Label_Turned_Tags_Categories),
        (TodoLabelKind.Tag, TodoLabelKind.Badge) => (ViewStrings.Label_Move_Tags_Badges, ViewStrings.Label_Turned_Tags_Badges),
        (TodoLabelKind.Category, TodoLabelKind.Tag) => (ViewStrings.Label_Move_Categories_Tags, ViewStrings.Label_Turned_Categories_Tags),
        _ => (ViewStrings.Label_Move_Categories_Badges, ViewStrings.Label_Turned_Categories_Badges),
    };
}
