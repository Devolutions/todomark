namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.Linq;
using Devolutions.Todomark.Views.Resources;
using static Devolutions.Todomark.Views.ViewText;
using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Controls.Primitives;
using global::Avalonia.Controls.Primitives.PopupPositioning;
using global::Avalonia.Input;
using global::Avalonia.Layout;
using global::Avalonia.Media;
using global::Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;

// Typing help in the editor: completion of the names already used in the sheet, and a small toolbar over selected text
// that turns words into a category, tag, person, date or subtask.
public partial class TodoWorkspaceView
{
    private CompletionWindow? completion;

    private Popup? selectionBar;

    private string? selectionBarKey;

    private DispatcherTimer? selectionTimer;

    private static readonly (TodoSelectionAction Action, string Label, string Tip)[] SelectionButtons =
    [
        (TodoSelectionAction.Category, ViewStrings.Sel_Category, ViewStrings.Sel_Category_Tip),
        (TodoSelectionAction.Tag, ViewStrings.Sel_Tag, ViewStrings.Sel_Tag_Tip),
        (TodoSelectionAction.Person, ViewStrings.Sel_Person, ViewStrings.Sel_Person_Tip),
        (TodoSelectionAction.Due, ViewStrings.Sel_Due, ViewStrings.Sel_Due_Tip),
        (TodoSelectionAction.Subtask, ViewStrings.Sel_Subtask, ViewStrings.Sel_Subtask_Tip),
        (TodoSelectionAction.Link, ViewStrings.Sel_Link, ViewStrings.Sel_Link_Tip),
        (TodoSelectionAction.Literal, ViewStrings.Sel_Literal, ViewStrings.Sel_Literal_Tip),
        (TodoSelectionAction.Tasks, ViewStrings.Sel_Tasks, ViewStrings.Sel_Tasks_Tip),
        (TodoSelectionAction.Heading, ViewStrings.Sel_Heading, ViewStrings.Sel_Heading_Tip),
    ];

    private void InitializeAssist()
    {
        TextArea area = this.Editor.TextArea;
        area.TextEntered += this.OnTextEntered;
        area.SelectionChanged += (_, _) => this.ScheduleSelectionBar();
        area.TextView.ScrollOffsetChanged += (_, _) => this.HideSelectionBar();
        area.AddHandler(PointerReleasedEvent, (_, _) => this.ScheduleSelectionBar(), global::Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        area.TextView.AddHandler(PointerMovedEvent, this.OnDragMoved, global::Avalonia.Interactivity.RoutingStrategies.Tunnel);
        // On the text area, before the release reaches the text view: handled there, a touch release on a box does not
        // focus the text (and bring up a phone's keyboard).
        area.AddHandler(PointerReleasedEvent, this.OnDragReleased, global::Avalonia.Interactivity.RoutingStrategies.Tunnel);
        area.TextView.AddHandler(PointerCaptureLostEvent, (_, _) => this.EndDrag(), global::Avalonia.Interactivity.RoutingStrategies.Direct);
        area.TextView.BackgroundRenderers.Add(this.dropMarker);

        // Ctrl+wheel zooms the text, like a browser; the size is shared by every sheet and remembered by the host.
        this.Editor.AddHandler(PointerWheelChangedEvent, (_, e) =>
        {
            if (e.KeyModifiers.HasFlag(TodoKeys.Command) && e.Delta.Y != 0)
            {
                e.Handled = true;
                TodoAppearance.Zoom(Math.Sign(e.Delta.Y));
            }
        }, global::Avalonia.Interactivity.RoutingStrategies.Tunnel);
        this.ApplyAppearance();
        TodoAppearance.Changed += this.OnAppearanceChanged;

        // The window may move its content (the palette wraps it): a sheet put back listens again and catches up.
        this.AttachedToVisualTree += (_, _) =>
        {
            TodoAppearance.Changed -= this.OnAppearanceChanged;
            TodoAppearance.Changed += this.OnAppearanceChanged;
            this.ApplyAppearance();
        };
        this.DetachedFromVisualTree += (_, _) => TodoAppearance.Changed -= this.OnAppearanceChanged;
    }

    // ---------- completion ----------

    // Marks a bar action that is not a Button, so F6 and the arrows still reach it.
    private const string BarActionClass = "baraction";

    private const string KeyChipClass = "keychip";

    private void OnTextEntered(object? sender, TextInputEventArgs e)
    {
        // "- " or "[] " at the start of a line is the quick way to type a task: it becomes "[ ] ". Other text stays text.
        if (e.Text == " " && this.completion == null)
        {
            DocumentLine typedLine = this.Editor.Document.GetLineByOffset(this.Editor.CaretOffset);
            string lineText = this.Editor.Document.GetText(typedLine);
            int indent = lineText.Length - lineText.TrimStart().Length;
            int column = this.Editor.CaretOffset - typedLine.Offset;
            int quick = column == indent + 2 && lineText.AsSpan(indent).StartsWith("- ") ? 2
                : column == indent + 3 && lineText.AsSpan(indent).StartsWith("[] ") ? 3 : 0;
            if (quick > 0)
            {
                this.Editor.Document.Replace(typedLine.Offset + indent, quick, "[ ] ");
                this.Editor.CaretOffset = typedLine.Offset + indent + 4;
                return;
            }
        }

        // Nothing opens by itself over the phone's notes: a list there would also take Return.
        if (this.IsNotes || this.viewModel == null || this.completion != null || e.Text is not { Length: 1 } typed || typed is not ("@" or "#" or " " or "["))
        {
            return;
        }

        DocumentLine line = this.Editor.Document.GetLineByOffset(this.Editor.CaretOffset);
        string text = this.Editor.Document.GetText(line);
        int caret = this.Editor.CaretOffset - line.Offset;
        TodoDocument doc = this.viewModel.Document;
        (int Start, IReadOnlyList<TodoSuggestion> Items)? offer =
            TodoCompletion.SuggestLink(doc, text, caret, this.SiblingSheets(), this.HeadingsOf)
            ?? (typed == "[" ? null : TodoCompletion.Suggest(doc, text, caret, this.viewModel.Now));
        if (offer is not { } found)
        {
            return;
        }

        bool dates = found.Items.All(static i => TodoPlanning.ParseIso(i.Insert) != null);
        CompletionWindow window = new(this.Editor.TextArea)
        {
            StartOffset = line.Offset + found.Start,
            CloseWhenCaretAtBeginning = true,
            CloseAutomatically = true,
            MinWidth = 240,
        };
        foreach (TodoSuggestion item in found.Items)
        {
            window.CompletionList.CompletionData.Add(new Suggestion(item, null));
        }

        if (dates)
        {
            int lineIndex = line.LineNumber - 1;
            window.CompletionList.CompletionData.Add(new Suggestion(new TodoSuggestion(string.Empty, ViewStrings.Suggest_Calendar, ViewStrings.Suggest_PickDay), () => this.ShowDuePicker(lineIndex)));
        }

        window.Closed += (_, _) => this.completion = null;
        this.completion = window;
        window.Show();
    }

    // Sheets in the same folder, by the name a link uses (no extension); this sheet is left out.
    private IReadOnlyList<string> SiblingSheets()
    {
        string? path = this.viewModel?.FilePath;
        string? folder = path == null ? null : System.IO.Path.GetDirectoryName(path);
        if (folder == null || !System.IO.Directory.Exists(folder))
        {
            return [];
        }

        return System.IO.Directory.EnumerateFiles(folder)
            .Where(f => !string.Equals(f, path, StringComparison.OrdinalIgnoreCase) && TodoLinks.Extensions.Any(x => f.EndsWith(x, StringComparison.OrdinalIgnoreCase)) && !f.Contains(".archive.", StringComparison.OrdinalIgnoreCase))
            .Select(static f => System.IO.Path.GetFileName(f))
            .Select(static n => n.EndsWith(".todo.txt", StringComparison.OrdinalIgnoreCase) ? n[..^9] : System.IO.Path.GetFileNameWithoutExtension(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(static n => n, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private IReadOnlyList<string> HeadingsOf(string sheet)
    {
        string? folder = this.viewModel?.FilePath is { } path ? System.IO.Path.GetDirectoryName(path) : null;
        string? file = folder == null ? null : TodoLinks.Extensions.Select(x => System.IO.Path.Combine(folder, sheet + x)).FirstOrDefault(System.IO.File.Exists);
        if (file == null)
        {
            return [];
        }

        try
        {
            return TodoParser.Parse(System.IO.File.ReadAllText(file)).Sections.Select(static s => s.Name.Trim()).ToList();
        }
        catch (System.IO.IOException)
        {
            return [];
        }
    }

    // A calendar under the line; picking a day writes "-> yyyy-mm-dd" on the task, Clear removes its due date.
    private void ShowDuePicker(int lineIndex)
    {
        if (this.viewModel == null)
        {
            return;
        }

        this.viewModel.SetText(this.Editor.Text);
        if (lineIndex >= this.viewModel.Document.LineInfo.Count || this.viewModel.Document.LineInfo[lineIndex] is not { Kind: TodoLineKind.Task, Task: { } task })
        {
            return;
        }

        DateTime? current = task.Due != null && DateTime.TryParseExact(task.Due, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out DateTime d) ? d : null;
        Calendar calendar = new() { SelectionMode = CalendarSelectionMode.SingleDate, DisplayDate = current ?? this.viewModel.Now.Date, SelectedDate = current, IsTodayHighlighted = true };
        Button clear = new() { Content = ViewStrings.Due_Clear, IsEnabled = task.Due != null, HorizontalAlignment = HorizontalAlignment.Stretch };
        Flyout flyout = new() { Placement = PlacementMode.Pointer, Content = new StackPanel { Spacing = 6, Children = { calendar, clear } } };

        void Write(string? due)
        {
            flyout.Hide();
            TodoDocument doc = this.viewModel!.Document;
            string text = due == null
                ? TodoEdits.RemoveMarkers(task.Text, static m => m.Type == TodoMarkerType.Due || (m.Type == TodoMarkerType.Tag && string.Equals(m.Name, "due", StringComparison.OrdinalIgnoreCase)))
                : TodoEdits.SetDue(task.Text.TrimEnd(), due);
            this.ApplyLines(TodoEdits.SetText(doc.Lines, task.Line, text), task.Line);
            this.Editor.TextArea.Focus();
            this.viewModel.Status = TodoWorkspaceViewModel.Undoable(due == null ? ViewStrings.Due_Removed : Fmt(ViewStrings.Due_Set, due));
        }

        calendar.SelectedDatesChanged += (_, _) =>
        {
            if (calendar.SelectedDate is { } picked)
            {
                Write(picked.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
            }
        };
        clear.Click += (_, _) => Write(null);

        // Under the line, so the calendar does not cover the task it dates.
        TextView view = this.Editor.TextArea.TextView;
        Point at = view.GetVisualPosition(new TextViewPosition(lineIndex + 1, 1), VisualYPosition.LineBottom) - view.ScrollOffset;
        flyout.Placement = PlacementMode.AnchorAndGravity;
        flyout.PlacementAnchor = PopupAnchor.TopLeft;
        flyout.PlacementGravity = PopupGravity.BottomRight;
        flyout.HorizontalOffset = at.X;
        flyout.VerticalOffset = at.Y;
        flyout.PlacementAnchor = PopupAnchor.TopLeft;
        flyout.ShowAt(view);
    }
    private sealed class Suggestion(TodoSuggestion item, Action? pick) : ICompletionData
    {
        public IImage? Image => null;

        // The list filters on what was typed: "fri" finds friday, which inserts its date.
        public string Text => item.Label;

        public object Content => new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = item.Label, FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = item.Detail, Opacity = 0.6, FontSize = 11, VerticalAlignment = VerticalAlignment.Center },
            },
        };

        public object? Description => null;

        public double Priority => 0;

        public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs)
        {
            // "calendar…" drops what was typed after the arrow and opens the picker instead.
            if (pick != null)
            {
                textArea.Document.Remove(completionSegment);
                Dispatcher.UIThread.Post(pick, DispatcherPriority.Background);
                return;
            }

            // A link already closes itself (]] in the insert); a tag waiting for its value keeps the caret after the =.
            if (item.Insert.EndsWith("]]", StringComparison.Ordinal) || !item.Label.StartsWith('@') && !item.Label.StartsWith('#') && TodoPlanning.ParseIso(item.Insert) == null)
            {
                textArea.Document.Replace(completionSegment, item.Insert);
                return;
            }

            // A tag waiting for its value (@every=) keeps the caret right after the =.
            string insert = item.Insert.EndsWith('=') ? item.Insert : item.Insert + " ";
            int end = completionSegment.EndOffset;

            // At the end of a line a date closes the task: no trailing space to leave in the file.
            DocumentLine at = textArea.Document.GetLineByOffset(end);
            if (end == at.EndOffset && TodoPlanning.ParseIso(item.Insert) != null)
            {
                insert = insert.TrimEnd();
            }

            if (end < textArea.Document.TextLength && textArea.Document.GetCharAt(end) == ' ' && insert.EndsWith(' '))
            {
                insert = insert[..^1];
            }

            textArea.Document.Replace(completionSegment, insert);

            // A task has one category: the one just chosen replaces any other on the line.
            if (item.Insert.StartsWith("@@", StringComparison.Ordinal))
            {
                DocumentLine line = textArea.Document.GetLineByOffset(completionSegment.Offset);
                int kept = completionSegment.Offset - line.Offset;
                foreach (System.Text.RegularExpressions.Match old in System.Text.RegularExpressions.Regex.Matches(textArea.Document.GetText(line), @"(?<= |^)@@[\p{L}\p{N}_.-]+ ?").Reverse())
                {
                    if (old.Index != kept)
                    {
                        textArea.Document.Remove(line.Offset + old.Index, old.Length);
                    }
                }
            }
        }
    }

    // ---------- selection toolbar ----------

    private void ScheduleSelectionBar()
    {
        this.selectionTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) =>
        {
            this.selectionTimer!.Stop();
            this.UpdateSelectionBar();
            this.UpdateSelectionCount();
        });
        this.selectionTimer.Stop();
        this.selectionTimer.Start();
    }

    private void HideSelectionBar()
    {
        if (this.selectionBar != null)
        {
            // Closing the bar that had the keys would leave them nowhere: they go back to the text.
            bool hadFocus = this.selectionBar.Child?.IsKeyboardFocusWithin == true;
            this.selectionBar.IsOpen = false;
            if (hadFocus)
            {
                this.FocusEditor();
            }
        }
    }

    private (int Line, int Start, int End, int EndLine)? SelectionSpan()
    {
        if (this.Editor.SelectionLength == 0)
        {
            return null;
        }

        TextDocument document = this.Editor.Document;
        int from = this.Editor.SelectionStart;
        int to = from + this.Editor.SelectionLength;
        DocumentLine first = document.GetLineByOffset(from);
        DocumentLine last = document.GetLineByOffset(to);

        // A selection that ends at the start of the next line, or before its words (Home stops after the box), belongs to the line before.
        string lastText = document.GetText(last);
        int lastWords = lastText.Length - lastText.TrimStart().Length + (lastText.TrimStart().StartsWith('[') ? 4 : 0);
        if (last.LineNumber > first.LineNumber && to - last.Offset <= lastWords)
        {
            last = last.PreviousLine;
        }

        return (first.LineNumber - 1, from - first.Offset, last.LineNumber == first.LineNumber ? to - first.Offset : int.MaxValue, last.LineNumber - 1);
    }

    private void UpdateSelectionBar()
    {
        if (this.viewModel == null || this.IsNotes || this.completion != null || this.popupsPaused || !this.IsEffectivelyVisible || this.SelectionSpan() is not { } span || this.viewModel.ShowRaw)
        {
            this.HideSelectionBar();
            return;
        }

        this.viewModel.SetText(this.Editor.Text);
        TodoDocument doc = this.viewModel.Document;
        if (span.Line >= doc.Lines.Count)
        {
            this.HideSelectionBar();
            return;
        }

        IReadOnlyList<TodoSelectionAction> actions = TodoSelection.Available(doc, span.Line, span.Start, span.End, span.EndLine, this.viewModel.Now);
        int bulkTasks = span.EndLine != span.Line ? this.SelectedTaskLines().Count : 0;
        if (actions.Count == 0 && bulkTasks == 0)
        {
            this.HideSelectionBar();
            return;
        }

        TextView view = this.Editor.TextArea.TextView;
        DocumentLine line = this.Editor.Document.GetLineByNumber(span.Line + 1);
        Point top = view.GetVisualPosition(new TextViewPosition(span.Line + 1, Math.Min(span.Start, line.Length) + 1), VisualYPosition.LineTop) - view.ScrollOffset;
        Rect placement = new(Math.Max(0, top.X - 4), top.Y - 4, 1, 1);

        // Several lines with tasks among them: the same bar as for selected board cards, acting on those tasks.
        if (bulkTasks > 0)
        {
            string bulkKey = "bulk|" + bulkTasks;
            if (this.selectionBar is { IsOpen: true } && bulkKey == this.selectionBarKey)
            {
                this.selectionBar.PlacementRect = placement;
                return;
            }

            this.selectionBarKey = bulkKey;
            this.selectionBar ??= new Popup
            {
                PlacementTarget = view,
                Placement = PlacementMode.AnchorAndGravity,
                PlacementAnchor = PopupAnchor.TopLeft,
                PlacementGravity = PopupGravity.TopRight,
                IsLightDismissEnabled = false,
                OverlayInputPassThroughElement = this.Editor,
            };
            this.selectionBar.PlacementRect = placement;
            if (this.selectionBar.Parent == null)
            {
                ((ISetLogicalParent)this.selectionBar).SetParent(this);
            }

            SetBarChild(this.selectionBar, this.BulkPanel(this.selectionBar, Plural.Pick(bulkTasks, ViewStrings.Tasks_One, ViewStrings.Tasks_Other), this.SelectedTaskLines, () =>
            {
                this.HideSelectionBar();
                this.Editor.SelectionLength = 0;
                this.Editor.TextArea.Focus();
            }, closable: false));
            return;
        }

        // Rebuilding the bar under the pointer drops its hover and blinks it: when nothing it shows changed, it only moves.
        int convertible = actions.Contains(TodoSelectionAction.Tasks) ? TodoSelection.ConvertibleLines(doc, span.Line, span.EndLine) : 0;
        string key = string.Join(",", actions) + "|" + convertible;
        if (this.selectionBar is { IsOpen: true } && key == this.selectionBarKey)
        {
            this.selectionBar.PlacementRect = placement;
            return;
        }

        this.selectionBarKey = key;
        StackPanel row = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
        foreach ((TodoSelectionAction action, string label, string tip) in SelectionButtons.Where(b => actions.Contains(b.Action)))
        {
            // Converting a pasted list is the main thing a multi-line selection is for: one clear accent pill. It is a
            // Border, not a Button, because the theme's hover background would hide its white text.
            if (action == TodoSelectionAction.Tasks)
            {
                IBrush? normal = this.FindBrush("accent-brand-500");
                IBrush? hover = this.FindBrush("accent-brand-600") ?? normal;
                Border pill = new()
                {
                    Background = normal,
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 5),
                    Cursor = new Cursor(StandardCursorType.Hand),
                    [ToolTip.TipProperty] = tip,
                    [global::Avalonia.Automation.AutomationProperties.NameProperty] = label,
                    Child = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 6,
                        Children =
                        {
                            new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1.5), BorderBrush = Brushes.White, VerticalAlignment = VerticalAlignment.Center },
                            new TextBlock { Text = convertible == 1 ? ViewStrings.Sel_ConvertOne : Fmt(ViewStrings.Sel_ConvertMany, convertible), Foreground = Brushes.White, FontWeight = FontWeight.Bold, FontSize = 13, VerticalAlignment = VerticalAlignment.Center },
                        },
                    },
                };
                pill.PointerEntered += (_, _) => pill.Background = hover;
                pill.PointerExited += (_, _) => pill.Background = normal;
                pill.PointerReleased += (_, e) =>
                {
                    e.Handled = true;
                    this.ApplySelectionAction(action);
                };

                // F6 reaches it like the buttons beside it: Enter or Space applies it, and a ring shows where the keys are.
                pill.Classes.Add(BarActionClass);
                pill.BorderBrush = this.FindBrush("text-400");
                pill.GotFocus += (_, _) => pill.BorderThickness = new Thickness(2);
                pill.LostFocus += (_, _) => pill.BorderThickness = default;
                pill.KeyDown += (_, e) =>
                {
                    if (e.Key is Key.Enter or Key.Space)
                    {
                        e.Handled = true;
                        this.ApplySelectionAction(action);
                    }
                };
                pill.Tag = (Action)(() => this.ApplySelectionAction(action));
                row.Children.Add(pill);
                continue;
            }

            Button button = new()
            {
                Content = label,
                Focusable = false,
                Padding = new Thickness(8, 3),
                FontSize = 12,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                [ToolTip.TipProperty] = tip,
                [global::Avalonia.Automation.AutomationProperties.NameProperty] = label,
            };
            button.Click += (_, _) => this.ApplySelectionAction(action);
            row.Children.Add(button);
        }

        row.Children.Add(this.KeyChip("F6", ViewStrings.Bar_F6Tip));

        this.selectionBar ??= new Popup
        {
            PlacementTarget = view,
            Placement = PlacementMode.AnchorAndGravity,
            PlacementAnchor = PopupAnchor.TopLeft,
            PlacementGravity = PopupGravity.TopRight,
            IsLightDismissEnabled = false,
            OverlayInputPassThroughElement = this.Editor,
        };
        this.selectionBar.PlacementRect = placement;
        this.selectionBar.Child = new Border
        {
            Background = this.FindBrush("fill-100"),
            BorderBrush = this.FindBrush("border-200"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(3),
            BoxShadow = new BoxShadows(new BoxShadow { OffsetY = 2, Blur = 8, Color = Color.FromArgb(0x33, 0, 0, 0) }),
            Child = row,
            [ToolTip.TipProperty] = ViewStrings.Bar_F6BarTip,
        };
        if (this.selectionBar.Parent == null)
        {
            ((ISetLogicalParent)this.selectionBar).SetParent(this);
        }

        this.selectionBar.IsOpen = true;

        // Said where the eyes go next, since a bar that appears under the selection looks mouse-only.
        this.viewModel.ContextHint = ViewStrings.Bar_F6Hint;
    }

    // A keycap like the ones menus show beside their items: says which key reaches a bar, or applies one of its actions.
    private Border KeyChip(string key, string? tip = null) => new()
    {
        Classes = { KeyChipClass },
        BorderBrush = this.FindBrush("border-200"),
        Background = this.FindBrush("fill-200"),
        BorderThickness = new Thickness(1, 1, 1, 2),
        CornerRadius = new CornerRadius(4),
        Padding = new Thickness(5, 0),
        Margin = new Thickness(4, 0, 2, 0),
        MinWidth = 18,
        VerticalAlignment = VerticalAlignment.Center,
        [ToolTip.TipProperty] = tip,
        Child = new TextBlock
        {
            Text = key,
            FontSize = 11,
            FontWeight = FontWeight.Bold,
            Foreground = this.FindBrush("text-200"),
            HorizontalAlignment = HorizontalAlignment.Center,
        },
    };

    private void ApplySelectionAction(TodoSelectionAction action)
    {
        if (this.viewModel == null || this.SelectionSpan() is not { } span)
        {
            return;
        }

        this.viewModel.SetText(this.Editor.Text);
        List<string> lines = TodoSelection.Apply(this.viewModel.Document, action, span.Line, span.Start, span.End, span.EndLine, this.viewModel.Now);
        this.HideSelectionBar();
        this.Editor.SelectionLength = 0;
        this.ApplyLines(lines, action == TodoSelectionAction.Subtask ? span.Line + 1 : span.EndLine);
        this.Editor.TextArea.Focus();
        this.viewModel.Status = action switch
        {
            TodoSelectionAction.Category => TodoWorkspaceViewModel.Undoable(ViewStrings.Status_Sel_Category),
            TodoSelectionAction.Tag => TodoWorkspaceViewModel.Undoable(ViewStrings.Status_Sel_Tag),
            TodoSelectionAction.Person => TodoWorkspaceViewModel.Undoable(ViewStrings.Status_Sel_Person),
            TodoSelectionAction.Due => TodoWorkspaceViewModel.Undoable(ViewStrings.Status_Sel_Due),
            TodoSelectionAction.Subtask => TodoWorkspaceViewModel.Undoable(ViewStrings.Status_Sel_Subtask),
            TodoSelectionAction.Literal => TodoWorkspaceViewModel.Undoable(ViewStrings.Status_Sel_Literal),
            TodoSelectionAction.Heading => TodoWorkspaceViewModel.Undoable(ViewStrings.Status_Sel_Heading),
            _ => TodoWorkspaceViewModel.Undoable(ViewStrings.Status_Sel_Tasks),
        };
    }

    private IBrush? FindBrush(string key) =>
        this.TryFindResource(key, this.ActualThemeVariant, out object? value) ? value switch
        {
            IBrush brush => brush,
            Color color => new SolidColorBrush(color),
            _ => null,
        } : null;

    // ---------- drag and drop ----------

    private readonly DropMarker dropMarker = new();

    // A task is dragged by its box with its subtasks; other lines (a heading by its #, a selection of whole lines) as they are.
    private (TodoTask? Task, int From, int To, Point Start, Action Click)? press;

    private bool dragging;

    private void BeginBoxPress(PointerPressedEventArgs e, TodoTask task, Action click)
    {
        this.press = (task, task.Line, task.End, e.GetPosition(this.Editor.TextArea.TextView), click);
        this.dragging = false;
        e.Pointer.Capture(this.Editor.TextArea.TextView);
    }

    // Left edge of a 0-based column of a 0-based line, in the text view's coordinates.
    private double ColumnLeft(int lineIndex, int column)
    {
        TextView view = this.Editor.TextArea.TextView;
        return view.GetVisualPosition(new TextViewPosition(lineIndex + 1, column + 1), VisualYPosition.LineTop).X - view.ScrollOffset.X;
    }

    // The pressed lines' text: if the sheet changed under the drag (reloaded from disk), the drop gives up.
    private List<string>? pressedLines;

    private void BeginLinesPress(PointerPressedEventArgs e, int from, int to, Action click)
    {
        this.pressedLines = this.viewModel?.Document.Lines.Skip(from).Take(to - from).ToList();
        this.press = (null, from, to, e.GetPosition(this.Editor.TextArea.TextView), click);
        this.dragging = false;
        e.Pointer.Capture(this.Editor.TextArea.TextView);
    }

    // The whole lines a selection covers, when it starts at a line's text and ends at a line's end: those can be dragged.
    private (int From, int To)? SelectedWholeLines(int offset)
    {
        TextArea area = this.Editor.TextArea;
        if (area.Selection.IsEmpty || area.Selection.Segments.Count() != 1)
        {
            return null;
        }

        ISegment segment = area.Selection.SurroundingSegment;
        if (offset < segment.Offset || offset > segment.EndOffset)
        {
            return null;
        }

        TextDocument doc = this.Editor.Document;
        DocumentLine first = doc.GetLineByOffset(segment.Offset);
        DocumentLine last = doc.GetLineByOffset(segment.EndOffset);
        if (segment.EndOffset == last.Offset && last.LineNumber > first.LineNumber)
        {
            last = last.PreviousLine;
        }

        string firstText = doc.GetText(first);
        bool fromStart = segment.Offset - first.Offset <= firstText.Length - firstText.TrimStart().Length;
        bool toEnd = segment.EndOffset >= last.EndOffset;
        return fromStart && toEnd ? (first.LineNumber - 1, last.LineNumber) : null;
    }

    private (int Line, bool After)? DropTarget(Point point)
    {
        TextView view = this.Editor.TextArea.TextView;
        VisualLine? visual = view.GetVisualLineFromVisualTop(point.Y + view.ScrollOffset.Y);
        if (visual == null)
        {
            return null;
        }

        double middle = visual.VisualTop + (visual.Height / 2) - view.ScrollOffset.Y;
        return (visual.FirstDocumentLine.LineNumber - 1, point.Y > middle);
    }

    private void OnDragMoved(object? sender, PointerEventArgs e)
    {
        if (this.press is not { } pressed)
        {
            return;
        }

        TextView view = this.Editor.TextArea.TextView;
        Point point = e.GetPosition(view);
        if (!this.dragging && Math.Abs(point.Y - pressed.Start.Y) + Math.Abs(point.X - pressed.Start.X) < 6)
        {
            return;
        }

        this.dragging = true;
        view.Cursor = new Cursor(StandardCursorType.DragMove);
        e.Handled = true;

        // Over another sheet's tab: the drop moves the lines to that sheet, so no line marker here.
        if (this.SheetTabUnderPointer?.Invoke(e) is { } sheet)
        {
            this.dropMarker.Y = null;
            view.InvalidateLayer(KnownLayer.Selection);
            if (this.viewModel != null)
            {
                this.viewModel.Status = Fmt(ViewStrings.Status_DropToMove, sheet.SheetName);
                this.showingDropHint = true;
            }

            return;
        }

        this.ClearDropHint();

        if (this.DropTarget(point) is { } target && this.Editor.Document.LineCount >= target.Line + 1)
        {
            VisualLine? visual = view.GetVisualLine(target.Line + 1);
            this.dropMarker.Y = visual == null ? null : (target.After ? visual.VisualTop + visual.Height : visual.VisualTop) - view.ScrollOffset.Y;
            this.dropMarker.X = 8;
        }

        view.InvalidateLayer(KnownLayer.Selection);
    }

    private void OnDragReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (this.press is not { } pressed)
        {
            return;
        }

        e.Handled = true;
        bool dragged = this.dragging;
        (int Line, bool After)? target = this.DropTarget(e.GetPosition(this.Editor.TextArea.TextView));
        TodoWorkspaceViewModel? otherSheet = dragged ? this.SheetTabUnderPointer?.Invoke(e) : null;
        this.EndDrag();
        e.Pointer.Capture(null);
        if (!dragged)
        {
            pressed.Click();
            return;
        }

        if (otherSheet != null && this.viewModel != null)
        {
            this.viewModel.SetText(this.Editor.Text);
            this.MoveToSheet(pressed.Task, pressed.From, pressed.To, otherSheet);
            return;
        }

        if (this.viewModel == null || target is not { } drop)
        {
            return;
        }

        this.viewModel.SetText(this.Editor.Text);
        TodoDocument doc = this.viewModel.Document;
        List<string> lines;
        int line;
        if (pressed.Task == null)
        {
            if (this.pressedLines == null || !doc.Lines.Skip(pressed.From).Take(pressed.To - pressed.From).SequenceEqual(this.pressedLines))
            {
                return;
            }

            (lines, line) = TodoEdits.DropLines(doc, pressed.From, pressed.To, drop.Line, drop.After);
        }
        else if (pressed.From < doc.LineInfo.Count && doc.LineInfo[pressed.From] is { Kind: TodoLineKind.Task, Task: { } task })
        {
            (lines, line) = TodoEdits.DropBlock(doc, task, drop.Line, drop.After);
        }
        else
        {
            return;
        }

        if (line != pressed.From || !lines.SequenceEqual(doc.Lines))
        {
            this.ApplyLines(lines, line, int.MaxValue);
            this.viewModel.Status = TodoWorkspaceViewModel.Undoable(ViewStrings.Status_Moved);
        }

        this.Editor.TextArea.Focus();
    }

    // Host: the other open sheet whose tab is under the pointer during a drag (that tab marked); null clears the mark.
    public Func<PointerEventArgs?, TodoWorkspaceViewModel?>? SheetTabUnderPointer { get; set; }

    // The dragged task with its subtasks, or the dragged whole lines, leave this sheet for the other one's inbox. The other
    // sheet gets them first: a failure there leaves them here. Each sheet's Ctrl+Z puts back its own half.
    private void MoveToSheet(TodoTask? task, int from, int to, TodoWorkspaceViewModel target)
    {
        TodoDocument doc = this.viewModel!.Document;
        if (task != null)
        {
            if (from >= doc.LineInfo.Count || doc.LineInfo[from] is not { Kind: TodoLineKind.Task, Task: { } current })
            {
                return;
            }

            (from, to) = (current.Line, current.End);
        }
        else if (this.pressedLines == null || !doc.Lines.Skip(from).Take(to - from).SequenceEqual(this.pressedLines))
        {
            return;
        }

        List<string> block = [.. doc.Lines.Skip(from).Take(to - from)];
        if (block.All(TodoParser.IsBlank))
        {
            return;
        }

        target.ReceiveLines(block);
        this.ApplyLines(TodoEdits.RemoveBlock(doc.Lines, from, to), Math.Max(0, Math.Min(from, doc.Lines.Count - (to - from) - 1)), int.MaxValue);
        this.viewModel.Status = Fmt(ViewStrings.Status_MovedLinesToSheet, Plural.Pick(block.Count, ViewStrings.Lines_One, ViewStrings.Lines_Other), target.SheetName);
        this.Editor.TextArea.Focus();
    }

    // "Drop to move to …" while over another sheet's tab; it goes when the pointer leaves the tab or the drag ends.
    private bool showingDropHint;

    private void ClearDropHint()
    {
        if (this.showingDropHint && this.viewModel != null)
        {
            this.viewModel.Status = string.Empty;
        }

        this.showingDropHint = false;
    }

    private void EndDrag()
    {
        this.ClearDropHint();
        this.SheetTabUnderPointer?.Invoke(null);
        this.press = null;
        this.dragging = false;
        this.dropMarker.Y = null;
        TextView view = this.Editor.TextArea.TextView;
        view.Cursor = null;
        view.InvalidateLayer(KnownLayer.Selection);
    }

    // The line where a dragged task will land.
    private sealed class DropMarker : IBackgroundRenderer
    {
        private static readonly IBrush Brush = new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB));

        public double? Y { get; set; }

        public double X { get; set; }

        public KnownLayer Layer => KnownLayer.Selection;

        public void Draw(TextView textView, DrawingContext drawingContext)
        {
            if (this.Y is { } y)
            {
                drawingContext.DrawRectangle(Brush, null, new Rect(this.X, y - 1, Math.Max(0, textView.Bounds.Width - this.X - 8), 2), 1, 1);
                drawingContext.DrawEllipse(Brush, null, new Point(this.X, y), 4, 4);
            }
        }
    }

    // ---------- appearance ----------

    private void OnAppearanceChanged(object? sender, EventArgs e) => Dispatcher.UIThread.Post(this.ApplyAppearance);

    private bool notesLook;

    private void ApplyAppearance()
    {
        double size = this.IsNotes ? Math.Round(NotesFontSize * TodoAppearance.FontSize / TodoAppearance.DefaultFontSize) : TodoAppearance.FontSize;
        bool resized = this.Editor.FontSize != size && this.IsNotes == this.notesLook;
        this.notesLook = this.IsNotes;
        this.Editor.FontSize = size;
        this.Editor.FontFamily = this.IsNotes ? global::Avalonia.Media.FontFamily.Default : new global::Avalonia.Media.FontFamily(TodoAppearance.Font);
        this.Editor.WordWrap = this.IsNotes || TodoAppearance.WordWrap;
        this.UpdateWrapPart();
        this.Editor.HorizontalScrollBarVisibility = this.Editor.WordWrap ? global::Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled : global::Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;

        // Badges are built once per visual line: drop them so they come back at the new size and colours.
        this.Editor.TextArea.TextView.Redraw();
        if (this.viewModel != null && resized)
        {
            this.viewModel.Status = Fmt(TodoAppearance.FontSize == TodoAppearance.DefaultFontSize ? ViewStrings.Status_TextSize : ViewStrings.Status_TextSizeReset, TodoAppearance.FontSize);
        }
    }
}