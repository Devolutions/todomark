namespace Devolutions.Todomark.Views;

using System.Collections.Generic;
using System.Linq;
using Devolutions.Todomark.Views.Resources;
using static Devolutions.Todomark.Views.ViewText;
using global::Avalonia.Controls;
using global::Avalonia.Controls.Primitives;
using global::Avalonia.Input;
using global::Avalonia.Layout;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;

// Right-click > Move to section: the task under the pointer, or every task of the selected lines, goes to the top of
// the section picked, with its subtasks and notes. "New section…" adds the section first.
public partial class TodoWorkspaceView
{
    private MenuItem? MoveToSectionItem(TodoDocument doc, int index)
    {
        (int from, int to) = this.MenuLines(index);
        List<TodoTask> picked = TodoEdits.TasksIn(doc, from, to);
        if (picked.Count == 0)
        {
            return null;
        }

        MenuItem move = new() { Header = picked.Count == 1 ? ViewStrings.Move_ToSection : Fmt(ViewStrings.Move_TasksToSection, Plural.Pick(picked.Count, ViewStrings.Tasks_One, ViewStrings.Tasks_Other)) };
        List<TodoOutlineEntry> outline = TodoOutline.Build(doc);
        TodoOutlineEntry? current = outline.LastOrDefault(e => e.Line < picked[0].Line);
        int top = outline.Count == 0 ? 1 : outline.Min(static e => e.Level);
        foreach (TodoOutlineEntry entry in outline)
        {
            string name = entry.Name.Trim();
            MenuItem item = new() { Header = new string(' ', (entry.Level - top) * 3) + name + (entry == current ? "  ·  " + ViewStrings.Move_Here : string.Empty) };
            int line = entry.Line;
            item.Click += (_, _) => this.ApplyMoveToSection(from, to, line, null, name);
            move.Items.Add(item);
        }

        if (outline.Count > 0)
        {
            move.Items.Add(new Separator());
        }

        MenuItem add = new() { Header = ViewStrings.Move_NewSection };
        add.Click += (_, _) => this.ShowNewSectionPrompt(from, to);
        move.Items.Add(add);
        return move;
    }

    // The right-clicked line, or the whole lines of the selection when the click lands inside it.
    private (int From, int To) MenuLines(int index)
    {
        TextArea area = this.Editor.TextArea;
        if (area.Selection.IsEmpty)
        {
            return (index, index + 1);
        }

        ISegment segment = area.Selection.SurroundingSegment;
        TextDocument document = this.Editor.Document;
        DocumentLine first = document.GetLineByOffset(segment.Offset);
        DocumentLine last = document.GetLineByOffset(segment.EndOffset);
        if (segment.EndOffset == last.Offset && last.LineNumber > first.LineNumber)
        {
            last = last.PreviousLine;
        }

        int from = first.LineNumber - 1;
        int to = last.LineNumber;
        return index >= from && index < to ? (from, to) : (index, index + 1);
    }

    private void ApplyMoveToSection(int from, int to, int? sectionLine, string? newSection, string name)
    {
        if (this.viewModel == null)
        {
            return;
        }

        this.viewModel.SetText(this.Editor.Text);
        TodoDocument doc = this.viewModel.Document;
        int count = TodoEdits.TasksIn(doc, from, to).Count;

        // A typed name that already exists goes to that section rather than adding a twin.
        if (newSection != null && TodoOutline.Build(doc).FirstOrDefault(e => string.Equals(e.Name.Trim(), newSection, System.StringComparison.OrdinalIgnoreCase)) is { } existing)
        {
            (sectionLine, newSection) = (existing.Line, null);
        }

        (List<string> lines, int line) = TodoEdits.MoveToSection(doc, from, to, sectionLine, newSection);
        if (lines.SequenceEqual(doc.Lines))
        {
            return;
        }

        this.ApplyLines(lines, line, 4);
        this.Editor.TextArea.Focus();
        this.viewModel.Status = TodoWorkspaceViewModel.Undoable(count == 1 ? Fmt(ViewStrings.Status_Moved_To, name) : Fmt(ViewStrings.Status_Moved_Tasks_To, Plural.Pick(count, ViewStrings.Tasks_One, ViewStrings.Tasks_Other), name));
    }

    private void ShowNewSectionPrompt(int from, int to)
    {
        TextBox box = new() { PlaceholderText = ViewStrings.Move_SectionPlaceholder, Width = 220 };
        TextBlock hint = new() { Text = ViewStrings.Move_NewSectionHint, FontSize = 11, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center };
        Flyout flyout = new() { Placement = PlacementMode.Pointer, Content = new StackPanel { Spacing = 4, Children = { box, hint } } };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                flyout.Hide();
                this.Editor.TextArea.Focus();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                string name = (box.Text ?? string.Empty).Trim().TrimStart('#').Trim();
                if (name.Length == 0)
                {
                    hint.Text = ViewStrings.Bulk_TypeName;
                    return;
                }

                flyout.Hide();
                this.ApplyMoveToSection(from, to, null, name, name);
            }
        };
        flyout.Opened += (_, _) => box.Focus();
        flyout.ShowAt(this.Editor.TextArea.TextView, showAtPointer: true);
    }
}
