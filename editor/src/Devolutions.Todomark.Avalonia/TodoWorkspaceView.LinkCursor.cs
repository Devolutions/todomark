namespace Devolutions.Todomark.Views;

using System.Linq;
using global::Avalonia;
using global::Avalonia.Input;
using global::Avalonia.Interactivity;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;

// Holding Ctrl (Cmd on macOS) over a link, a link chip or a [[sheet]] shows the hand: the sign that a click follows it,
// as in VS Code. Moving the pointer with the key held, pressing it or letting go all update the cursor.
public partial class TodoWorkspaceView
{
    private Point? pointerInEditor;

    private Cursor? textCursor;

    private bool linkCursorShown;

    private static readonly Cursor HandCursor = new(StandardCursorType.Hand);

    private void InitializeLinkCursor()
    {
        TextView view = this.Editor.TextArea.TextView;
        this.textCursor = view.Cursor;
        // On the text area, bubbling, so it runs after AvaloniaEdit's own mouse handlers, which set the cursor on each move.
        this.Editor.TextArea.AddHandler(PointerMovedEvent, (_, e) =>
        {
            this.pointerInEditor = e.GetPosition(this.Editor);
            this.UpdateLinkCursor(e.KeyModifiers.HasFlag(TodoKeys.Command));
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        view.PointerExited += (_, _) =>
        {
            this.pointerInEditor = null;
            this.UpdateLinkCursor(false);
        };
        // Pressing the key itself may not list it in the modifiers yet, and letting it go may still list it.
        this.AddHandler(KeyDownEvent, (_, e) => this.UpdateLinkCursor(IsCommandKey(e.Key) || e.KeyModifiers.HasFlag(TodoKeys.Command)), RoutingStrategies.Tunnel, handledEventsToo: true);
        this.AddHandler(KeyUpEvent, (_, e) => this.UpdateLinkCursor(!IsCommandKey(e.Key) && e.KeyModifiers.HasFlag(TodoKeys.Command)), RoutingStrategies.Tunnel, handledEventsToo: true);
        this.LostFocus += (_, _) => this.UpdateLinkCursor(false);
    }

    private void UpdateLinkCursor(bool command)
    {
        // A drag shows its own cursor until it ends.
        if (this.dragging)
        {
            return;
        }

        // Set again whenever it is not the hand, since the editor may have put its own back; restored only when it was ours.
        TextView view = this.Editor.TextArea.TextView;
        bool overLink = command && this.pointerInEditor is { } point && this.IsLinkAt(point);
        if (overLink)
        {
            if (!ReferenceEquals(view.Cursor, HandCursor))
            {
                view.Cursor = HandCursor;
            }

            this.linkCursorShown = true;
        }
        else if (this.linkCursorShown)
        {
            view.Cursor = this.textCursor;
            this.linkCursorShown = false;
        }
    }

    private static bool IsCommandKey(Key key) => TodoKeys.Command == KeyModifiers.Meta
        ? key is Key.LWin or Key.RWin
        : key is Key.LeftCtrl or Key.RightCtrl;

    private bool IsLinkAt(Point point)
    {
        if (this.viewModel == null || this.Editor.GetPositionFromPoint(point) is not { } position)
        {
            return false;
        }

        TodoDocument doc = this.viewModel.Document;
        int index = position.Line - 1;
        int column = position.Column - 1;
        return index < doc.Lines.Count && this.LinksOn(doc, index).Any(l => l.Marker != null && column >= l.Start && column <= l.End);
    }
}
