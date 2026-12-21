namespace Devolutions.Todomark.Views;

using System.Collections.Generic;
using System.Linq;
using Devolutions.Todomark.Views.Resources;
using static Devolutions.Todomark.Views.ViewText;
using global::Avalonia.Controls;
using global::Avalonia.Controls.Shapes;
using global::Avalonia.Input;
using global::Avalonia.Interactivity;

// A heading's own actions, so nobody has to know ## or the header line: Tab makes it a subsection of the section above,
// Shift+Tab moves it out a level (its subsections follow), and a colour from the same six as tasks.
public partial class TodoWorkspaceView
{
    // Tab (+1) or Shift+Tab (-1) on a heading line. True when the key was the heading's, done or not, so it never
    // indents the line: an indented heading would stop being one.
    private bool ChangeHeadingLevel(TodoDocument doc, int index, int step)
    {
        if (doc.LineInfo[index].Kind != TodoLineKind.Heading)
        {
            return false;
        }

        if (TodoSections.ChangeLevel(doc, index, step) is { } lines)
        {
            this.ApplyLines(lines, index, System.Math.Max(0, this.ColumnInLine() + step));
        }
        else if (this.viewModel != null)
        {
            this.viewModel.Status = step > 0 ? WorkspaceStrings.Status_NoSectionAbove : WorkspaceStrings.Status_TopLevel;
        }

        return true;
    }

    // Make it a subsection, move it out, and its colour: on the heading's right-click menu and the side panel's.
    private List<Control> HeadingItems(TodoDocument doc, int index)
    {
        List<Control> items = [];
        if (doc.Sections.FirstOrDefault(s => s.Line == index) is not { } heading)
        {
            return items;
        }

        TodoHeading? parent = TodoSections.NewParent(doc, index);
        MenuItem nest = new()
        {
            Header = Fmt(WorkspaceStrings.Menu_MakeSubsection, parent?.Name ?? string.Empty),
            InputGesture = new KeyGesture(Key.Tab),
            IsVisible = parent != null,
            IsEnabled = TodoSections.CanChangeLevel(doc, index, 1),
        };
        nest.Click += (_, _) => this.ApplyHeadingLevel(index, 1);
        items.Add(nest);

        MenuItem outward = new()
        {
            Header = WorkspaceStrings.Menu_MoveOutLevel,
            InputGesture = new KeyGesture(Key.Tab, KeyModifiers.Shift),
            IsEnabled = TodoSections.CanChangeLevel(doc, index, -1),
        };
        outward.Click += (_, _) => this.ApplyHeadingLevel(index, -1);
        items.Add(outward);

        string? own = TodoSections.OwnColor(doc.Header, heading);
        MenuItem color = new() { Header = WorkspaceStrings.Menu_Color };
        foreach (string name in TodoTaskStyle.Colors)
        {
            MenuItem swatch = new()
            {
                Header = ColorName(name),
                Icon = new Ellipse { Width = 12, Height = 12, Fill = TodoRowViewModel.BrushOf(name) },
                ToggleType = MenuItemToggleType.Radio,
                IsChecked = name == own,
            };
            swatch.Click += (_, _) => this.ApplySectionColor(index, name);
            color.Items.Add(swatch);
        }

        color.Items.Add(new Separator());
        MenuItem none = new() { Header = ViewStrings.Color_None, ToggleType = MenuItemToggleType.Radio, IsChecked = own == null };
        none.Click += (_, _) => this.ApplySectionColor(index, null);
        color.Items.Add(none);
        items.Add(color);
        items.Add(new Separator());
        return items;
    }

    private void ApplyHeadingLevel(int index, int step)
    {
        if (this.viewModel?.Document is { } doc && TodoSections.ChangeLevel(doc, index, step) is { } lines)
        {
            this.ApplyLines(lines, index, 0);
        }
    }

    // The heading the caret is on, as it was when the caret came to it: leaving it renamed offers to carry its links
    // and colour to the new name (SPEC: an editor may offer to update links when a heading is renamed).
    private (int Line, string Name, int Count)? headingEntered;

    private void NoteHeadingEntered(int index)
    {
        TodoDocument? doc = this.viewModel?.Document;
        this.headingEntered = doc != null && index >= 0 && index < doc.LineInfo.Count && doc.LineInfo[index].Heading is { } heading
            ? (index, heading.Name.Trim(), doc.Lines.Count)
            : null;
    }

    private void OfferHeadingRename(int left)
    {
        if (this.headingEntered is not { } entered || entered.Line != left || this.viewModel?.Document is not { } doc || doc.Lines.Count != entered.Count)
        {
            return;
        }

        (List<string> lines, int links, bool colour) = TodoSections.FollowRename(doc, left, entered.Name);
        if (links == 0 && !colour || doc.LineInfo[left].Heading is not { } heading)
        {
            return;
        }

        string linkText = links > 0 ? Plural.Pick(links, WorkspaceStrings.Rename_Links_One, WorkspaceStrings.Rename_Links_Other) : string.Empty;
        string what = links > 0 && colour ? Fmt(WorkspaceStrings.Rename_Both, linkText, WorkspaceStrings.Rename_Colour) : links > 0 ? linkText : WorkspaceStrings.Rename_Colour;
        string name = heading.Name.Trim();
        this.ShowOffer(Fmt(WorkspaceStrings.Rename_Offer, entered.Name, name, what), WorkspaceStrings.Rename_Update, () =>
        {
            // Applied only to the text it was worked out on: anything typed since, and the offer is stale.
            if (this.viewModel?.Document is { } now && now.Lines.SequenceEqual(doc.Lines))
            {
                this.ApplyLines(lines, this.Editor.TextArea.Caret.Line - 1, this.Editor.TextArea.Caret.Column - 1);
                this.viewModel.Status = Fmt(WorkspaceStrings.Rename_Done, name);
            }
        });
    }

    // The header line can be added above the first line: the caret keeps its line by counting what was added.
    private void ApplySectionColor(int index, string? color)
    {
        if (this.viewModel?.Document is not { } doc || doc.Sections.FirstOrDefault(s => s.Line == index) is not { } heading)
        {
            return;
        }

        List<string> lines = TodoSections.SetColor(doc, heading, color);
        int caret = this.Editor.TextArea.Caret.Line - 1 + (lines.Count - doc.Lines.Count);
        this.ApplyLines(lines, System.Math.Max(0, caret), this.Editor.TextArea.Caret.Column - 1);
    }

    // Right-click on a section in the side panel: its heading's actions.
    private void OnSectionContext(object? sender, ContextRequestedEventArgs e)
    {
        if ((e.Source as Control)?.DataContext is not TodoSectionItem item || this.viewModel is not { } vm)
        {
            return;
        }

        int line = vm.CurrentLineOf(item);
        List<Control> items = this.HeadingItems(vm.Document, line);
        if (items.Count == 0)
        {
            return;
        }

        MenuFlyout menu = new();
        foreach (Control control in items.Take(items.Count - 1))
        {
            menu.Items.Add(control);
        }

        menu.ShowAt((Control)e.Source!, showAtPointer: true);
        e.Handled = true;
    }
}
