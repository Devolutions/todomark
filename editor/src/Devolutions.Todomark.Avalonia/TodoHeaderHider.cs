namespace Devolutions.Todomark.Views;

using System;
using global::Avalonia.Controls;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;

// Hides the settings header (the --- block at the top) in the editor: the lines stay in the file and are edited from
// the Settings window, so the list starts with tasks. Raw mode removes this generator and shows them.
public sealed class TodoHeaderHider(Func<TodoDocument> document, Func<bool> isRaw) : VisualLineElementGenerator
{
    private readonly System.Collections.Generic.List<CollapsedLineSection> collapsed = [];

    // The hidden range: from the opening --- to the start of the first line after the closing ---.
    public static (int Start, int End)? Range(TextDocument text, TodoDocument doc)
    {
        TodoHeader header = doc.Header;

        // Header.End is the index of the first line after the closing ---.
        if (header.Start < 0 || header.End <= header.Start + 1 || header.End > text.LineCount)
        {
            return null;
        }

        // The parse can lag a keystroke behind the editor: only hide what still looks like the header.
        DocumentLine open = text.GetLineByNumber(header.Start + 1);
        DocumentLine close = text.GetLineByNumber(header.End);
        if (text.GetText(open).Trim() != "---" || text.GetText(close).Trim() != "---")
        {
            return null;
        }

        return (open.Offset, close.NextLine?.Offset ?? close.EndOffset);
    }

    public override int GetFirstInterestedOffset(int startOffset)
    {
        if (!isRaw() && Range(this.CurrentContext.Document, document()) is { } r)
        {
            return r.Start >= startOffset ? r.Start : -1;
        }

        // Uncollapsing redraws, which AvaloniaEdit refuses while it is building this very line: do it right after.
        if (this.collapsed.Count > 0)
        {
            global::Avalonia.Threading.Dispatcher.UIThread.Post(this.Release);
        }

        return -1;
    }

    public override VisualLineElement? ConstructElement(int offset)
    {
        TextDocument text = this.CurrentContext.Document;
        if (isRaw() || Range(text, document()) is not { } r || r.Start != offset)
        {
            return null;
        }

        // Every line the element swallows after the first must be collapsed, as AvaloniaEdit's folding does.
        DocumentLine first = text.GetLineByOffset(r.Start);
        DocumentLine last = text.GetLineByOffset(r.End);
        if (last.LineNumber > first.LineNumber && first.NextLine is { } from
            && !this.collapsed.Exists(c => c.IsCollapsed && c.Start == from && c.End == last))
        {
            this.Release();
            this.collapsed.Add(this.CurrentContext.TextView.CollapseLines(from, last));
        }

        return new InlineObjectElement(r.End - r.Start, new Border { Width = 0, Height = 0 });
    }

    // True when an edit at this offset touches the hidden lines (they all start at the top of the file).
    public bool Covers(int offset) => this.collapsed.Exists(c => c.IsCollapsed && c.End != null && offset <= c.End.EndOffset + c.End.DelimiterLength);

    // Shows the lines again, for Raw mode or when the header is gone.
    public void Release()
    {
        foreach (CollapsedLineSection section in this.collapsed)
        {
            section.Uncollapse();
        }

        this.collapsed.Clear();
    }
}
