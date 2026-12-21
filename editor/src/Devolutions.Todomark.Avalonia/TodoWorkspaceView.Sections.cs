namespace Devolutions.Todomark.Views;

using System;
using System.Linq;
using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Input;
using global::Avalonia.Interactivity;
using global::Avalonia.Threading;
using global::Avalonia.VisualTree;

// The side panel's Sections list: a click or Enter goes to that heading in the list, and the section the caret is in
// stays marked while you move through the sheet.
public partial class TodoWorkspaceView
{
    private bool markingSection;

    // The left panel as a rail of icons or in full; every open sheet follows, and the app keeps the choice.
    private void OnToggleCompactNav(object? sender, RoutedEventArgs e) => TodoAppearance.SetCompactNav(!TodoAppearance.CompactNav);

    private void OnCompactSections(object? sender, RoutedEventArgs e) => this.ShowSectionsFlyout();

    // The compact panel's sections: the same list as a flyout beside the rail, the current one checked.
    private void ShowSectionsFlyout()
    {
        if (this.viewModel is not { HasSections: true } vm)
        {
            return;
        }

        MenuFlyout menu = new() { Placement = PlacementMode.RightEdgeAlignedTop };
        // The section holding the caret, worked out here: the hidden list beside it doesn't follow the caret.
        int caret = vm.IsCalendarView || vm.IsTaskView ? -1 : this.Editor.TextArea.Caret.Line - 1;
        System.Collections.Generic.List<TodoSectionItem> all = vm.AllSectionItems;
        TodoSectionItem? current = all.LastOrDefault(s => s.Entry.Line <= caret);
        foreach (TodoSectionItem item in all)
        {
            MenuItem entry = new()
            {
                Header = item.CountText.Length > 0 ? item.Name + "   " + item.CountText : item.Name,
                Padding = new Thickness(10 + item.Indent.Left, 4, 10, 4),
                ToggleType = MenuItemToggleType.CheckBox,
                IsChecked = ReferenceEquals(item, current),
            };
            entry.Click += (_, _) => this.GoToSection(item);
            menu.Items.Add(entry);
        }

        menu.ShowAt(this.CompactSectionsButton);
    }

    private void OnToggleSections(object? sender, RoutedEventArgs e)
    {
        if (this.viewModel != null)
        {
            this.viewModel.SectionsExpanded = !this.viewModel.SectionsExpanded;
            this.MarkCurrentSection();
        }
    }

    private void OnSectionTapped(object? sender, TappedEventArgs e)
    {
        if (!this.sectionJustDragged && (e.Source as Control)?.DataContext is TodoSectionItem item)
        {
            // The chevron folds or unfolds the subsections; it doesn't go to the section.
            if (e.Source is Control { Tag: "chevron" } or Border { Child: Control { Tag: "chevron" } } && item.HasChevron)
            {
                this.viewModel?.ToggleSection(item);
                e.Handled = true;
                return;
            }

            this.GoToSection(item);
            this.CloseCompactNavAfterSection();
        }
    }

    private void OnSectionKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && this.SectionList.SelectedItem is TodoSectionItem item)
        {
            this.GoToSection(item);
            e.Handled = true;
        }
        else if (e.Key is Key.Left or Key.Right && this.SectionList.SelectedItem is TodoSectionItem { HasChevron: true } parent
            && parent.Collapsed == (e.Key == Key.Right) && this.viewModel is { } vm)
        {
            // Left folds a section's subsections and Right unfolds them, as in a tree; the row stays selected.
            int line = parent.Entry.Line;
            vm.ToggleSection(parent);
            TodoSectionItem? again = vm.Sections.FirstOrDefault(s => s.Entry.Line == line);
            this.SectionList.SelectedItem = again;

            // The rows were rebuilt: keyboard focus goes back to the row, once its new container exists.
            this.SectionList.Focus();
            Dispatcher.UIThread.Post(
                () =>
                {
                    if (again == null || this.SectionList.ContainerFromItem(again)?.Focus() != true)
                    {
                        this.SectionList.Focus();
                    }
                },
                DispatcherPriority.Background);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            this.Editor.TextArea.Focus();
            e.Handled = true;
        }
    }

    // Ctrl+Shift+O, as in VS Code: opens the side panel on the sections, the current one selected; arrows, the first
    // letters of a name and Enter go to one.
    private bool HandleSectionKeys(KeyEventArgs e)
    {
        if (this.viewModel == null || e.Key != Key.O || e.KeyModifiers != (TodoKeys.Command | KeyModifiers.Shift) || !this.viewModel.HasSections)
        {
            return false;
        }

        this.OpenSectionPicker();
        return true;
    }

    // The side panel on the sections, the current one selected and focused: Ctrl+Shift+O and the status bar's place.
    private void OpenSectionPicker()
    {
        if (this.viewModel is not { HasSections: true })
        {
            return;
        }

        if (TodoAppearance.CompactNav)
        {
            this.viewModel.ShowSidePanel = true;
            Dispatcher.UIThread.Post(this.ShowSectionsFlyout, DispatcherPriority.Loaded);
            return;
        }

        this.viewModel.ShowSidePanel = true;
        this.viewModel.SectionsExpanded = true;
        this.MarkCurrentSection();
        Dispatcher.UIThread.Post(() =>
        {
            int index = Math.Max(0, this.SectionList.SelectedIndex);
            this.SectionList.SelectedIndex = index;
            this.SectionList.ScrollIntoView(index);
            (this.SectionList.ContainerFromIndex(index) ?? this.SectionList).Focus(NavigationMethod.Directional);
        }, DispatcherPriority.Input);
    }

    // The heading goes to the top of the list, with the caret on it.
    private void GoToSection(TodoSectionItem item)
    {
        if (this.viewModel == null)
        {
            return;
        }

        this.viewModel.SetText(this.Editor.Text);
        int line = Math.Min(this.viewModel.CurrentLineOf(item), this.Editor.Document.LineCount - 1);
        this.viewModel.CurrentView = TodoWorkspaceViewModel.ListKey;
        Dispatcher.UIThread.Post(() =>
        {
            // Not MoveCaret: bringing the caret into view would leave the heading wherever it was, often at the bottom.
            this.Editor.CaretOffset = this.Editor.Document.GetLineByNumber(line + 1).Offset;
            this.Editor.TextArea.Focus();
            Dispatcher.UIThread.Post(() =>
            {
                // TextEditor.ScrollToVerticalOffset does nothing in AvaloniaEdit 12: the editor's ScrollViewer takes it.
                AvaloniaEdit.Rendering.TextView view = this.Editor.TextArea.TextView;
                if (view.FindAncestorOfType<ScrollViewer>() is { } scroller)
                {
                    // The top of the row the line is drawn in. The first line after the hidden header shares that row
                    // with the header, so GetVisualTopByDocumentLine (which sees it as folded) gave the next row down.
                    double top = view.GetVisualPosition(new AvaloniaEdit.TextViewPosition(line + 1, 1), AvaloniaEdit.Rendering.VisualYPosition.LineTop).Y;
                    scroller.Offset = new global::Avalonia.Vector(scroller.Offset.X, Math.Max(0, top - 8));
                }
            }, DispatcherPriority.Background);
        }, DispatcherPriority.Background);
    }

    private string sectionPrefix = string.Empty;

    private DateTime sectionTyped;

    // Letters typed within a second add up, like Explorer: "DEVS" picks DEVSEC over DEVEX.
    private void OnSectionTextInput(object? sender, TextInputEventArgs e)
    {
        if (this.viewModel == null || string.IsNullOrEmpty(e.Text))
        {
            return;
        }

        DateTime now = DateTime.UtcNow;
        this.sectionPrefix = (now - this.sectionTyped).TotalSeconds < 1 ? this.sectionPrefix + e.Text : e.Text;
        this.sectionTyped = now;
        TodoSectionItem? match = this.viewModel.Sections.FirstOrDefault(s => s.Name.StartsWith(this.sectionPrefix, StringComparison.CurrentCultureIgnoreCase))
            ?? this.viewModel.Sections.FirstOrDefault(s => s.Name.Contains(this.sectionPrefix, StringComparison.CurrentCultureIgnoreCase));
        if (match != null)
        {
            this.SectionList.SelectedItem = match;
            this.SectionList.ScrollIntoView(match);
            (this.SectionList.ContainerFromItem(match) as InputElement)?.Focus(NavigationMethod.Directional);
        }

        e.Handled = true;
    }

    // A renamed or moved heading changes the status bar's place too, though the caret stays on its line.
    private void OnSectionsChanged(object? sender, EventArgs e)
    {
        this.MarkCurrentSection();
        this.UpdateCaretPlace(this.Editor.TextArea.Caret.Line - 1);
    }

    // Selects the last section that starts at or above the caret. Only while the list is shown: a hidden list has
    // nothing to mark, and walking it on every caret move would cost a large sheet for nothing.
    private void MarkCurrentSection()
    {
        if (this.viewModel is not { ShowSectionList: true, ShowSidePanel: true } || this.markingSection)
        {
            return;
        }

        // The calendar and the task views are not about the caret's section: none is marked there.
        int caret = this.viewModel.IsCalendarView || this.viewModel.IsTaskView ? -1 : this.Editor.TextArea.Caret.Line - 1;
        TodoSectionItem? current = null;
        foreach (TodoSectionItem item in this.viewModel.Sections)
        {
            if (item.Entry.Line > caret)
            {
                break;
            }

            current = item;
        }

        if (!ReferenceEquals(this.SectionList.SelectedItem, current))
        {
            this.markingSection = true;

            // Laid out first: scrolling to a row with no container yet moved the list down a pixel each time.
            if (current != null && this.SectionList.ContainerFromItem(current) == null)
            {
                this.SectionList.UpdateLayout();
            }

            this.SectionList.SelectedItem = current;
            if (current != null)
            {
                this.SectionList.ScrollIntoView(current);
            }

            this.markingSection = false;
        }
    }
}
