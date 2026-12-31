namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using global::Avalonia.VisualTree;
using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Input;
using global::Avalonia.Input.Platform;
using global::Avalonia.Interactivity;
using global::Avalonia.Media;
using global::Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Devolutions.Todomark.Views.Resources;

public partial class TodoWorkspaceView : UserControl
{
    private TodoWorkspaceViewModel? viewModel;

    private bool applying;

    private int caretLine = 1;

    public TodoWorkspaceView()
    {
        this.InitializeComponent();
        this.InitTaskPanel();
        this.InitCardClicks();
        this.NavList.ContainerPrepared += static (_, e) =>
        {
            // Separator rows stay thin and out of keyboard navigation.
            if (e.Container is ListBoxItem { DataContext: TodoNavItem { IsSeparator: true } } item)
            {
                item.Padding = new Thickness(10, 4);
                item.MinHeight = 0;
                item.Focusable = false;
            }
        };
        TextEditor editor = this.Editor;
        editor.Options.EnableHyperlinks = false;
        editor.Options.EnableEmailHyperlinks = false;
        editor.Options.IndentationSize = 4;
        editor.Options.ConvertTabsToSpaces = true;
        editor.TextChanged += this.OnEditorTextChanged;
        editor.Document.Changing += this.OnDocumentChanging;
        editor.DocumentChanged += (_, _) => editor.Document.Changing += this.OnDocumentChanging;
        editor.TextArea.AddHandler(KeyDownEvent, this.RefuseKeysWhenHidden, RoutingStrategies.Tunnel);
        editor.TextArea.AddHandler(TextInputEvent, this.RefuseKeysWhenHidden, RoutingStrategies.Tunnel);
        editor.TextArea.AddHandler(KeyDownEvent, this.OnEditorKeyDown, RoutingStrategies.Tunnel);
        // On the text area rather than its text view: a press it handles (a box, a heading's marks) then never reaches the
        // text view, where it would focus the text, which on a phone brings up the soft keyboard.
        editor.TextArea.AddHandler(PointerPressedEvent, this.OnEditorPointerPressed, RoutingStrategies.Tunnel);
        editor.TextArea.Caret.PositionChanged += this.OnCaretPositionChanged;
        editor.TextArea.Caret.PositionChanged += (_, _) =>
        {
            this.MarkCurrentSection();
            this.UpdateQuickAddLine();
        };
        // After the layout pass, not inside it: VisualLinesChanged fires while the editor is being measured.
        editor.TextArea.TextView.VisualLinesChanged += (_, _) => Dispatcher.UIThread.Post(this.UpdateQuickAddLine, DispatcherPriority.Background);
        editor.TextArea.GotFocus += (_, _) =>
        {
            this.RedrawCaretLine();
            Dispatcher.UIThread.Post(this.KeepFocusOutOfHiddenEditor, DispatcherPriority.Background);
        };
        editor.TextArea.LostFocus += (_, _) => this.RedrawCaretLine();        this.AddHandler(KeyDownEvent, this.OnKeyDown, RoutingStrategies.Tunnel);
        this.InitializeAssist();
        this.InitializeBoardDrag();
        this.InitializeLinkCursor();

        // The caret as tall as the text, not the row: AvaloniaEdit's own caret is hidden and this one drawn instead.
        this.Editor.TextArea.Caret.CaretBrush = Brushes.Transparent;
        this.Editor.TextArea.TextView.BackgroundRenderers.Add(new TodoCaretRenderer(this.Editor.TextArea, TimeSpan.FromMilliseconds(530)));
        this.foundLine = new TodoFoundLineRenderer(this.Editor.TextArea, () => this.FindBrush("accent-brand-100"));
        this.Editor.TextArea.TextView.BackgroundRenderers.Add(this.foundLine);
        this.InitializeSectionDrag();
        // Tunnel: the list item takes Enter before it bubbles.
        this.SectionList.AddHandler(KeyDownEvent, this.OnSectionKeyDown, RoutingStrategies.Tunnel);
        this.SyntaxList.ItemsSource = SyntaxGuide;
        this.ShortcutsButton.Flyout = new Flyout { Placement = PlacementMode.TopEdgeAlignedRight, Content = BuildShortcutSheet() };
    }

    private static readonly (string Keys, string Action)[] Shortcuts =
    [
        (WorkspaceStrings.Shortcut_Search_Keys, WorkspaceStrings.Shortcut_Search),
        (WorkspaceStrings.Shortcut_NewTask_Keys, WorkspaceStrings.Shortcut_NewTask),
        (WorkspaceStrings.Shortcut_SplitLine_Keys, WorkspaceStrings.Shortcut_SplitLine),
        (WorkspaceStrings.Shortcut_ToggleDone_Keys, WorkspaceStrings.Shortcut_ToggleDone),
        (WorkspaceStrings.Shortcut_SetStatus_Keys, WorkspaceStrings.Shortcut_SetStatus),
        (WorkspaceStrings.Shortcut_SetPriority_Keys, WorkspaceStrings.Shortcut_SetPriority),
        (WorkspaceStrings.Shortcut_SelectMany_Keys, WorkspaceStrings.Shortcut_SelectMany),
        ("F6", WorkspaceStrings.Shortcut_SelectionBar),
        (WorkspaceStrings.Shortcut_GoSection_Keys, WorkspaceStrings.Shortcut_GoSection),
        (WorkspaceStrings.Shortcut_Fold_Keys, WorkspaceStrings.Shortcut_Fold),
        (WorkspaceStrings.Shortcut_Replace_Keys, WorkspaceStrings.Shortcut_Replace),
        (WorkspaceStrings.Shortcut_HideClosed_Keys, WorkspaceStrings.Shortcut_HideClosed),
        ("Alt+Z", WorkspaceStrings.Shortcut_WordWrap),
        (WorkspaceStrings.Shortcut_ClickBox_Keys, WorkspaceStrings.Shortcut_ClickBox),
        (WorkspaceStrings.Shortcut_StatusMenu_Keys, WorkspaceStrings.Shortcut_StatusMenu),
        (WorkspaceStrings.Shortcut_Today_Keys, WorkspaceStrings.Shortcut_Today),
        (WorkspaceStrings.Shortcut_Indent_Keys, WorkspaceStrings.Shortcut_Indent),
        ("Alt+↑ ↓", WorkspaceStrings.Shortcut_MoveTask),
        (WorkspaceStrings.Shortcut_Duplicate_Keys, WorkspaceStrings.Shortcut_Duplicate),
        (WorkspaceStrings.Shortcut_Undo_Keys, WorkspaceStrings.Shortcut_Undo),
        (WorkspaceStrings.Shortcut_QuickAdd_Keys, WorkspaceStrings.Shortcut_QuickAdd),
        (WorkspaceStrings.Shortcut_SearchSheet_Keys, WorkspaceStrings.Shortcut_SearchSheet),
        ("Alt+1…9", WorkspaceStrings.Shortcut_OpenView),
        (WorkspaceStrings.Shortcut_BackToList_Keys, WorkspaceStrings.Shortcut_BackToList),
        (WorkspaceStrings.Shortcut_CloseView_Keys, WorkspaceStrings.Shortcut_CloseView),
        ("↑ ↓ ← →", WorkspaceStrings.Shortcut_Arrows),
        (WorkspaceStrings.Shortcut_BoardMove_Keys, WorkspaceStrings.Shortcut_BoardMove),
        ("1…6, 0", WorkspaceStrings.Shortcut_BoardColor),
        ("D, P", WorkspaceStrings.Shortcut_BoardDates),
        (WorkspaceStrings.Shortcut_BoardDone_Keys, WorkspaceStrings.Shortcut_BoardDone),
        ("N, T", WorkspaceStrings.Shortcut_BoardNew),
        (WorkspaceStrings.Shortcut_BoardSelect_Keys, WorkspaceStrings.Shortcut_BoardSelect),
        ("F2", WorkspaceStrings.Shortcut_EditRow),
        (WorkspaceStrings.Shortcut_ViewsPanel_Keys, WorkspaceStrings.Shortcut_ViewsPanel),
        (WorkspaceStrings.Shortcut_AppSettings_Keys, WorkspaceStrings.Shortcut_AppSettings),
        (WorkspaceStrings.Shortcut_ListSettings_Keys, WorkspaceStrings.Shortcut_ListSettings),
        (WorkspaceStrings.Shortcut_RawText_Keys, WorkspaceStrings.Shortcut_RawText),
        (WorkspaceStrings.Shortcut_NextSheet_Keys, WorkspaceStrings.Shortcut_NextSheet),
        ("F1", WorkspaceStrings.Shortcut_Guide),
        (WorkspaceStrings.Shortcut_ThisList_Keys, WorkspaceStrings.Shortcut_ThisList),
    ];

    private static readonly TodoGuideLine[] SyntaxGuide =
    [
        new("[ ] [x]", WorkspaceStrings.Syntax_Boxes),
        new("-> friday", WorkspaceStrings.Syntax_Due),
        new("<- mon", WorkspaceStrings.Syntax_Start),
        new("!  !!  !!!", WorkspaceStrings.Syntax_Priority),
        new("~30m  ~2h", WorkspaceStrings.Syntax_Estimate),
        new("@@ops", WorkspaceStrings.Syntax_Category),
        new("#ana", WorkspaceStrings.Syntax_Person),
        new("@tag  @tag=v", WorkspaceStrings.Syntax_Tag),
        new("@every=monday", WorkspaceStrings.Syntax_Every),
        new("@remind=9:00", WorkspaceStrings.Syntax_Remind),
        new("^id  << ^id", WorkspaceStrings.Syntax_Id),
        new("[[work#Heading]]", WorkspaceStrings.Syntax_Link),
        new("key:: value", WorkspaceStrings.Syntax_Property),
        new("# Heading", WorkspaceStrings.Syntax_Section),
    ];

    private static Control BuildShortcutSheet()
    {
        // The flyout is only so wide: the actions wrap in the second column, and the right margin keeps them clear of the
        // scroll bar that a short window shows.
        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(4, 4, 18, 4) };
        for (int i = 0; i < Shortcuts.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            TextBlock keys = new() { Text = Shortcuts[i].Keys, FontWeight = global::Avalonia.Media.FontWeight.Bold, Margin = new Thickness(0, 2, 16, 2) };
            TextBlock action = new() { Text = Shortcuts[i].Action, Margin = new Thickness(0, 2), TextWrapping = global::Avalonia.Media.TextWrapping.Wrap };
            Grid.SetRow(keys, i);
            Grid.SetRow(action, i);
            Grid.SetColumn(action, 1);
            grid.Children.Add(keys);
            grid.Children.Add(action);
        }

        return grid;
    }

    private TodoHeaderHider? headerHider;

    private TodoClosedHider? closedHider;

    private TodoColorizer? colorizer;

    private TodoConflictStriker? striker;

    private TodoPreviewGenerator? preview;

    // The add box names the section you're looking at: the caret's when it is on screen, otherwise the one at the top of
    // the visible area. Scrolling or ticking boxes leaves the caret behind, often on the first line (the inbox).
    private void UpdateQuickAddLine()
    {
        if (this.viewModel == null)
        {
            return;
        }

        int caret = this.Editor.TextArea.Caret.Line;
        AvaloniaEdit.Rendering.TextView view = this.Editor.TextArea.TextView;
        if (view.VisualLinesValid && view.VisualLines.Count > 0)
        {
            // As in GoToSection: in AvaloniaEdit 12 the editor's ScrollViewer holds the scroll position.
            ScrollViewer? scroller = view.FindAncestorOfType<ScrollViewer>();
            double top = scroller?.Offset.Y ?? view.ScrollOffset.Y;
            double bottom = top + (scroller?.Viewport.Height ?? view.Bounds.Height);
            AvaloniaEdit.Rendering.VisualLine? first = view.VisualLines.FirstOrDefault(l => l.VisualTop + (l.Height / 2) >= top) ?? view.VisualLines[0];
            AvaloniaEdit.Rendering.VisualLine? last = view.VisualLines.LastOrDefault(l => l.VisualTop + (l.Height / 2) <= bottom) ?? view.VisualLines[^1];
            if (caret < first.FirstDocumentLine.LineNumber || caret > last.LastDocumentLine.LineNumber)
            {
                caret = first.FirstDocumentLine.LineNumber;
            }
        }

        this.viewModel.QuickAddCaretLine = caret - 1;
    }

    private void RedrawCaretLine()
    {
        TextDocument document = this.Editor.Document;
        if (this.preview != null && this.caretLine >= 1 && this.caretLine <= document.LineCount)
        {
            this.Editor.TextArea.TextView.Redraw(document.GetLineByNumber(this.caretLine));
        }
    }

    private readonly Dictionary<string, IBrush> tokenBrushes = [];

    private IBrush TokenBrush(string key)
    {
        if (!this.tokenBrushes.TryGetValue(key, out IBrush? brush))
        {
            brush = key.StartsWith('#') && Color.TryParse(key, out Color picked)
                ? new SolidColorBrush(picked)
                : this.TryFindResource(key, this.ActualThemeVariant, out object? value) && value is Color color
                ? new SolidColorBrush(color)
                : Brushes.Gray;
            this.tokenBrushes[key] = brush;
        }

        return brush;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ThemeVariantScope.ActualThemeVariantProperty)
        {
            this.tokenBrushes.Clear();
            this.Editor?.TextArea.TextView.Redraw();
        }
        else if (change.Property == IsCompactProperty)
        {
            this.ApplyCompact();
        }
        else if (change.Property == IsNotesProperty)
        {
            this.ApplyNotes();
        }
    }

    // Hides the settings header so the list starts with tasks; Raw shows the file as saved.
    private void UpdatePresentation()
    {
        if (this.viewModel == null)
        {
            return;
        }

        TextView textView = this.Editor.TextArea.TextView;
        bool raw = this.viewModel.ShowRaw;
        if (raw && this.striker == null)
        {
            TodoWorkspaceViewModel source = this.viewModel;
            this.striker = new TodoConflictStriker(() => source.Document);
            textView.LineTransformers.Add(this.striker);
            textView.Redraw();
        }
        else if (!raw && this.striker != null)
        {
            textView.LineTransformers.Remove(this.striker);
            this.striker = null;
        }

        if (raw && this.colorizer != null)
        {
            textView.LineTransformers.Remove(this.colorizer);
            this.colorizer = null;
            if (this.preview != null)
            {
                textView.ElementGenerators.Remove(this.preview);
                this.preview = null;
            }

            if (this.headerHider != null)
            {
                this.headerHider.Release();
                textView.ElementGenerators.Remove(this.headerHider);
                this.headerHider = null;
            }

            if (this.closedHider != null)
            {
                this.closedHider.Release();
                textView.ElementGenerators.Remove(this.closedHider);
                this.closedHider = null;
            }

            textView.Redraw();
        }
        else if (!raw && this.colorizer == null)
        {
            TodoWorkspaceViewModel vm = this.viewModel;
            this.colorizer = new TodoColorizer(() => vm.Document, () => vm.Now, this.TokenBrush) { PlainTitles = this.IsNotes };
            textView.LineTransformers.Add(this.colorizer);
            if (this.preview != null)
            {
                textView.ElementGenerators.Remove(this.preview);
            }

            this.preview = new TodoPreviewGenerator(() => vm.Document, () => this.Editor.TextArea.IsKeyboardFocusWithin ? this.caretLine : -1, this.TokenBrush, () => vm.Now, () => this.Editor.FontSize)
            {
                IsBroken = link => link.File == null ? TodoLinks.FindLine(vm.Document, link) < 0 : TodoLinks.ResolveFile(link.File, vm.FilePath) == null,
                ImagePath = this.ImageFile,
                FilterBy = this.PillFilter(),
                PlainTitles = this.IsNotes,
                HangingBoxes = this.IsNotes,
            };
            textView.ElementGenerators.Add(this.preview);
            if (this.headerHider != null)
            {
                this.headerHider.Release();
                textView.ElementGenerators.Remove(this.headerHider);
            }

            if (this.closedHider != null)
            {
                this.closedHider.Release();
                textView.ElementGenerators.Remove(this.closedHider);
            }

            this.headerHider = new TodoHeaderHider(() => vm.Document, () => vm.ShowRaw);
            textView.ElementGenerators.Insert(0, this.headerHider);
            this.closedHider = new TodoClosedHider(() => vm.Document, () => vm.HideClosed && !vm.ShowRaw, this.FindBrush, () => this.SetHideClosed(false));
            textView.ElementGenerators.Insert(1, this.closedHider);
            this.closedHider.Refresh();
            textView.Redraw();
        }
        else if (this.closedHider?.Refresh() == true)
        {
            textView.Redraw();
        }

        this.KeepCaretOutOfHeader();
    }

    // Ctrl+Shift+H, the View menu or a click on a folded run: the closed tasks of the list, hidden or shown, for as long
    // as the sheet is open.
    public void SetHideClosed(bool hide)
    {
        if (this.viewModel == null)
        {
            return;
        }

        this.viewModel.HideClosed = hide;
        this.viewModel.Status = hide ? WorkspaceStrings.Status_ClosedHidden : WorkspaceStrings.Status_ClosedShown;
    }

    // Typing inside the hidden header would change settings unseen, so the caret stays below it.
    private void KeepCaretOutOfHeader()
    {
        if (this.viewModel == null || this.headerHider == null)
        {
            return;
        }

        if (TodoHeaderHider.Range(this.Editor.Document, this.viewModel.Document) is { } range && this.Editor.CaretOffset < range.End)
        {
            this.Editor.CaretOffset = range.End;
        }
    }

    private void OnExplainHeader(object? sender, RoutedEventArgs e)
    {
        if (this.viewModel != null)
        {
            this.viewModel.ShowGuide = true;
        }
    }

    private void OnCloseGuide(object? sender, RoutedEventArgs e)
    {
        if (this.viewModel != null)
        {
            this.viewModel.ShowGuide = false;
        }
    }

    // The settings live in the file's header; they are edited in their own window, not among the tasks.
    private async void OnEditHeader(object? sender, RoutedEventArgs e)
    {
        if (this.viewModel == null || TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }

        this.viewModel.SetText(this.Editor.Text);
        TodoDocument doc = this.viewModel.Document;
        TodoHeader header = doc.Header;
        bool hasHeader = header.Start >= 0 && header.End > header.Start;
        List<string> inner = hasHeader ? doc.Lines.Skip(header.Start + 1).Take(header.End - header.Start - 2).ToList() : [];

        string? edited = await new TodoSettingsWindow(inner, this.viewModel.FilePath).ShowDialog<string?>(owner);
        if (edited != null)
        {
            this.ReplaceHeader(edited);
        }
    }

    // One header setting, from outside the settings window (the tab menu's "Encrypt when synced"); null removes it.
    public void SetHeaderSetting(string name, string? value)
    {
        if (this.viewModel == null)
        {
            return;
        }

        this.viewModel.SetText(this.Editor.Text);
        TodoHeader header = this.viewModel.Document.Header;
        List<string> inner = header.Start >= 0 && header.End > header.Start ? this.viewModel.Document.Lines.Skip(header.Start + 1).Take(header.End - header.Start - 2).ToList() : [];
        this.ReplaceHeader(string.Join("\n", TodoHeaderLines.Set(inner, name, value)));
    }

    private void ReplaceHeader(string edited)
    {
        if (this.viewModel == null)
        {
            return;
        }

        this.viewModel.SetText(this.Editor.Text);
        TodoDocument doc = this.viewModel.Document;
        TodoHeader header = doc.Header;
        bool hasHeader = header.Start >= 0 && header.End > header.Start;
        List<string> body = hasHeader ? doc.Lines.Skip(header.End).ToList() : [.. doc.Lines];
        List<string> settings = edited.Replace("\r\n", "\n").Split('\n').Select(static l => l.TrimEnd()).ToList();
        while (settings.Count > 0 && settings[^1].Length == 0)
        {
            settings.RemoveAt(settings.Count - 1);
        }

        List<string> lines = settings.Count == 0 ? body : ["---", .. settings, "---", .. body];
        this.ApplyLines(lines, Math.Min(lines.Count - 1, settings.Count == 0 ? 0 : settings.Count + 2), 0);
        this.viewModel.Status = WorkspaceStrings.Message_SettingsSaved;
    }

    private void ShowGuideIfHidden()
    {
        if (this.viewModel != null && !this.viewModel.ShowGuide)
        {
            this.viewModel.ShowGuide = true;
        }
    }

    private void UpdateContextHint()
    {
        if (this.viewModel == null)
        {
            return;
        }

        if (!this.viewModel.IsListView)
        {
            this.viewModel.ContextHint = this.viewModel.IsBoardView ? WorkspaceStrings.Hint_Board : WorkspaceStrings.Hint_NotList;
            this.viewModel.CaretPlace = string.Empty;
            this.viewModel.SelectionText = string.Empty;
            return;
        }

        (int index, string _, TodoLineInfo info) = this.CurrentLine();
        this.UpdateCaretPlace(index);
        TodoHeader header = this.viewModel.Document.Header;
        this.viewModel.ContextHint = index >= header.Start && index < header.End && header.Start >= 0
            ? WorkspaceStrings.Hint_Header
            : info.Kind switch
            {
                TodoLineKind.Task => WorkspaceStrings.Hint_Task,
                TodoLineKind.Heading or TodoLineKind.Title => WorkspaceStrings.Hint_Section,
                TodoLineKind.Blank => WorkspaceStrings.Hint_Blank,
                _ => WorkspaceStrings.Hint_Note,
            };
    }

    public TextEditor TextEditor => this.Editor;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (this.viewModel != null)
        {
            this.viewModel.LinesEdited -= this.OnLinesEdited;
            this.viewModel.RevealLineRequested -= this.OnRevealLine;
            this.viewModel.PropertyChanged -= this.OnViewModelPropertyChanged;
            this.viewModel.SectionsChanged -= this.OnSectionsChanged;
            this.viewModel.PropertyChanged -= this.OnStatusChanged;
            this.viewModel.PropertyChanged -= this.OnTaskPanelViewModelChanged;
            this.viewModel.PropertyChanged -= this.OnCompactViewModelChanged;
        }

        this.HideToast();

        this.viewModel = this.DataContext as TodoWorkspaceViewModel;
        if (this.viewModel == null)
        {
            return;
        }

        this.viewModel.LinesEdited += this.OnLinesEdited;
        this.viewModel.RevealLineRequested += this.OnRevealLine;
        this.viewModel.PropertyChanged += this.OnViewModelPropertyChanged;
        this.viewModel.SectionsChanged += this.OnSectionsChanged;
        this.viewModel.PropertyChanged += this.OnStatusChanged;
        this.UpdateStatusParts();
        this.viewModel.PropertyChanged += this.OnTaskPanelViewModelChanged;
        this.viewModel.PropertyChanged += this.OnCompactViewModelChanged;
        this.viewModel.Touch = this.IsCompact;
        if (this.IsCompact)
        {
            this.viewModel.ShowSidePanel = false;
        }

        this.LoadText(this.viewModel.Text);
        this.QueueTaskPanel();
        this.SyncNavSelection();
    }

    // Replaces the whole document, e.g. when a file is opened or changed on disk. Clears undo.
    public void LoadText(string text)
    {
        text = TodoLineEndings.Normalize(text);
        this.viewModel?.TakeEndingOf(text);
        int caret = this.Editor.CaretOffset;
        this.ClearFolds();
        this.applying = true;
        this.Editor.Document = new TextDocument(text);
        this.Editor.CaretOffset = Math.Min(caret, text.Length);
        this.applying = false;
        this.Editor.TextArea.TextView.LineTransformers.Clear();
        this.colorizer = null;
        this.striker = null;
        if (this.viewModel != null)
        {
            this.viewModel.SetText(text);
            this.UpdatePresentation();
            this.UpdateContextHint();

            // A heading the caret already sits on can be renamed straight away: its name is noted now.
            this.NoteHeadingEntered(this.Editor.TextArea.Caret.Line - 1);
        }
    }

    // On the board or a task view the keys go to its rows instead: the editor is hidden there.
    public void FocusEditor()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (this.viewModel is { IsListView: false })
            {
                this.FocusFirstRow();
            }
            else
            {
                this.RefocusEditor();
            }
        }, DispatcherPriority.Input);
    }

    private void OnOpenArchive(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => this.viewModel?.OpenArchive();

    private void OnEditorTextChanged(object? sender, EventArgs e)
    {
        if (this.applying || this.viewModel == null)
        {
            return;
        }

        // Parsed before the next frame is drawn: a frame ahead of the parse loses the line's colours and box, a flicker.
        // A parse takes well under a millisecond; only a very large file still batches a burst of keys into one.
        if (this.Editor.Document.TextLength < 500_000)
        {
            this.ParseAfterTyping();
            return;
        }

        if (!this.parsePending)
        {
            this.parsePending = true;
            Dispatcher.UIThread.Post(this.ParseAfterTyping, DispatcherPriority.Input);
        }
    }

    // Replacing or deleting the hidden header would leave AvaloniaEdit collapsing lines that are gone, and the lines then
    // draw over each other; uncollapsing first is safe, and the next render hides whatever header is left.
    private void OnDocumentChanging(object? sender, DocumentChangeEventArgs e)
    {
        if (this.headerHider != null && this.headerHider.Covers(e.Offset))
        {
            this.headerHider.Release();
        }

        // Typing on a folded run would change tasks no one sees: they show first.
        if (this.closedHider != null && this.viewModel is { HideClosed: true } && this.closedHider.Covers(this.Editor.Document, e.Offset, e.RemovalLength))
        {
            this.closedHider.Release();
            Dispatcher.UIThread.Post(() => this.SetHideClosed(false));
        }
    }

    private bool parsePending;

    private void ParseAfterTyping()
    {
        this.parsePending = false;
        if (this.viewModel != null)
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            string text = this.Editor.Text;
            long copied = System.Diagnostics.Stopwatch.GetTimestamp();
            this.viewModel.SetText(text);
            long parsed = System.Diagnostics.Stopwatch.GetTimestamp();
            this.UpdatePresentation();

            // A second due date typed on this line: the bar says it is ignored without waiting for the caret to move.
            this.UpdateCaretPlace(this.Editor.TextArea.Caret.Line - 1);
            if (this.preview is { } headings)
            {
                List<int> redraw = headings.HeadingsToRedraw(this.viewModel.Document);
                if (headings.LevelsChanged)
                {
                    // A heading moved a level: its tasks move in or out with it.
                    redraw = [];
                    this.Editor.TextArea.TextView.Redraw();
                }

                foreach (int line in redraw)
                {
                    if (line < this.Editor.Document.LineCount)
                    {
                        this.Editor.TextArea.TextView.Redraw(this.Editor.Document.GetLineByNumber(line + 1));
                    }
                }
            }

            if (this.preview is { SkippedStaleLine: true } || this.colorizer is { SkippedStaleLine: true })
            {
                this.preview?.SkippedStaleLine = false;
                this.colorizer?.SkippedStaleLine = false;
                TodoPerfLog.Note("full-redraw\tafter stale line");
                this.Editor.TextArea.TextView.Redraw();
            }

            TodoPerfLog.Write("keystroke", ("copy", start, copied), ("parse+nav", copied, parsed), ("presentation", parsed, System.Diagnostics.Stopwatch.GetTimestamp()));
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TodoWorkspaceViewModel.HideClosed))
        {
            if (this.closedHider?.Refresh() == true)
            {
                this.Editor.TextArea.TextView.Redraw();
            }
        }
        else if (e.PropertyName == nameof(TodoWorkspaceViewModel.SearchText) && this.viewModel?.IsBoardView == true)
        {
            this.panelBoardLine = -1;
            this.ClearBoardSelection();
        }
        else if (e.PropertyName == nameof(TodoWorkspaceViewModel.CurrentView) || e.PropertyName == nameof(TodoWorkspaceViewModel.ViewTitle))
        {
            this.SyncNavSelection();
            this.UpdateContextHint();
            this.KeepListScroll();
            this.MarkCurrentSection();

            // The find bar searches the list's text: off the list it would edit what is hidden.
            if (this.viewModel?.IsListView != true)
            {
                this.HideFindReplace();

                // The selection's toolbar belongs to the list's text too.
                this.HideSelectionBar();
            }

            Dispatcher.UIThread.Post(this.KeepFocusOutOfHiddenEditor, DispatcherPriority.Background);
        }
        else if (e.PropertyName == nameof(TodoWorkspaceViewModel.ShowRaw))
        {
            this.UpdatePresentation();
        }
    }

    private bool listWasShown = true;
    private double listScrollTop;

    // The line at the top of the list when it was left (listScrollTop keeps the pixels, for when that line is gone).
    private TextAnchor? listTopAnchor;
    private AvaloniaEdit.Document.TextDocument? listTopDocument;
    private string? listTopText;
    private int listTopLine;
    private double listTopInto;

    // The list is the text editor, hidden while another view shows: its scroll is kept when leaving and put back on return,
    // so edits made elsewhere (a card, a tick) do not leave it somewhere the user never scrolled to.
    private void KeepListScroll()
    {
        bool shown = this.viewModel?.IsListView == true;
        if (shown == this.listWasShown)
        {
            return;
        }

        this.listWasShown = shown;
        ScrollViewer? scroller = this.Editor.TextArea.TextView.FindAncestorOfType<ScrollViewer>();
        if (scroller == null)
        {
            return;
        }

        AvaloniaEdit.Rendering.TextView view = this.Editor.TextArea.TextView;
        if (!shown)
        {
            // Kept as the line at the top and how far into it, not as pixels: while hidden the list can be measured at
            // another width (wrapped lines change height) and the board can add or move lines above it. The anchor
            // follows those edits; the line's text and number find it again when an edit replaced it (a card moved
            // across it is written back as one block) or the sheet was reloaded from disk.
            this.listScrollTop = scroller.Offset.Y;
            this.listTopAnchor = null;
            this.listTopText = null;
            if (view.GetVisualLineFromVisualTop(scroller.Offset.Y) is { } top)
            {
                AvaloniaEdit.Document.DocumentLine line = top.FirstDocumentLine;
                this.listTopAnchor = this.Editor.Document.CreateAnchor(line.Offset);
                this.listTopDocument = this.Editor.Document;
                this.listTopLine = line.LineNumber;
                this.listTopText = this.Editor.Document.GetText(line);
                this.listTopInto = scroller.Offset.Y - top.VisualTop;
            }

            return;
        }

        // Posted before a reveal request, which posts its own scroll afterwards and so wins. By Background the list has its
        // width again, so the line's place is measured as it will be drawn.
        TextAnchor? anchor = this.listTopAnchor;
        AvaloniaEdit.Document.TextDocument? anchored = this.listTopDocument;
        string? text = this.listTopText;
        int number = this.listTopLine;
        double into = this.listTopInto;
        double saved = this.listScrollTop;
        Dispatcher.UIThread.Post(
            () =>
            {
                AvaloniaEdit.Document.TextDocument document = this.Editor.Document;
                int? found = anchor is { IsDeleted: false } && ReferenceEquals(anchored, document) ? anchor.Line
                    : text == null ? null
                    : NearestLine(document, text, number);
                double y = found is { } at ? view.GetVisualTopByDocumentLine(at) + into : saved;
                scroller.Offset = new global::Avalonia.Vector(scroller.Offset.X, Math.Max(0, y));
            },
            DispatcherPriority.Background);
    }

    // The line holding this text closest to where it was, or none: a blank line is not looked for, it is everywhere.
    private static int? NearestLine(AvaloniaEdit.Document.TextDocument document, string text, int number)
    {
        if (text.Trim().Length == 0)
        {
            return null;
        }

        int count = document.LineCount;
        for (int distance = 0; distance < count; distance++)
        {
            foreach (int candidate in (int[])[number - distance, number + distance])
            {
                if (candidate >= 1 && candidate <= count && document.GetText(document.GetLineByNumber(candidate)) == text)
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private void SyncNavSelection()
    {
        if (this.viewModel == null)
        {
            return;
        }

        TodoNavItem? item = this.viewModel.NavItems.FirstOrDefault(n => n.Key == this.viewModel.CurrentView);
        if (!ReferenceEquals(this.NavList.SelectedItem, item))
        {
            this.NavList.SelectedItem = item;
        }
    }

    private void OnUnpinView(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: TodoNavItem item })
        {
            this.viewModel?.UnpinView(item.Key);
        }
    }

    private void OnPinSearch(object? sender, RoutedEventArgs e) => this.viewModel?.PinSearch();

    private void OnCloseFilter(object? sender, RoutedEventArgs e)
    {
        if (this.viewModel != null)
        {
            this.viewModel.CurrentView = TodoWorkspaceViewModel.ListKey;
            this.FocusEditor();
        }
    }

    private void OnRowEdit(object? sender, RoutedEventArgs e)
    {
        if (this.cardPressHeld)
        {
            this.cardPressHeld = false;
            return;
        }

        if (sender is Control { DataContext: TodoRowViewModel row } card && this.viewModel != null)
        {
            // A search result goes to its line, as a find in a text editor does; F2 still edits it in the results.
            if (row.IsSearchResult)
            {
                this.viewModel.OpenInListCommand.Execute(row);
                return;
            }

            // On the board a click on the card's words edits it, a click on its padding only selects it (so its one-key
            // shortcuts 1…6, D, C, P… work). Enter and F2 from the keyboard edit at once.
            if (this.viewModel.IsBoardView && this.cardPressed && !this.cardPressedOnText)
            {
                card.Focus(NavigationMethod.Pointer);
                return;
            }

            this.viewModel.StartEdit(row);
        }
    }

    private void OnRowEditShown(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is TextBox box)
        {
            box.PropertyChanged += (_, change) =>
            {
                if (change.Property == IsVisibleProperty && box.IsVisible)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        box.Focus();
                        box.CaretIndex = box.Text?.Length ?? 0;
                    });
                }
            };
        }
    }

    private void OnRowEditKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not Control { DataContext: TodoRowViewModel row } || this.viewModel == null)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            this.viewModel.CommitEdit(row);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            this.viewModel.CancelEdit(row);
            e.Handled = true;
        }
    }

    // The box opens on a click of "Add a card", and opens again in the rebuilt board after each card: focus it both times.
    private void OnAddCardShown(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is not TextBox box)
        {
            return;
        }

        // A phone has no Esc and its keyboard names its own Enter: the hint is the title alone.
        if (this.IsCompact)
        {
            box.PlaceholderText = WorkspaceStrings.Column_AddCard_PlaceholderTouch;
        }

        if (box.IsVisible)
        {
            Dispatcher.UIThread.Post(() => box.Focus());
        }

        box.PropertyChanged += (_, change) =>
        {
            if (change.Property == IsVisibleProperty && box.IsVisible)
            {
                Dispatcher.UIThread.Post(() => box.Focus());
            }
        };
    }

    private void OnAddCardKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not Control { DataContext: TodoBoardColumnViewModel column } || this.viewModel == null)
        {
            return;
        }

        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
        {
            this.viewModel.AddCard(column);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            this.viewModel.CloseAddCard(column, add: false);
            this.BoardScroller.Focus();
            e.Handled = true;
        }
    }

    // The box is one line, so a paste would keep only the first. Several lines make one card each, in one edit; one line
    // is pasted at the caret as usual. The box's own text around the caret goes with the pasted lines.
    private async void OnAddCardPaste(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox { DataContext: TodoBoardColumnViewModel column } box || this.viewModel == null)
        {
            return;
        }

        e.Handled = true;
        IClipboard? clipboard = (e as PastingFromClipboardEventArgs)?.Clipboard ?? TopLevel.GetTopLevel(box)?.Clipboard;
        if (clipboard == null || await clipboard.TryGetTextAsync() is not { Length: > 0 } pasted)
        {
            return;
        }

        string current = box.Text ?? string.Empty;
        int start = Math.Clamp(Math.Min(box.SelectionStart, box.SelectionEnd), 0, current.Length);
        int end = Math.Clamp(Math.Max(box.SelectionStart, box.SelectionEnd), start, current.Length);
        string combined = current[..start] + pasted + current[end..];
        List<string> lines = [.. combined.Split('\n').Select(static l => l.TrimEnd('\r').Trim()).Where(static l => l.Length > 0)];
        if (lines.Count <= 1)
        {
            string single = pasted.Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
            box.Text = current[..start] + single + current[end..];
            box.CaretIndex = start + single.Length;
            return;
        }

        this.viewModel.AddCards(column, lines);
    }

    private void OnAddCardLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: TodoBoardColumnViewModel column } && this.viewModel != null && column.IsAdding)
        {
            this.viewModel.CloseAddCard(column, add: true);
        }
    }

    private void OnRowEditLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: TodoRowViewModel row } && this.viewModel != null)
        {
            this.viewModel.CommitEdit(row);
        }
    }

    private void OnNavSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (this.viewModel != null && this.NavList.SelectedItem is TodoNavItem item)
        {
            this.viewModel.CurrentView = item.Key;
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        // The board and filtered views edit the sheet too, but the editor that keeps the undo history is hidden there:
        // Ctrl+Z and Ctrl+Y outside any text box go to it. Text boxes keep their own undo.
        // The hidden editor doesn't count: keys it still gets on the board belong to the board.
        bool inText = (e.Source as Visual)?.GetSelfAndVisualAncestors().Any(v => v is TextBox || (v is AvaloniaEdit.Editing.TextArea && this.viewModel?.IsListView != false)) == true;
        if (e.Key == Key.Escape && this.ShortcutsButton.Flyout is { IsOpen: true } sheet)
        {
            // The sheet doesn't take the focus, so Esc reaches it from here.
            sheet.Hide();
            e.Handled = true;
        }
        else if (this.HandleSectionKeys(e))
        {
            e.Handled = true;
        }
        else if (this.HandleWorkspaceKeys(e, inText))
        {
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && this.boardSelection.Count > 0 && !(inText && this.TaskPanelHost.IsKeyboardFocusWithin))
        {
            this.ClearBoardSelection();
            e.Handled = true;
        }
        else if (!inText && e.KeyModifiers.HasFlag(TodoKeys.Command) && (e.Key == Key.Z || e.Key == Key.Y))
        {
            bool redo = e.Key == Key.Y || e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            if (redo ? this.Editor.CanRedo : this.Editor.CanUndo)
            {
                _ = redo ? this.Editor.Redo() : this.Editor.Undo();

                // The board and task views are rebuilt by the undo: the keys stay on the same task.
                int line = (e.Source as Control)?.GetSelfAndVisualAncestors().OfType<Control>().Select(static c => c.DataContext).OfType<TodoRowViewModel>().FirstOrDefault()?.Task.Line ?? 0;
                this.FocusRowLater(line);
            }

            e.Handled = true;
        }
        else if (e.KeyModifiers == TodoKeys.Command && e.Key == Key.N)
        {
            this.QuickAddBox.Focus();
            e.Handled = true;
        }
        else if ((e.KeyModifiers == TodoKeys.Command && e.Key == Key.H && !OperatingSystem.IsMacOS()) || (e.KeyModifiers == (TodoKeys.Command | KeyModifiers.Alt) && e.Key == Key.F))
        {
            // Cmd+H hides the app on a Mac, which uses Cmd+Option+F for replace.
            this.ShowFindReplace();
            e.Handled = true;
        }
        else if (e.KeyModifiers == (TodoKeys.Command | KeyModifiers.Shift) && e.Key == Key.OemOpenBrackets && this.viewModel?.IsListView == true)
        {
            // The section the caret is in folds or unfolds, as a click on its # marks does.
            if (this.HeadingAtOrAbove(this.Editor.TextArea.Caret.Line - 1) is { } heading)
            {
                this.ToggleFold(heading);
            }

            e.Handled = true;
        }
        else if (e.KeyModifiers == TodoKeys.Command && e.Key == Key.L && this.viewModel != null)
        {
            this.viewModel.CurrentView = TodoWorkspaceViewModel.ListKey;
            this.FocusEditor();
            e.Handled = true;
        }
        else if (e.KeyModifiers == TodoKeys.Command && e.Key == Key.B && this.viewModel != null)
        {
            this.viewModel.ShowSidePanel = !this.viewModel.ShowSidePanel;
            e.Handled = true;
        }
        else if (e.KeyModifiers == KeyModifiers.Alt && e.Key == Key.Z)
        {
            TodoAppearance.SetWordWrap(!TodoAppearance.WordWrap);
            if (this.viewModel != null)
            {
                this.viewModel.Status = TodoAppearance.WordWrap ? WorkspaceStrings.Message_WrapOn : WorkspaceStrings.Message_WrapOff;
            }

            e.Handled = true;
        }
        else if (e.KeyModifiers == (TodoKeys.Command | KeyModifiers.Shift) && e.Key == Key.H && this.viewModel is { IsListView: true } vm)
        {
            this.SetHideClosed(!vm.HideClosed);
            e.Handled = true;
        }
        else if (e.KeyModifiers == TodoKeys.Command && e.Key == Key.R && this.viewModel is { IsListView: true })
        {
            this.viewModel.ShowRaw = !this.viewModel.ShowRaw;
            e.Handled = true;
        }
        else if (e.KeyModifiers == KeyModifiers.None && e.Key == Key.F1 && this.viewModel != null)
        {
            this.viewModel.ShowGuide = !this.viewModel.ShowGuide;
            e.Handled = true;
        }
        // By the character as well as the key: / is elsewhere on French and other layouts.
        // A digit key that gives / (Shift+3 on some layouts) stays Ctrl+Shift+3, the priority; Shift+F1 works on any layout.
        else if ((e.KeyModifiers == TodoKeys.Command && (e.Key is Key.Oem2 or Key.Divide || (e.KeySymbol == "/" && e.Key is not (>= Key.D0 and <= Key.D9))))
            || (e.KeyModifiers == KeyModifiers.Shift && e.Key == Key.F1))
        {
            this.ShortcutsButton.Flyout?.ShowAt(this.ShortcutsButton);
            e.Handled = true;
        }
    }

    // ---------- applying edits as one undoable replace ----------

    // Edits are computed from the last parse: applied over newer text (a paste, a burst of keys) they would silently undo
    // it. Then nothing is changed, the parse catches up, and the same command works on the next try.
    private bool ParseIsCurrent()
    {
        if (this.viewModel == null)
        {
            return false;
        }

        // Text put in with another line ending (some keyboards paste that way) reads the same: the edit that follows, or the
        // save, gives it the sheet's.
        string text = this.Editor.Text;
        if (this.viewModel.Document.Text == this.viewModel.WithOwnEnding(text))
        {
            return true;
        }

        this.viewModel.SetText(text);
        this.viewModel.Status = WorkspaceStrings.Message_StillUpdating;
        return false;
    }

    private void OnLinesEdited(object? sender, List<string> lines)
    {
        if (!this.ParseIsCurrent())
        {
            return;
        }

        this.ApplyText(string.Join(this.viewModel?.Document.Eol ?? "\n", lines));
    }

    // The last change undone, for a host that edits the sheet without the editor on screen (the phone's task list).
    public bool UndoLast()
    {
        if (!this.Editor.CanUndo)
        {
            return false;
        }

        this.Editor.Undo();
        return true;
    }

    // Replaces the text with the smallest change, keeping undo, the caret and the folding: used for merged versions.
    public void ReplaceText(string text)
    {
        this.viewModel?.TakeEndingOf(text);
        this.ApplyText(text);
    }

    private void ApplyText(string text)
    {
        text = this.viewModel?.WithOwnEnding(text) ?? TodoLineEndings.Normalize(text);
        TextDocument document = this.Editor.Document;
        string current = document.Text;
        if (current == text)
        {
            return;
        }

        int prefix = 0;
        int max = Math.Min(current.Length, text.Length);
        while (prefix < max && current[prefix] == text[prefix])
        {
            prefix++;
        }

        int suffix = 0;
        while (suffix < max - prefix && current[current.Length - 1 - suffix] == text[text.Length - 1 - suffix])
        {
            suffix++;
        }

        document.Replace(prefix, current.Length - prefix - suffix, text.Substring(prefix, text.Length - prefix - suffix));
    }

    private void ApplyLines(List<string> lines, int caretLineIndex, int caretColumn = int.MaxValue)
    {
        if (!this.ParseIsCurrent())
        {
            return;
        }

        this.keepBoardSelection = this.boardSelection.Count > 0 && this.ChangesSelectedCardsOnly(lines);
        try
        {
            using (this.Editor.Document.RunUpdate())
            {
                this.ApplyText(string.Join(this.viewModel!.Document.Eol, lines));
            }
        }
        finally
        {
            if (this.keepBoardSelection)
            {
                // The changed cards are new ones: they take the selection's look once drawn.
                Dispatcher.UIThread.Post(this.RefreshBoardSelection, DispatcherPriority.Background);
            }

            this.keepBoardSelection = false;
        }

        this.MoveCaret(caretLineIndex, caretColumn);
    }

    private bool keepBoardSelection;

    // Every changed line belongs to a selected card (its line, notes or subtasks), and no line comes or goes.
    private bool ChangesSelectedCardsOnly(List<string> lines)
    {
        TodoDocument doc = this.viewModel!.Document;
        if (doc.Lines.Count != lines.Count)
        {
            return false;
        }

        List<TodoTask> selected = [.. this.boardSelection.Where(i => i >= 0 && i < doc.LineInfo.Count).Select(i => doc.LineInfo[i].Task).OfType<TodoTask>()];
        for (int i = 0; i < lines.Count; i++)
        {
            if (!string.Equals(doc.Lines[i].TrimEnd('\r'), lines[i].TrimEnd('\r'), StringComparison.Ordinal) && !selected.Exists(t => i >= t.Line && i < t.End))
            {
                return false;
            }
        }

        return true;
    }

    private void MoveCaret(int lineIndex, int column = int.MaxValue)
    {
        TextDocument document = this.Editor.Document;
        DocumentLine line = document.GetLineByNumber(Math.Clamp(lineIndex + 1, 1, document.LineCount));
        int offset = line.Offset + Math.Min(column, line.Length);
        this.UnfoldAt(offset);
        this.Editor.CaretOffset = offset;
        this.Editor.TextArea.Caret.BringCaretToView();
    }

    private readonly TodoFoundLineRenderer foundLine;

    private void OnRevealLine(object? sender, int line)
    {
        Dispatcher.UIThread.Post(() =>
        {
            // At the start of the words, not the end of the line: without word wrap, a long line would scroll the list
            // sideways and cut the start of every task. The list may also have been left scrolled that way.
            TextDocument document = this.Editor.Document;
            DocumentLine found = document.GetLineByNumber(Math.Clamp(line + 1, 1, document.LineCount));
            this.MoveCaret(line, Math.Max(0, TodoLabels.TextStart(document.GetText(found))));
            this.Editor.ScrollToLine(found.LineNumber);
            if (this.Editor.TextArea.TextView.FindAncestorOfType<ScrollViewer>() is { } scroller)
            {
                scroller.Offset = scroller.Offset.WithX(0);
            }

            this.foundLine.Show(found);
            if (!this.IsNotes)
            {
                // On the phone a line is gone to, to read it: the focus would bring the keyboard over it.
                this.Editor.TextArea.Focus();
            }
        }, DispatcherPriority.Background);
    }

    // ---------- the keyboard ----------

    private (int Index, string Text, TodoLineInfo Info) CurrentLine()
    {
        DocumentLine line = this.Editor.Document.GetLineByOffset(this.Editor.CaretOffset);
        int index = line.LineNumber - 1;
        TodoDocument doc = this.viewModel!.Document;
        TodoLineInfo info = index < doc.LineInfo.Count ? doc.LineInfo[index] : new TodoLineInfo(TodoLineKind.Blank);
        return (index, this.Editor.Document.GetText(line), info);
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers == TodoKeys.Command && e.Key is Key.OemPlus or Key.Add or Key.OemMinus or Key.Subtract or Key.D0 or Key.NumPad0)
        {
            e.Handled = true;
            if (e.Key is Key.D0 or Key.NumPad0)
            {
                TodoAppearance.SetFontSize(TodoAppearance.DefaultFontSize);
            }
            else
            {
                TodoAppearance.Zoom(e.Key is Key.OemPlus or Key.Add ? 1 : -1);
            }

            return;
        }

        // Enter, Tab and the arrows belong to an open completion list, not to the task shortcuts.
        if (this.viewModel == null || this.completion != null)
        {
            return;
        }

        if ((e.Key == Key.V && e.KeyModifiers == TodoKeys.Command) || (e.Key == Key.Insert && e.KeyModifiers == KeyModifiers.Shift))
        {
            e.Handled = true;
            this.PasteConverted();
            return;
        }

        if (e.Key == Key.V && e.KeyModifiers == (TodoKeys.Command | KeyModifiers.Shift))
        {
            e.Handled = true;
            this.Editor.Paste();
            return;
        }

        this.viewModel.SetText(this.Editor.Text);
        (int index, string text, TodoLineInfo info) = this.CurrentLine();
        TodoTask? task = info.Kind == TodoLineKind.Task ? info.Task : null;
        TodoDocument doc = this.viewModel.Document;
        DateTime now = this.viewModel.Now;
        KeyModifiers mods = e.KeyModifiers;

        if (this.HandleSelectionKeys(e, task))
        {
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && mods == KeyModifiers.None)
        {
            e.Handled = this.OnEnter(index, text, info, task);
        }
        else if (task != null && task.Line == index && mods == KeyModifiers.None && this.Editor.SelectionLength == 0 && e.Key is Key.Home or Key.Back or Key.Delete)
        {
            e.Handled = this.OnTaskEditKey(e.Key, doc, index, text, task);
        }
        else if (e.Key == Key.Enter && mods == TodoKeys.Command && task != null)
        {
            this.ApplyLines(TodoActions.ToggleDone(doc, task, this.viewModel.Me, now), index, this.ColumnInLine());
            e.Handled = true;
        }
        else if ((e.Key == Key.F10 && mods == KeyModifiers.Shift) || (e.Key == Key.Apps && mods == KeyModifiers.None))
        {
            // The keyboard's right-click: the same menu as right-clicking the line, under the caret.
            e.Handled = true;
            this.ShowLineMenu(doc, index, this.ColumnInLine(), this.CaretPoint());
        }
        else if (e.Key == Key.T && mods == TodoKeys.Command && task != null)
        {
            this.ApplyLines(TodoActions.ToggleDay(doc, task, now), index);
            e.Handled = true;
        }
        else if (mods == TodoKeys.Command && task != null && e.Key >= Key.D1 && e.Key <= Key.D9)
        {
            int n = e.Key - Key.D1;
            if (n < doc.Statuses.Count)
            {
                this.ApplyLines(TodoActions.SetStatus(doc, task, doc.Statuses[n].Char, this.viewModel.Me, now), index, this.ColumnInLine());
            }

            e.Handled = true;
        }
        else if (e.Key == Key.Tab && task != null && (mods == KeyModifiers.None || mods == KeyModifiers.Shift))
        {
            e.Handled = this.Indent(doc, task, mods == KeyModifiers.Shift);
        }
        else if (e.Key == Key.Tab && task == null && (mods == KeyModifiers.None || mods == KeyModifiers.Shift) && this.ChangeHeadingLevel(doc, index, mods == KeyModifiers.Shift ? -1 : 1))
        {
            e.Handled = true;
        }
        else if (e.Key == Key.Tab && task == null && text.Trim().Length == 0 && (mods == KeyModifiers.None || mods == KeyModifiers.Shift))
        {
            // Tab on an empty line starts a subtask of the task above, never invisible spaces.
            e.Handled = true;
            if (mods == KeyModifiers.None && index > 0 && doc.LineInfo[index - 1] is { Kind: TodoLineKind.Task })
            {
                List<string> lines = [.. doc.Lines];
                lines[index] = lines[index - 1][..TodoParser.IndentOf(lines[index - 1]).Length] + TodoSettings.IndentUnit(doc) + "[ ] ";
                this.ApplyLines(lines, index);
            }
        }
        else if ((e.Key == Key.Up || e.Key == Key.Down) && mods == KeyModifiers.Alt)
        {
            bool up = e.Key == Key.Up;
            if (task != null)
            {
                this.MoveTask(doc, task, up);
            }
            else if (!this.MoveSection(doc, index, up) && text.Trim().Length > 0)
            {
                this.MoveLine(doc, index, up);
            }

            e.Handled = true;
        }
        else if (e.Key == Key.D && mods == TodoKeys.Command && text.Trim().Length > 0)
        {
            this.DuplicateAt(doc, index, task);
            e.Handled = true;
        }
    }

    // The bottom of the caret, in the editor's coordinates.
    private Point? CaretPoint()
    {
        TextView view = this.Editor.TextArea.TextView;
        Point caret = view.GetVisualPosition(this.Editor.TextArea.Caret.Position, AvaloniaEdit.Rendering.VisualYPosition.LineBottom) - view.ScrollOffset;
        return view.TranslatePoint(caret, this.Editor);
    }

    private int ColumnInLine()
    {
        return this.Editor.CaretOffset - this.Editor.Document.GetLineByOffset(this.Editor.CaretOffset).Offset;
    }

    // Enter adds a task below, like a new row; Shift+Enter keeps the editor's own split.
    private bool OnEnter(int index, string text, TodoLineInfo info, TodoTask? task)
    {
        TodoDocument doc = this.viewModel!.Document;
        List<string> lines = [.. doc.Lines];
        if (task != null)
        {
            (int _, int indentLength) = TodoParser.IndentOf(text);
            string indent = text[..indentLength];
            if (task.Text.Trim().Length == 0)
            {
                // Enter on an empty task ends the list, like a bullet list in a word processor.
                lines[index] = string.Empty;
                this.ApplyLines(lines, index, 0);
                return true;
            }

            if (TodoSettings.Get(doc, TodoSettings.Enter) == "newline")
            {
                return false;
            }

            string? typed = TodoSettings.IsOn(doc, TodoSettings.TypedDates) ? TodoPlanning.WithTypedDate(task.Text, this.viewModel.Now) : null;
            if (typed != null)
            {
                lines = TodoEdits.SetText(lines, index, typed);
            }

            // Like Notion: Enter before the text adds a task above, Enter inside the text splits it.
            int textStart = TaskTextStart(text);
            int caret = this.ColumnInLine();
            string body = text.TrimEnd();
            if (typed == null && caret <= textStart && text.Length > textStart)
            {
                lines.Insert(index, indent + "[ ] ");
                this.ApplyLines(lines, index + 1, textStart);
                return true;
            }

            int at = task.End;
            if (typed == null && caret > textStart && caret < body.Length)
            {
                lines[index] = text[..caret].TrimEnd();
                lines.Insert(at, indent + "[ ] " + text[caret..].Trim());
                this.ApplyLines(lines, at, indentLength + 4);
                return true;
            }

            lines.Insert(at, indent + "[ ] ");
            this.ApplyLines(lines, at);
            return true;
        }

        // A blank line stays a plain new line, as after ending a list in a word processor: that is how space is added
        // between tasks and sections. "- " starts a task.
        // In the phone's notes, free text may follow a heading: Return there only starts a new line.
        if (info.Kind is TodoLineKind.Heading or TodoLineKind.Title && !this.IsNotes)
        {
            // A heading typed right under a task gets the blank line before it that sections have everywhere else.
            if (info.Kind is TodoLineKind.Heading && index > 0 && lines[index - 1].Trim().Length > 0)
            {
                lines.Insert(index, string.Empty);
                index++;
            }

            lines.Insert(index + 1, "[ ] ");
            this.ApplyLines(lines, index + 1);
            return true;
        }

        // A "* " list goes on like in any editor ("- " is typed as a task); Enter on an empty bullet ends it.
        string trimmed = text.TrimStart();
        if ((trimmed.StartsWith("* ") || trimmed is "*") && this.ColumnInLine() >= text.TrimEnd().Length)
        {
            string bulletIndent = text[..(text.Length - trimmed.Length)];
            if (trimmed.Length <= 2 || trimmed[2..].Trim().Length == 0)
            {
                lines[index] = string.Empty;
                this.ApplyLines(lines, index, 0);
                return true;
            }

            lines.Insert(index + 1, bulletIndent + trimmed[..2]);
            this.ApplyLines(lines, index + 1);
            return true;
        }

        return this.IsNotes && this.OnNotesTextEnter(index, text, lines);
    }

    // Where a task line's text starts: after its box and the spaces that follow, none when written "[x]text".
    private static int TaskTextStart(string line) => TodoLabels.TextStart(line) is >= 0 and var at ? at : Math.Min(TodoParser.IndentOf(line).Length + 4, line.Length);

    // A status change may rewrite "[ ]text" as "[x] text @done=…": a caret at the text's start follows it to the new line's.
    private static int CaretAfterRewrite(string before, List<string> after, int index, int column) =>
        index < after.Count && column == TaskTextStart(before) && TodoLabels.TextStart(after[index]) >= 0 ? TaskTextStart(after[index]) : column;

    // Home, Backspace and Delete treat "[ ] " as the task's handle, not as text to type into.
    private bool OnTaskEditKey(Key key, TodoDocument doc, int index, string text, TodoTask task)
    {
        if (TodoLabels.TextStart(text) is not (>= 0 and var textStart))
        {
            return false;
        }

        int caret = this.ColumnInLine();

        switch (key)
        {
            // First Home goes to the text, a second one to the start of the line.
            case Key.Home:
                this.MoveCaret(index, caret == textStart ? 0 : Math.Min(textStart, text.Length));
                return true;

            // At the start of the text: a subtask moves out one level, a top task becomes a plain line.
            case Key.Back when caret == textStart:
                if (task.Indent > 0)
                {
                    this.Indent(doc, task, outdent: true);
                    this.MoveCaret(index, Math.Max(0, textStart - TodoSettings.IndentUnit(doc).Length));
                    return true;
                }

                List<string> plain = [.. doc.Lines];
                plain[index] = text[textStart..];
                this.ApplyLines(plain, index, 0);
                return true;

            // At the end of a task, Delete joins the next task's words, not its box.
            case Key.Delete when caret >= text.Length && index + 1 < doc.Lines.Count && doc.LineInfo[index + 1] is { Kind: TodoLineKind.Task, Task: { } next } && next.Line == index + 1:
                string nextText = doc.Lines[index + 1];
                int nextStart = TaskTextStart(nextText);
                List<string> joined = [.. doc.Lines];
                string words = nextText.Length > nextStart ? nextText[nextStart..].Trim() : string.Empty;
                joined[index] = text.TrimEnd() + (words.Length > 0 ? " " + words : string.Empty);
                joined.RemoveAt(index + 1);
                this.ApplyLines(joined, index, text.TrimEnd().Length);
                return true;

            default:
                return false;
        }
    }

    private bool Indent(TodoDocument doc, TodoTask task, bool outdent)
    {
        List<string> lines = [.. doc.Lines];
        if (outdent && task.Indent == 0)
        {
            return true;
        }

        if (!outdent && task.Parent == null && task.Line > 0 && doc.LineInfo[task.Line - 1].Kind is TodoLineKind.Blank or TodoLineKind.Heading or TodoLineKind.Title)
        {
            // Nothing above to become the parent.
            return true;
        }

        int column = this.ColumnInLine();
        string unit = TodoSettings.IndentUnit(doc);
        for (int i = task.Line; i < task.End; i++)
        {
            if (outdent)
            {
                (int _, int length) = TodoParser.IndentOf(lines[i]);
                lines[i] = lines[i][Math.Min(unit.Length, length)..];
            }
            else
            {
                lines[i] = unit + lines[i];
            }
        }

        this.ApplyLines(lines, task.Line, Math.Max(0, column + (outdent ? -unit.Length : unit.Length)));
        return true;
    }

    private void MoveTask(TodoDocument doc, TodoTask task, bool up)
    {
        IReadOnlyList<TodoTask> siblings = task.Parent?.Children ?? doc.Tasks.Where(t => t.Section == task.Section).ToList();
        int position = siblings.ToList().IndexOf(task);
        int column = this.ColumnInLine();
        if (up && position > 0)
        {
            TodoTask previous = siblings[position - 1];
            this.ApplyLines(TodoEdits.MoveBlock(doc.Lines, task.Line, task.End, previous.Line), previous.Line, column);
        }
        else if (!up && position >= 0 && position < siblings.Count - 1)
        {
            TodoTask next = siblings[position + 1];
            int size = task.End - task.Line;
            this.ApplyLines(TodoEdits.MoveBlock(doc.Lines, task.Line, task.End, next.End), next.End - size, column);
        }
    }

    // ---------- the mouse: clicking a status box advances the status ----------

    // Left click on a box: every status of the file to choose from. Right click: done, or back to open.
    private void ShowStatusMenu(Control target, TodoTask task, Action<char> apply, bool atPointer, Point? at = null, Action<MenuFlyout>? more = null)
    {
        MenuFlyout menu = new() { Placement = atPointer ? PlacementMode.Pointer : PlacementMode.BottomEdgeAlignedLeft };
        if (at is { } point)
        {
            // Opened from the keyboard in the editor: under the caret, where the eyes already are.
            menu.Placement = PlacementMode.AnchorAndGravity;
            menu.PlacementAnchor = global::Avalonia.Controls.Primitives.PopupPositioning.PopupAnchor.TopLeft;
            menu.PlacementGravity = global::Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.BottomRight;
            menu.HorizontalOffset = point.X;
            menu.VerticalOffset = point.Y;
        }

        foreach (TodoStatus status in this.viewModel!.Document.Statuses)
        {
            MenuItem item = new()
            {
                Header = "[" + status.Char + "]  " + status.Name,
                ToggleType = MenuItemToggleType.Radio,
                IsChecked = status.Char == task.Char,
            };
            char c = status.Char;
            item.Click += (_, _) => apply(c);
            menu.Items.Add(item);
        }

        more?.Invoke(menu);
        menu.ShowAt(target);
    }

    private void OnBoxClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: TodoRowViewModel row } && this.viewModel != null)
        {
            this.viewModel.ToggleRowDone(row);
        }
    }

    // Right-click on a box lists the statuses; Shift+F10 or the menu key does the same from the keyboard.
    private void OnBoxPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Right && sender is Button { DataContext: TodoRowViewModel row } button && this.viewModel != null)
        {
            this.ShowRowStatusMenu(button, row);
            e.Handled = true;
        }
    }

    // A row or a card: the status goes to every selected card when this one is among them. A card of this sheet also
    // offers Drop and Delete, each with its key, so the choice the Delete key makes is visible where it is made.
    private void ShowRowStatusMenu(Control at, TodoRowViewModel row, bool atPointer = false)
    {
        // A row of another open sheet changes alone: the selection's line numbers are this sheet's.
        List<int> targets = row.Owner == null ? this.StatusTargets(row.Task.Line, fromEditor: false) : [];
        Action<MenuFlyout>? removal = this.viewModel!.IsBoardView && row.Owner == null
            ? menu => this.AddCardRemovalItems(menu, targets.Count > 0 ? targets : [row.Task.Line], row.Task.Line)
            : null;
        this.ShowStatusMenu(at, row.Task, c =>
        {
            if (targets.Count > 0)
            {
                this.ApplyBulk(TodoBulkAction.Status, c.ToString(), targets);
            }
            else
            {
                this.viewModel!.SetRowStatus(row, c);
            }
        }, atPointer, more: removal);
    }

    private void AddCardRemovalItems(MenuFlyout menu, List<int> lines, int focusLine)
    {
        bool deletes = TodoAppearance.DeleteKey == TodoAppearance.DeleteKeyDelete;
        menu.Items.Add(new Separator());
        MenuItem drop = new() { Header = ViewStrings.Card_Drop, InputGesture = new KeyGesture(deletes ? Key.A : Key.Delete) };
        drop.Click += (_, _) => this.DropCards(lines, focusLine);
        menu.Items.Add(drop);
        MenuItem delete = new() { Header = ViewStrings.Card_Delete, InputGesture = deletes ? new KeyGesture(Key.Delete) : null };
        if (this.FindBrush("accent-danger-500") is { } danger)
        {
            delete.Foreground = danger;
        }

        delete.Click += (_, _) => this.DeleteCards(lines);
        menu.Items.Add(delete);
    }

    // Right-click anywhere on a card: its menu at the pointer. The box keeps its own right-click, which opens the same menu.
    private void OnCardContext(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is Border { DataContext: TodoRowViewModel row } card && this.viewModel != null
            && (e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<Button>().Any(static b => b.Classes.Contains("box") || b.Classes.Contains("badge")) != true)
        {
            this.cardPressHeld = this.cardPressed;
            this.ShowRowStatusMenu(card, row, atPointer: e.TryGetPosition(card, out _));
            e.Handled = true;
        }
    }

    // A task line in the list: the status goes to every selected task when the line is part of a selection of several.
    private void ShowLineStatusMenu(int index, TodoTask task, int column, bool atPointer, Point? at = null)
    {
        List<int> targets = this.StatusTargets(index, fromEditor: true);
        this.ShowStatusMenu(this.Editor, task, c =>
        {
            if (targets.Count > 0)
            {
                this.ApplyKeepingSelection(TodoBulkAction.Status, c.ToString(), targets);
            }
            else
            {
                this.viewModel!.SetText(this.Editor.Text);
                TodoDocument now = this.viewModel.Document;
                if (index < now.LineInfo.Count && now.LineInfo[index] is { Kind: TodoLineKind.Task, Task: { } current })
                {
                    List<string> changed = TodoActions.SetStatus(now, current, c, this.viewModel.Me, this.viewModel.Now);
                    this.ApplyLines(changed, index, CaretAfterRewrite(now.Lines[index], changed, index, column));
                }
            }

            this.RefocusEditor();
        }, atPointer, at);
    }

    // Only a press on a heading's # marks themselves: a press before them (the margin) still starts a text selection.
    private bool OnHeadingMarks(TodoDocument doc, int index, double x)
    {
        string text = doc.Lines[index];
        int markStart = text.Length - text.TrimStart().Length;
        int marks = markStart;
        while (marks < text.Length && text[marks] == '#')
        {
            marks++;
        }

        return doc.LineInfo[index].Kind == TodoLineKind.Heading && marks > markStart
            && x >= this.ColumnLeft(index, markStart) && x < this.ColumnLeft(index, marks);
    }

    private void OnEditorPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // The last one may have become a scroll, which takes the finger's release with it.
        this.notesPress = null;
        PointerPointProperties pointer = e.GetCurrentPoint(this.Editor).Properties;
        TextView textView = this.Editor.TextArea.TextView;
        if (this.viewModel == null || !(pointer.IsLeftButtonPressed || pointer.IsRightButtonPressed)
            || e.Source is not Visual source || !(source == textView || textView.IsVisualAncestorOf(source)))
        {
            return;
        }

        TextViewPosition? position = this.Editor.GetPositionFromPoint(e.GetPosition(this.Editor));
        if (position == null)
        {
            // On a phone, under the text: the text area would take the focus as the finger comes down, and bring the keyboard up
            // under a swipe. Only a tap there writes (OnNotesTapped).
            e.Handled = this.IsNotes && e.Pointer.Type == PointerType.Touch;
            return;
        }

        this.viewModel.SetText(this.Editor.Text);
        int index = position.Value.Line - 1;
        TodoDocument doc = this.viewModel.Document;
        if (index >= doc.LineInfo.Count)
        {
            return;
        }

        int column = position.Value.Column - 1;
        if (pointer.IsLeftButtonPressed && e.KeyModifiers.HasFlag(TodoKeys.Command)
            && this.LinksOn(doc, index).FirstOrDefault(l => column >= l.Start && column <= l.End) is { Marker: not null } hit)
        {
            e.Handled = true;
            this.Follow(hit.Marker);
            return;
        }

        // By the pointer's x, not only the column: on an empty task "[ ]" every click right of the box maps to the end of the
        // box, and would check it.
        int boxStart = TodoParser.IndentOf(doc.Lines[index]).Length;
        double pointerX = e.GetPosition(this.Editor.TextArea.TextView).X;
        bool onBox = doc.LineInfo[index] is { Kind: TodoLineKind.Task } && column >= boxStart && column <= boxStart + 3
            && pointerX <= this.ColumnLeft(index, Math.Min(boxStart + 3, doc.Lines[index].Length)) + 2;
        onBox |= this.IsNotes && this.OnNotesBox(doc, index, position.Value.VisualColumn, pointerX);
        if (this.IsNotes && pointer.IsRightButtonPressed)
        {
            return;
        }

        if (this.IsNotes && !onBox)
        {
            // Not captured, so a scroll still scrolls.
            e.Handled = true;
            int offset = this.Editor.Document.GetOffset(position.Value.Location);
            bool fold = this.OnHeadingMarks(doc, index, pointerX);
            bool twice = e.ClickCount == 2 && column >= TodoKeyboardClient.PrefixLength(doc.Lines[index]);
            this.notesPress = (e.GetPosition(this.Editor), () =>
            {
                if (fold)
                {
                    this.ToggleFold(index);
                }
                else
                {
                    this.PlaceNotesCaret(offset);
                    if (twice)
                    {
                        this.SelectNotesWord(offset);
                    }
                }
            });
            return;
        }

        if (pointer.IsRightButtonPressed && !onBox)
        {
            e.Handled = true;
            this.ShowLineMenu(doc, index, column);
            return;
        }

        // Selected whole lines, or a heading held by its #, are dragged like a task by its box; a click in place still
        // puts the caret there.
        if (pointer.IsLeftButtonPressed && e.KeyModifiers == KeyModifiers.None && !onBox)
        {
            int offset = this.Editor.Document.GetOffset(position.Value.Location);
            bool onMarks = this.OnHeadingMarks(doc, index, pointerX);
            (int From, int To)? selectedLines = this.SelectedWholeLines(offset);
            (int From, int To)? block = selectedLines ?? (onMarks ? (index, index + 1) : null);
            if (block is { } lines)
            {
                e.Handled = true;

                // A click in place on a heading's # marks folds or unfolds its section; a press that moves drags it.
                bool foldOnClick = selectedLines == null && onMarks;
                this.BeginLinesPress(e, lines.From, lines.To, () =>
                {
                    this.Editor.TextArea.ClearSelection();
                    if (foldOnClick)
                    {
                        this.ToggleFold(index);
                    }
                    else
                    {
                        this.Editor.CaretOffset = Math.Min(offset, this.Editor.Document.TextLength);
                    }

                    this.RefocusEditor();
                });
                return;
            }
        }

        if (doc.LineInfo[index] is not { Kind: TodoLineKind.Task, Task: { } task })
        {
            return;
        }

        // Columns are 1-based caret positions, so a click anywhere on "[x]" lands between indent and indent + 3.
        if (onBox)
        {
            e.Handled = true;

            // Right-click lists the statuses; a click released in place checks the box, a press that moves drags the task.
            if (pointer.IsRightButtonPressed)
            {
                this.ShowLineStatusMenu(index, task, TaskTextStart(doc.Lines[index]), atPointer: true);
                return;
            }

            Action tick = () => this.TickLine(index);
            if (this.IsNotes)
            {
                // Not captured, so a scroll that starts on a box still scrolls.
                this.notesPress = (e.GetPosition(this.Editor), tick);
                return;
            }

            this.BeginBoxPress(e, task, tick);
        }
    }

    private void TickLine(int index)
    {
        if (this.viewModel == null)
        {
            return;
        }

        this.viewModel.SetText(this.Editor.Text);
        TodoDocument now = this.viewModel.Document;
        if (index < now.LineInfo.Count && now.LineInfo[index] is { Kind: TodoLineKind.Task, Task: { } current })
        {
            List<string> toggled = TodoActions.ToggleDone(now, current, this.viewModel.Me, this.viewModel.Now);
            this.ApplyLines(toggled, index, CaretAfterRewrite(now.Lines[index], toggled, index, TaskTextStart(now.Lines[index])));
        }

        this.RefocusEditor();
    }

    // ---------- links ----------

    // Links on one line, with columns in the line; task markers are offsets in the text after the box.
    private List<(int Start, int End, TodoMarker? Marker)> LinksOn(TodoDocument doc, int index)
    {
        string line = doc.Lines[index];
        int offset = 0;
        IReadOnlyList<TodoMarker> markers;
        if (doc.LineInfo[index] is { Kind: TodoLineKind.Task, Task: { } task } && task.Line == index)
        {
            offset = TaskTextStart(line);
            markers = task.Markers;
        }
        else if (doc.LineInfo[index].Kind is TodoLineKind.Header or TodoLineKind.Blank)
        {
            return [];
        }
        else
        {
            markers = TodoParser.ParseMarkers(line);
        }

        return markers.Where(static m => m.Type is TodoMarkerType.SheetLink or TodoMarkerType.Link)
            .Select(m => (offset + m.Start, offset + m.End, (TodoMarker?)m))
            .ToList();
    }

    private void Follow(TodoMarker marker)
    {
        if (marker.Type == TodoMarkerType.SheetLink)
        {
            TodoSheetLink link = TodoLinks.Parse(marker.Value!);
            if (TodoImages.ImageTarget(link) != null)
            {
                if (this.ImageFile(link) is { } image)
                {
                    this.ShowImagePreview(image);
                }
                else if (this.viewModel != null)
                {
                    this.viewModel.Status = string.Format(CultureInfo.CurrentCulture, WorkspaceStrings.Message_ImageNotFound, link.File);
                }

                return;
            }

            this.viewModel?.FollowLink(link);
        }
        else if (Uri.TryCreate(marker.Value, UriKind.Absolute, out Uri? uri))
        {
            if (uri.Scheme is "http" or "https")
            {
                _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(uri);
            }
            else
            {
                this.ConfirmOpen(uri);
            }
        }
    }

    // The spec asks before opening a link that is not a web page: it may start another app.
    private void ConfirmOpen(Uri uri)
    {
        Flyout flyout = new() { Placement = PlacementMode.Pointer };
        Button open = new() { Content = WorkspaceStrings.Link_Open, Margin = new Thickness(0, 0, 8, 0) };
        Button cancel = new() { Content = WorkspaceStrings.Link_Cancel };
        open.Click += (_, _) =>
        {
            flyout.Hide();
            _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(uri);
        };
        cancel.Click += (_, _) => flyout.Hide();
        flyout.Content = new StackPanel
        {
            Spacing = 10,
            MaxWidth = 360,
            Children =
            {
                new TextBlock { Text = string.Format(CultureInfo.CurrentCulture, WorkspaceStrings.Link_ConfirmOpen, uri.Scheme + ":"), TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = uri.OriginalString, TextWrapping = TextWrapping.Wrap, Opacity = 0.7 },
                new StackPanel { Orientation = global::Avalonia.Layout.Orientation.Horizontal, HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Right, Children = { open, cancel } },
            },
        };
        flyout.ShowAt(this.Editor);
    }

    // Lines copied from Markdown, Logseq, Org, TaskPaper, todo.txt or a Todoist export arrive as Todomark lines.
    private async void PasteConverted()
    {
        IClipboard? clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        string? text = clipboard == null ? null : await clipboard.TryGetTextAsync();
        if (text == null && clipboard != null && this.viewModel != null)
        {
            await this.PasteImage(clipboard);
            return;
        }

        if (text == null || this.viewModel == null)
        {
            return;
        }

        Devolutions.Todomark.Import.TodoPasteResult? converted = Devolutions.Todomark.Import.TodoPasteConverter.Convert(text, this.viewModel.Now);
        string eol = this.viewModel.Document.Eol;
        AvaloniaEdit.Document.DocumentLine caretLine = this.Editor.Document.GetLineByOffset(this.Editor.SelectionStart);

        // On an empty task the pasted lines take the place of its line: every one a task, and no second box after the first.
        if (this.Editor.SelectionStart + this.Editor.SelectionLength <= caretLine.EndOffset)
        {
            string line = this.Editor.Document.GetText(caretLine).Remove(this.Editor.SelectionStart - caretLine.Offset, this.Editor.SelectionLength);
            this.viewModel.SetText(this.Editor.Text);
            if (Devolutions.Todomark.Import.TodoPasteConverter.OntoEmptyTask(this.viewModel.Document, caretLine.LineNumber - 1, line, converted?.Text ?? text) is { } tasks)
            {
                int at = caretLine.Offset;
                int end = this.Editor.Document.GetLineByNumber(caretLine.LineNumber + tasks.Replaced - 1).EndOffset;
                this.Editor.Document.Replace(at, end - at, tasks.Text.Replace("\n", eol));
                this.Editor.CaretOffset = at + tasks.Text[..tasks.Caret].Replace("\n", eol).Length;
                this.Editor.TextArea.Caret.BringCaretToView();
                if (converted != null)
                {
                    this.ShowPasted(converted);
                }
                else if (tasks.Added)
                {
                    this.viewModel.Status = WorkspaceStrings.Message_PastedTasks;
                }

                return;
            }
        }

        if (converted == null)
        {
            this.Editor.Paste();
            return;
        }

        // Pasted under an indented line, every pasted line takes that indent, so the lines stay in one block.
        string before = this.Editor.Document.GetText(caretLine.Offset, this.Editor.SelectionStart - caretLine.Offset);
        string indent = before.Length > 0 && before.Trim().Length == 0 ? before : string.Empty;
        string insert = converted.Text.Replace("\n", eol + indent);
        if (text.EndsWith('\n'))
        {
            insert += eol;
        }

        this.Editor.Document.Replace(this.Editor.SelectionStart, this.Editor.SelectionLength, insert);
        this.Editor.TextArea.Caret.BringCaretToView();
        this.ShowPasted(converted);
    }

    private void ShowPasted(Devolutions.Todomark.Import.TodoPasteResult converted) => this.viewModel!.Status = converted.NotExact > 0
        ? string.Format(CultureInfo.CurrentCulture, WorkspaceStrings.Message_PastedNotExact, converted.Source, converted.NotExact)
        : string.Format(CultureInfo.CurrentCulture, WorkspaceStrings.Message_Pasted, converted.Source);

    // Links are copied by file name: the usual paste target is a sheet in the same folder.
    private string SheetReference()
    {
        string? path = this.viewModel?.FilePath;
        return path == null ? string.Empty : TodoLinks.FileReference(System.IO.Path.GetFileName(path), null);
    }

    private void CopyLinkTo(int index)
    {
        if (this.viewModel == null)
        {
            return;
        }

        this.viewModel.SetText(this.Editor.Text);
        TodoDocument doc = this.viewModel.Document;
        (string link, List<string> lines) = TodoLinks.LinkTo(doc, index, null, null);
        link = "[[" + this.SheetReference() + link[2..];

        if (!lines.SequenceEqual(doc.Lines))
        {
            int caret = this.Editor.CaretOffset;
            using (this.Editor.Document.RunUpdate())
            {
                this.ApplyText(string.Join(doc.Eol, lines));
            }

            this.Editor.CaretOffset = Math.Min(caret, this.Editor.Document.TextLength);
        }

        this.CopyText(link);
        this.viewModel.Status = string.Format(CultureInfo.CurrentCulture, WorkspaceStrings.Message_Copied, link);
    }

    private void CopyText(string text)
    {
        _ = TopLevel.GetTopLevel(this)?.Clipboard?.SetTextAsync(text);
    }

    // ---------- typed dates when the caret leaves a line ----------

    private void OnCaretPositionChanged(object? sender, EventArgs e)
    {
        this.KeepCaretOutOfHeader();
        int line = this.Editor.TextArea.Caret.Line;
        int previous = this.caretLine;
        this.caretLine = line;
        if (previous != line)
        {
            this.UpdateContextHint();

            // The line left goes back to its preview; the line entered shows its source.
            if (this.preview != null)
            {
                TextDocument document = this.Editor.Document;
                foreach (int number in new[] { previous, line })
                {
                    if (number >= 1 && number <= document.LineCount)
                    {
                        this.Editor.TextArea.TextView.Redraw(document.GetLineByNumber(number));
                    }
                }
            }
        }

        if (previous == line || this.viewModel == null || this.applying)
        {
            return;
        }

        Dispatcher.UIThread.Post(
            () =>
            {
                this.ConvertTypedDate(previous - 1);
                this.OfferHeadingRename(previous - 1);
                this.NoteHeadingEntered(this.caretLine - 1);
            },
            DispatcherPriority.Background);
    }

    private void ConvertTypedDate(int index)
    {
        if (this.viewModel == null)
        {
            return;
        }

        this.viewModel.SetText(this.Editor.Text);
        TodoDocument doc = this.viewModel.Document;
        if (index < 0 || index >= doc.LineInfo.Count || doc.LineInfo[index] is not { Kind: TodoLineKind.Task, Task: { } task })
        {
            return;
        }

        string? typed = TodoSettings.IsOn(doc, TodoSettings.TypedDates) ? TodoPlanning.WithTypedDate(task.Text, this.viewModel.Now) : null;
        if (typed == null)
        {
            return;
        }

        int caret = this.Editor.CaretOffset;
        DocumentLine line = this.Editor.Document.GetLineByNumber(index + 1);
        string newLine = TodoEdits.SetText(doc.Lines, index, typed)[index];
        int delta = newLine.Length - line.Length;
        this.Editor.Document.Replace(line.Offset, line.Length, newLine);
        this.Editor.CaretOffset = caret > line.Offset ? caret + delta : caret;
    }
}
