namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Devolutions.Todomark.Views.Resources;
using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Controls.Shapes;
using global::Avalonia.Input;
using global::Avalonia.Layout;
using global::Avalonia.LogicalTree;
using global::Avalonia.Media;

// The editor's right-click menu: only what applies to what was clicked (a task, a link, a label, a heading, several
// tasks, any other line). The usual changes to a task (status, due date, priority, colour) and the clipboard are rows of
// one-click buttons inside the menu; the section's own actions sit under one "Section" row, on every line.
public partial class TodoWorkspaceView
{
    private static readonly (string Word, Func<string> Label)[] DueChips =
    [
        ("today", () => WorkspaceStrings.Menu_Due_Today),
        ("tomorrow", () => WorkspaceStrings.Menu_Due_Tomorrow),
        ("next week", () => WorkspaceStrings.Menu_Due_NextWeek),
    ];

    private void ShowLineMenu(TodoDocument doc, int index, int column, Point? at = null)
    {
        MenuFlyout menu = new() { Placement = PlacementMode.Pointer };
        if (at is { } point)
        {
            // Opened from the keyboard (Shift+F10, the menu key): under the caret.
            menu.Placement = PlacementMode.AnchorAndGravity;
            menu.PlacementAnchor = global::Avalonia.Controls.Primitives.PopupPositioning.PopupAnchor.TopLeft;
            menu.PlacementGravity = global::Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.BottomRight;
            menu.HorizontalOffset = point.X;
            menu.VerticalOffset = point.Y;
        }

        TodoLineKind kind = doc.LineInfo[index].Kind;
        bool isTask = kind == TodoLineKind.Task;
        bool isHeading = SectionHeadingAt(doc, index);

        // Several tasks selected and the click inside them: every change applies to all of them.
        List<int> selected = this.SelectionSpan() is { } span && span.EndLine > span.Line && index >= span.Line && index <= span.EndLine ? this.SelectedTaskLines() : [];
        bool many = selected.Count > 1;
        List<int> Targets() => many ? selected : [index];

        // The link under the pointer comes first, so the usual right-click lands on it.
        List<(int Start, int End, TodoMarker? Marker)> links = this.LinksOn(doc, index);
        bool first = true;
        foreach ((int start, int end, TodoMarker? marker) in links.OrderBy(l => column >= l.Start && column <= l.End ? 0 : 1))
        {
            string label = marker!.Type == TodoMarkerType.SheetLink ? TodoLinks.Parse(marker.Value!).DisplayLabel : TodoUrls.ShortLabel(marker.Value!);
            MenuItem open = new() { Header = string.Format(CultureInfo.CurrentCulture, WorkspaceStrings.Menu_OpenLink, label.Length > 48 ? label[..47] + "…" : label), FontWeight = first ? FontWeight.SemiBold : FontWeight.Normal };
            open.Click += (_, _) => this.Follow(marker);
            menu.Items.Add(open);
            if (first && marker.Type == TodoMarkerType.Link)
            {
                MenuItem address = new() { Header = WorkspaceStrings.Menu_CopyLinkAddress };
                address.Click += (_, _) => this.CopyText(marker.Value!);
                menu.Items.Add(address);
            }

            first = false;
        }

        // Then the badge, tag or category under the pointer.
        List<MenuItem> labelItems = this.LabelItems(doc, index, column);
        foreach (MenuItem item in labelItems)
        {
            menu.Items.Add(item);
        }

        if (links.Count > 0 || labelItems.Count > 0)
        {
            menu.Items.Add(new Separator());
        }

        if (many)
        {
            menu.Items.Add(new MenuItem { Header = Plural.Pick(selected.Count, ViewStrings.Selected_One, ViewStrings.Selected_Other), IsEnabled = false, FontWeight = FontWeight.SemiBold });
        }
        else
        {
            menu.Items.Add(this.ClipboardRow(menu, doc, index));
        }

        // The task's own changes, one click each.
        if (isTask || many)
        {
            List<TodoTask> tasks = [.. TodoEdits.AllTasks(doc).Where(t => Targets().Contains(t.Line))];
            menu.Items.Add(new Separator());
            menu.Items.Add(this.StatusRow(menu, doc, tasks, Targets));
            menu.Items.Add(this.DueRow(menu, tasks, Targets, many ? null : index));
            menu.Items.Add(this.PriorityRow(menu, tasks, Targets));
            menu.Items.Add(new Separator());

            MenuItem progress = new() { Header = WorkspaceStrings.Menu_Progress };
            foreach (Control item in this.ProgressItems(Targets))
            {
                progress.Items.Add(item);
            }

            menu.Items.Add(progress);
        }
        else
        {
            menu.Items.Add(new Separator());
        }

        if (this.MoveToSectionItem(doc, index) is { } move)
        {
            menu.Items.Add(move);
        }

        // The whole sheet's closed tasks (or the selection's) in one click from any line; a heading alone has its section's below.
        if ((many || !isHeading) && this.MoveClosedItem(doc, many ? selected : null, selection: many) is { } toDone)
        {
            menu.Items.Add(toDone);
        }

        if (many && this.LabelMovesMenu(doc, selected, wholeSheet: false, string.Format(CultureInfo.CurrentCulture, WorkspaceStrings.Menu_ConvertSelected, selected.Count)) is { } turn)
        {
            menu.Items.Add(turn);
        }

        // The section's actions: plain rows on its heading, one "Section" row anywhere else in it.
        if (!many && doc.LineInfo[index].Kind == TodoLineKind.Heading)
        {
            foreach (Control item in this.HeadingItems(doc, index))
            {
                menu.Items.Add(item);
            }
        }

        List<Control> sectionItems = this.SectionItems(doc, index, isHeading, many);
        bool inSection = TodoOutline.Build(doc).Any(e => e.Line <= index);
        if (isHeading || !inSection)
        {
            foreach (Control item in sectionItems)
            {
                menu.Items.Add(item);
            }
        }
        else if (sectionItems.Count > 0 && TodoOutline.Build(doc).LastOrDefault(e => e.Line <= index) is { } entry)
        {
            MenuItem section = new() { Header = string.Format(CultureInfo.CurrentCulture, WorkspaceStrings.Menu_Section, entry.Name) };
            foreach (Control item in sectionItems)
            {
                section.Items.Add(item);
            }

            menu.Items.Add(section);
        }

        // Every label of the sheet at once: offered on the lines that are about the sheet, not one task.
        if (!isTask && !many && !isHeading && this.LabelMovesMenu(doc, [.. TaskLines(doc)], wholeSheet: true, WorkspaceStrings.Menu_ConvertSheet) is { } sheetMoves)
        {
            menu.Items.Add(sheetMoves);
        }

        menu.Items.Add(this.CopyLinkItem(kind, index, isHeading));

        if (many)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(this.ClipboardRow(menu, doc, index));
        }

        // A separator left last or doubled by a case that had nothing to add.
        for (int i = menu.Items.Count - 1; i > 0; i--)
        {
            if (menu.Items[i] is Separator && (i == menu.Items.Count - 1 || menu.Items[i - 1] is Separator))
            {
                menu.Items.RemoveAt(i);
            }
        }

        menu.ShowAt(this.Editor);
    }

    private static bool SectionHeadingAt(TodoDocument doc, int index) => TodoOutline.Build(doc).Any(e => e.Line == index);

    // Sort, sweep the closed tasks, move the section out, fold it, link to it.
    private List<Control> SectionItems(TodoDocument doc, int index, bool onHeading, bool many)
    {
        List<Control> items = [];
        List<TodoOutlineEntry> outline = TodoOutline.Build(doc);
        TodoOutlineEntry? entry = outline.LastOrDefault(e => e.Line <= index);

        // The run sorted is the one under the pointer; from the heading or a line between runs, the section's first.
        int sortLine = index;
        if (TodoSort.RunAt(doc, index) == null && entry != null)
        {
            int end = outline.FirstOrDefault(e => e.Line > entry.Line)?.Line ?? doc.LineInfo.Count;
            sortLine = Enumerable.Range(entry.Line + 1, Math.Max(0, end - entry.Line - 1)).FirstOrDefault(i => doc.LineInfo[i].Kind == TodoLineKind.Task && TodoSort.RunAt(doc, i) != null, -1);
        }

        if (sortLine >= 0 && TodoSort.RunAt(doc, sortLine) is { } run)
        {
            MenuItem sort = new() { Header = string.Format(CultureInfo.CurrentCulture, WorkspaceStrings.Menu_Sort, run.Count) };

            // By name first: on a sheet of plain text, with no dates, priorities or categories, it is the one that works.
            foreach ((string label, TodoSortKey key, string sorted) in new[]
            {
                (WorkspaceStrings.Menu_SortByName, TodoSortKey.Title, WorkspaceStrings.Message_SortedByName),
                (WorkspaceStrings.Menu_SortByStatus, TodoSortKey.Status, WorkspaceStrings.Message_SortedByStatus),
                (WorkspaceStrings.Menu_SortByPriority, TodoSortKey.Priority, WorkspaceStrings.Message_SortedByPriority),
                (WorkspaceStrings.Menu_SortByDue, TodoSortKey.Due, WorkspaceStrings.Message_SortedByDue),
                (WorkspaceStrings.Menu_SortByCategory, TodoSortKey.Category, WorkspaceStrings.Message_SortedByCategory),
            })
            {
                MenuItem item = new() { Header = label };
                item.Click += (_, _) =>
                {
                    this.ApplyLines(TodoSort.Sort(doc, sortLine, key), run.Start, 0);
                    if (this.viewModel != null)
                    {
                        this.viewModel.Status = string.Format(CultureInfo.CurrentCulture, sorted, run.Count);
                    }
                };
                sort.Items.Add(item);
            }

            items.Add(sort);
        }

        // The section's own closed tasks, when they are not simply all of the sheet's: those have their row in the menu
        // itself, as a selection's do.
        if (entry != null && !many)
        {
            int last = outline.FirstOrDefault(e => e.Line > entry.Line)?.Line ?? doc.LineInfo.Count;
            List<int> own = [.. Enumerable.Range(entry.Line, last - entry.Line).Where(i => doc.LineInfo[i].Kind == TodoLineKind.Task)];
            bool all = TodoActions.ClosedOutsideDone(doc, own).Count == TodoActions.ClosedOutsideDone(doc).Count;
            if ((onHeading || !all) && this.MoveClosedItem(doc, own, selection: false) is { } toDone)
            {
                items.Add(toDone);
            }
        }

        if (this.MoveSectionOutItem(doc, index) is { } moveOut)
        {
            items.Add(moveOut);
        }

        if (this.HeadingAtOrAbove(index) is { } heading)
        {
            MenuItem fold = new() { Header = WorkspaceStrings.Menu_FoldSection };
            fold.Click += (_, _) => this.ToggleFold(heading);
            items.Add(fold);
        }

        if (!onHeading && entry != null)
        {
            MenuItem link = new() { Header = WorkspaceStrings.Menu_CopySectionLink };
            link.Click += (_, _) => this.CopyLinkTo(entry.Line);
            items.Add(link);
        }

        return items;
    }

    // "Copy link ▸ to this line / to this sheet"; on a heading, the section's link; on a blank line, the sheet's.
    private Control CopyLinkItem(TodoLineKind kind, int index, bool onHeading)
    {
        bool hasFile = this.viewModel?.FilePath != null;
        if (kind is TodoLineKind.Header or TodoLineKind.Blank)
        {
            MenuItem sheet = new() { Header = WorkspaceStrings.Menu_CopySheetLink, IsEnabled = hasFile };
            sheet.Click += (_, _) => this.CopyText("[[" + this.SheetReference() + "]]");
            return sheet;
        }

        MenuItem copy = new() { Header = WorkspaceStrings.Menu_CopyLink };
        MenuItem line = new() { Header = onHeading ? WorkspaceStrings.Menu_CopySectionLink : WorkspaceStrings.Menu_CopyLineLink };
        line.Click += (_, _) => this.CopyLinkTo(index);
        MenuItem toSheet = new() { Header = WorkspaceStrings.Menu_CopySheetLink, IsEnabled = hasFile };
        toSheet.Click += (_, _) => this.CopyText("[[" + this.SheetReference() + "]]");
        copy.Items.Add(line);
        copy.Items.Add(toSheet);
        return copy;
    }

    // ---------- rows of buttons ----------

    // Cut, Copy, Paste and Paste as text, as icons, as in the Windows 11 file menus.
    // With nothing selected, Cut and Copy take the whole line, or on a heading its whole section, as in VS Code.
    private MenuItem ClipboardRow(MenuFlyout menu, TodoDocument doc, int index)
    {
        bool hasSelection = this.Editor.SelectionLength > 0;
        (int from, int to) = WholeRange(doc, index);
        void Take(bool cut)
        {
            if (hasSelection)
            {
                if (cut) { this.Editor.Cut(); } else { this.Editor.Copy(); }
                return;
            }

            AvaloniaEdit.Document.TextDocument text = this.Editor.Document;
            if (to >= text.LineCount)
            {
                return;
            }

            AvaloniaEdit.Document.DocumentLine first = text.GetLineByNumber(from + 1);
            AvaloniaEdit.Document.DocumentLine last = text.GetLineByNumber(to + 1);
            int end = last.EndOffset + last.DelimiterLength;
            string copied = text.GetText(first.Offset, end - first.Offset);
            this.CopyText(last.DelimiterLength == 0 ? copied + doc.Eol : copied);
            if (cut)
            {
                text.Remove(first.Offset, end - first.Offset);
            }
        }

        StackPanel row = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
        row.Children.Add(this.RowButton(menu, Icon("cut"), WorkspaceStrings.Menu_Cut, Keys("X"), false, true, () => Take(cut: true)));
        row.Children.Add(this.RowButton(menu, Icon("copy"), WorkspaceStrings.Menu_Copy, Keys("C"), false, true, () => Take(cut: false)));
        row.Children.Add(this.RowButton(menu, Icon("paste"), WorkspaceStrings.Menu_Paste, Keys("V"), false, true, this.PasteConverted));
        row.Children.Add(this.RowButton(menu, Icon("pastetext"), WorkspaceStrings.Menu_PasteAsText, Keys("Shift+V"), false, true, () => this.Editor.Paste()));
        return ControlRow(null, row);
    }

    // The sheet's statuses as the boxes typed in it; the one every target has is lit.
    private MenuItem StatusRow(MenuFlyout menu, TodoDocument doc, List<TodoTask> tasks, Func<List<int>> targets)
    {
        // Every status of the sheet, its own ones too; a long list wraps.
        WrapPanel row = new() { Orientation = Orientation.Horizontal, MaxWidth = 260 };
        foreach (TodoStatus status in doc.Statuses.Where(static s => !s.Unknown))
        {
            bool on = tasks.Count > 0 && tasks.All(t => t.Char == status.Char);
            row.Children.Add(this.RowButton(menu, BoxText("[" + status.Char + "]"), status.Name, null, on, true, () => this.ApplyBulk(TodoBulkAction.Status, status.Char.ToString(), targets())));
        }

        return ControlRow(WorkspaceStrings.Menu_Row_Status, row);
    }

    // Today, Tomorrow, Next week, a calendar for any other day, and × when a date is set.
    private MenuItem DueRow(MenuFlyout menu, List<TodoTask> tasks, Func<List<int>> targets, int? single)
    {
        StackPanel row = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
        foreach ((string word, Func<string> label) in DueChips)
        {
            row.Children.Add(this.RowButton(menu, ChipText(label()), label(), null, false, true, () => this.ApplyBulk(TodoBulkAction.Due, word, targets())));
        }

        if (single is { } line)
        {
            row.Children.Add(this.RowButton(menu, Icon("calendar"), WorkspaceStrings.Menu_Due_Pick, null, false, true, () => this.ShowDuePicker(line)));
        }

        if (tasks.Any(static t => t.Due != null))
        {
            row.Children.Add(this.RowButton(menu, ChipText("×"), WorkspaceStrings.Menu_Due_Clear, null, false, true, () => this.ClearDue(targets())));
        }

        return ControlRow(WorkspaceStrings.Menu_Row_Due, row);
    }

    // ! !! !!! (the lit one again removes it), then the colours; the last dot takes every colour off.
    private MenuItem PriorityRow(MenuFlyout menu, List<TodoTask> tasks, Func<List<int>> targets)
    {
        StackPanel row = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
        for (int level = 1; level <= 3; level++)
        {
            int set = level;
            bool on = tasks.Count > 0 && tasks.All(t => t.Priority == set);
            TextBlock bangs = new() { Text = new string('!', set), FontWeight = FontWeight.Bold, Foreground = this.FindBrush("text-danger") ?? Brushes.Firebrick, HorizontalAlignment = HorizontalAlignment.Center };
            row.Children.Add(this.RowButton(menu, bangs, string.Format(CultureInfo.CurrentCulture, WorkspaceStrings.Menu_PriorityLevel, set), Keys("Shift+" + set), on, true, () => this.ApplyBulk(TodoBulkAction.Priority, (on ? 0 : set).ToString(CultureInfo.InvariantCulture), targets())));
        }

        row.Children.Add(new Border { Width = 1, Margin = new Thickness(4, 4), Background = this.FindBrush("border-200") ?? Brushes.LightGray });
        foreach (string color in TodoTaskStyle.Colors)
        {
            bool on = tasks.Count > 0 && tasks.All(t => TodoTaskStyle.HasColor(t, color));
            Ellipse dot = new() { Width = 12, Height = 12, Fill = TodoRowViewModel.BrushOf(color) };
            row.Children.Add(this.RowButton(menu, dot, ColorName(color), null, on, true, () => this.ApplyBulk(TodoBulkAction.Color, color, targets()), compact: true));
        }

        Ellipse none = new() { Width = 12, Height = 12, Stroke = this.FindBrush("text-200") ?? Brushes.Gray, StrokeThickness = 1 };
        row.Children.Add(this.RowButton(menu, none, ViewStrings.Color_None, null, false, true, () => this.ApplyBulk(TodoBulkAction.Color, TodoUpdate.None, targets()), compact: true));
        return ControlRow(WorkspaceStrings.Menu_Row_Priority, row);
    }

    // One button of a row: closes the menu and acts; lit when it is what the task already has.
    private Button RowButton(MenuFlyout menu, Control content, string name, string? keys, bool on, bool enabled, Action act, bool compact = false)
    {
        Button button = new()
        {
            Content = content,
            Classes = { "ghost", "menurow" },
            Padding = compact ? new Thickness(4) : new Thickness(6, 4),
            MinWidth = compact ? 22 : 28,
            MinHeight = 26,
            IsEnabled = enabled,
            Cursor = new Cursor(StandardCursorType.Hand),
            [ToolTip.TipProperty] = keys == null ? name : name + "  " + keys,
            [global::Avalonia.Automation.AutomationProperties.NameProperty] = name,
        };
        button.Classes.Set("on", on);
        button.Click += (_, e) =>
        {
            e.Handled = true;
            menu.Hide();
            act();
        };
        return button;
    }

    // A row hosted in the menu: its label on the left, its buttons after; the row itself is not a menu choice.
    private static MenuItem ControlRow(string? label, Control buttons)
    {
        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        if (label != null)
        {
            grid.Children.Add(new TextBlock { Text = label, Width = 64, FontSize = 12, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center });
        }

        // Keys: Right or Enter on the row goes to its first button, Left and Right move along, Enter presses (Button's own).
        static List<Button> Buttons(Control panel) => [.. panel.GetLogicalDescendants().OfType<Button>().Where(static b => b.IsEnabled)];
        buttons.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key is not (Key.Left or Key.Right) || e.Source is not Button current)
            {
                return;
            }

            List<Button> all = Buttons(buttons);
            int at = all.IndexOf(current) + (e.Key == Key.Right ? 1 : -1);
            if (at >= 0 && at < all.Count)
            {
                all[at].Focus(NavigationMethod.Directional);
            }

            e.Handled = true;
        }, global::Avalonia.Interactivity.RoutingStrategies.Tunnel);

        Grid.SetColumn(buttons, label == null ? 0 : 1);
        Grid.SetColumnSpan(buttons, label == null ? 2 : 1);
        grid.Children.Add(buttons);
        MenuItem row = new() { Header = grid, Classes = { "controlrow" }, StaysOpenOnClick = true, Padding = new Thickness(8, 2) };
        row.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key is Key.Right or Key.Enter && ReferenceEquals(e.Source, row) && Buttons(buttons).FirstOrDefault() is { } first)
            {
                first.Focus(NavigationMethod.Directional);
                e.Handled = true;
            }
        }, global::Avalonia.Interactivity.RoutingStrategies.Tunnel);
        return row;
    }

    // The clicked line, or a heading with everything under it up to the next heading of its level or higher.
    private static (int From, int To) WholeRange(TodoDocument doc, int index)
    {
        List<TodoOutlineEntry> outline = TodoOutline.Build(doc);
        if (outline.FirstOrDefault(e => e.Line == index) is not { } heading)
        {
            return (index, index);
        }

        int next = outline.FirstOrDefault(e => e.Line > index && e.Level <= heading.Level)?.Line ?? doc.Lines.Count;
        int to = next - 1;
        while (to > index && string.IsNullOrWhiteSpace(doc.Lines[to]))
        {
            to--;
        }

        return (index, to);
    }

    // A shortcut as the platform writes it: Ctrl+ on Windows and Linux, ⌘ on macOS.
    private static string Keys(string rest) => (TodoKeys.Command == KeyModifiers.Meta ? "⌘" : "Ctrl+") + rest;

    private static TodoIcon Icon(string kind) => new() { Kind = kind, Width = 16, Height = 16 };

    private static TextBlock BoxText(string text) => new() { Text = text, FontFamily = new FontFamily("Cascadia Mono,Consolas,Menlo,monospace"), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center };

    private static TextBlock ChipText(string text) => new() { Text = text, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center };

    // Takes the due date off: the "-> date" or "@due=" marker, and the space before it.
    private void ClearDue(List<int> lines)
    {
        if (this.viewModel == null)
        {
            return;
        }

        TodoDocument doc = this.viewModel.Document;
        List<string> edited = [.. doc.Lines];
        bool changed = false;
        foreach (int i in lines.Where(i => i < edited.Count && doc.LineInfo[i].Kind == TodoLineKind.Task))
        {
            string line = edited[i];
            int head = Math.Min(TodoParser.IndentOf(line).Length + 3, line.Length);
            string body = line[head..].Trim();
            // Every due on the line: the "-> date" and any @due tag holding a date, the last first so the others keep their place.
            List<TodoMarker> dues = [.. TodoParser.ParseMarkers(body).Where(static m => m.Type == TodoMarkerType.Due || (m.Type == TodoMarkerType.Tag && string.Equals(m.Name, "due", StringComparison.OrdinalIgnoreCase) && TodoParser.IsDueValue(m.Value))).OrderByDescending(static m => m.Start)];
            if (dues.Count == 0)
            {
                continue;
            }

            foreach (TodoMarker due in dues)
            {
                body = (body[..due.Start].TrimEnd() + " " + body[due.End..].TrimStart()).Trim();
            }
            edited[i] = line[..head] + (body.Length > 0 ? " " + body : string.Empty);
            changed = true;
        }

        if (changed)
        {
            this.ApplyLines(edited, lines.Min());
            this.viewModel.Status = ViewStrings.Status_Bulk_Due;
        }
    }
}
