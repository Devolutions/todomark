namespace Devolutions.Todomark.Views;

using System.Linq;
using AvaloniaEdit.Folding;

// Folding a section in the list: a click on a heading's # marks hides the lines under it, up to the next heading of the
// same or a higher level, and a second click shows them again (Ctrl+Shift+[ at the caret does the same). Folding is how
// the list looks, never stored in the file.
public partial class TodoWorkspaceView
{
    private FoldingManager? folding;

    private FoldingManager Folding()
    {
        if (this.folding == null)
        {
            this.folding = FoldingManager.Install(this.Editor.TextArea);

            // The heading's own marks are the toggle: no margin of plus and minus boxes.
            foreach (FoldingMargin margin in this.Editor.TextArea.LeftMargins.OfType<FoldingMargin>().ToList())
            {
                this.Editor.TextArea.LeftMargins.Remove(margin);
            }
        }

        return this.folding;
    }

    // The heading of the section around a line: the line itself when it is one.
    private int? HeadingAtOrAbove(int index)
    {
        TodoDocument doc = this.viewModel!.Document;
        for (int i = System.Math.Min(index, doc.LineInfo.Count - 1); i >= 0; i--)
        {
            if (doc.LineInfo[i].Kind == TodoLineKind.Heading)
            {
                return i;
            }
        }

        return null;
    }

    private void ToggleFold(int headingIndex)
    {
        if (this.viewModel == null)
        {
            return;
        }

        this.viewModel.SetText(this.Editor.Text);
        TodoDocument doc = this.viewModel.Document;
        if (headingIndex >= doc.LineInfo.Count || doc.LineInfo[headingIndex] is not { Kind: TodoLineKind.Heading, Heading: { } heading })
        {
            return;
        }

        FoldingManager manager = this.Folding();
        AvaloniaEdit.Document.DocumentLine first = this.Editor.Document.GetLineByNumber(headingIndex + 1);
        if (manager.GetFoldingsAt(first.EndOffset).FirstOrDefault(f => f.StartOffset == first.EndOffset) is { } open)
        {
            manager.RemoveFolding(open);
            this.viewModel.Status = "Showing what is under " + heading.Name;
            return;
        }

        // To the last line before the next heading of the same or a higher level, blank lines at its end left out.
        int end = headingIndex + 1;
        while (end < doc.LineInfo.Count && !(doc.LineInfo[end] is { Kind: TodoLineKind.Heading, Heading: { } next } && next.Level <= heading.Level))
        {
            end++;
        }

        int last = end - 1;
        while (last > headingIndex && doc.Lines[last].Trim().Length == 0)
        {
            last--;
        }

        if (last <= headingIndex)
        {
            this.viewModel.Status = "Nothing under " + heading.Name + " to fold";
            return;
        }

        int hidden = last - headingIndex;
        int foldEnd = this.Editor.Document.GetLineByNumber(last + 1).EndOffset;

        // The caret leaves the lines being hidden for the end of the heading: typing must never go into hidden text.
        if (this.Editor.CaretOffset > first.EndOffset && this.Editor.CaretOffset <= foldEnd)
        {
            this.Editor.TextArea.ClearSelection();
            this.Editor.CaretOffset = first.EndOffset;
        }

        FoldingSection section = manager.CreateFolding(first.EndOffset, foldEnd);
        section.Title = "  ⋯ " + hidden + (hidden == 1 ? " line" : " lines");
        section.IsFolded = true;
        this.viewModel.Status = "Folded " + heading.Name + ": click its # again to show the " + hidden + (hidden == 1 ? " line" : " lines");
    }

    // Before the caret or a selection goes to an offset (a find, a link, "show in the list"): the folds hiding it open.
    private void UnfoldAt(int offset)
    {
        if (this.folding == null)
        {
            return;
        }

        foreach (FoldingSection fold in this.folding.AllFoldings.Where(f => offset > f.StartOffset && offset <= f.EndOffset).ToList())
        {
            this.folding.RemoveFolding(fold);
        }
    }

    // A new text (a file opened or reloaded) starts with every section open; the manager belongs to the old document.
    private void ClearFolds()
    {
        if (this.folding != null)
        {
            FoldingManager.Uninstall(this.folding);
            this.folding = null;
        }
    }
}
