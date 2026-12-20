namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using Devolutions.Todomark.Views.Resources;
using static Devolutions.Todomark.Views.ViewText;
using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Controls.Shapes;
using global::Avalonia.Input;
using global::Avalonia.Interactivity;
using global::Avalonia.Layout;
using global::Avalonia.Media;
using global::Avalonia.Threading;
using global::Avalonia.VisualTree;

// The task panel: every field of the selected task (or tasks) in one place, beside the list or the board. It writes
// through the same edits as the menus and the selection bar, so the text stays the only truth: each change rewrites
// only the lines of the tasks it is for, and the lines it writes show at the bottom.
public sealed partial class TodoWorkspaceView
{
    private static readonly int[] PanelProgressSteps = [0, 25, 50, 75, 100];

    private readonly StackPanel panelFields = new() { Spacing = 14, Margin = new Thickness(16, 0, 16, 16) };

    private readonly TextBlock panelTitle = new() { Classes = { "eyebrow" }, VerticalAlignment = VerticalAlignment.Center };

    private readonly TextBlock panelLinesTitle = new() { FontSize = 12, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 6) };

    private readonly SelectableTextBlock panelLines = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };

    private Border? panelLinesBox;

    private Border? panelFooter;

    private Control? panelEmpty;

    private ScrollViewer? panelScroller;

    // The task lines the panel shows and edits, as line indexes of the current parse.
    private List<int> panelTargets = [];

    // The card the board last pointed at or focused, which the panel follows when no card is selected.
    private int panelBoardLine = -1;

    private bool panelQueued;

    private bool panelResizing;

    private double panelResizeStart;

    private double panelResizeWidth;

    private void InitTaskPanel()
    {
        Button close = new()
        {
            Classes = { "ghost" },
            Padding = new Thickness(5),
            Content = new TodoIcon { Kind = "close", Width = 14, Height = 14 },
            [ToolTip.TipProperty] = Fmt(ViewStrings.Panel_Close_Tip, PanelKeyText()),
            [global::Avalonia.Automation.AutomationProperties.NameProperty] = ViewStrings.Panel_Close_Name,
        };
        close.Click += (_, _) => TodoAppearance.SetTaskPanel(false);

        Grid head = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(16, 12, 10, 8) };
        head.Children.Add(this.panelTitle);
        Grid.SetColumn(close, 1);
        head.Children.Add(close);

        this.panelLines.FontFamily = TodoAppearance.Font;
        this.panelLinesBox = new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 6),
            MaxHeight = 110,
            Child = new ScrollViewer { Content = this.panelLines },
        };
        Border footer = this.panelFooter = new()
        {
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(16, 10, 16, 12),
            Child = new StackPanel { Children = { this.panelLinesTitle, this.panelLinesBox } },
        };

        this.panelEmpty = new TextBlock
        {
            Text = ViewStrings.Panel_Empty,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(16, 4, 16, 16),
            FontSize = 13,
        };
        this.panelScroller = new ScrollViewer { Content = this.panelFields, HorizontalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };

        Grid body = new() { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        body.Children.Add(head);
        Panel middle = new() { Children = { this.panelScroller, this.panelEmpty } };
        Grid.SetRow(middle, 1);
        body.Children.Add(middle);
        Grid.SetRow(footer, 2);
        body.Children.Add(footer);

        // The grip on the left edge: drag to resize, double-click for the default width. The width is saved on release.
        Border grip = new()
        {
            Width = 6,
            HorizontalAlignment = HorizontalAlignment.Left,
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.SizeWestEast),
            [ToolTip.TipProperty] = ViewStrings.Panel_Resize_Tip,
        };
        grip.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed)
            {
                if (e.ClickCount == 2)
                {
                    TodoAppearance.SetTaskPanelWidth(TodoAppearance.DefaultTaskPanelWidth);
                    e.Handled = true;
                    return;
                }

                this.panelResizing = true;
                this.panelResizeStart = e.GetPosition(this).X;
                this.panelResizeWidth = this.TaskPanelHost.Bounds.Width;
                e.Pointer.Capture(grip);
                e.Handled = true;
            }
        };
        grip.PointerMoved += (_, e) =>
        {
            if (this.panelResizing)
            {
                this.TaskPanelHost.Width = this.ClampPanelWidth(this.panelResizeWidth + (this.panelResizeStart - e.GetPosition(this).X));
            }
        };
        grip.PointerReleased += (_, e) =>
        {
            if (this.panelResizing)
            {
                this.panelResizing = false;
                e.Pointer.Capture(null);
                TodoAppearance.SetTaskPanelWidth(this.TaskPanelHost.Width);
            }
        };
        grip.PointerCaptureLost += (_, _) => this.panelResizing = false;

        this.TaskPanelHost.Child = new Panel { Children = { body, grip } };

        // A narrower window gives the panel back less room; a wider one lets it return to its saved width.
        this.SizeChanged += (_, _) =>
        {
            if (!this.panelResizing)
            {
                this.TaskPanelHost.Width = this.ClampPanelWidth(TodoAppearance.TaskPanelWidth);
            }
        };
        this.TaskPanelHost.Width = TodoAppearance.TaskPanelWidth;
        this.TaskPanelHost.ActualThemeVariantChanged += (_, _) => this.PaintPanelChrome(footer);
        this.PaintPanelChrome(footer);

        ToolTip.SetTip(this.PanelToggle, Fmt(WorkspaceStrings.Toolbar_Panel_Tip, PanelKeyText()));
        TodoAppearance.TaskPanelChanged += this.OnTaskPanelSetting;
        TodoAppearance.ViewsChanged += this.OnHiddenViewsSetting;
        this.DetachedFromVisualTree += (_, _) =>
        {
            TodoAppearance.TaskPanelChanged -= this.OnTaskPanelSetting;
            TodoAppearance.ViewsChanged -= this.OnHiddenViewsSetting;
        };
        this.AttachedToVisualTree += (_, _) =>
        {
            TodoAppearance.TaskPanelChanged -= this.OnTaskPanelSetting;
            TodoAppearance.TaskPanelChanged += this.OnTaskPanelSetting;
            TodoAppearance.ViewsChanged -= this.OnHiddenViewsSetting;
            TodoAppearance.ViewsChanged += this.OnHiddenViewsSetting;
            this.viewModel?.RefreshHiddenViews();
            this.OnTaskPanelSetting(null, EventArgs.Empty);
        };

        // Ctrl+I (Cmd+I) shows and hides it, from the list, the board or the panel itself.
        this.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.I && e.KeyModifiers == TodoKeys.Command)
            {
                TodoAppearance.SetTaskPanel(!TodoAppearance.TaskPanel);
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);

        this.Editor.TextArea.Caret.PositionChanged += (_, _) => this.QueueTaskPanel();
        this.Editor.TextArea.SelectionChanged += (_, _) => this.QueueTaskPanel();
        this.BoardScroller.AddHandler(PointerPressedEvent, (_, e) => this.FollowBoardCard(e.Source), RoutingStrategies.Tunnel, handledEventsToo: true);
        this.BoardScroller.AddHandler(GotFocusEvent, (_, e) => this.FollowBoardCard(e.Source), RoutingStrategies.Bubble, handledEventsToo: true);
        this.TaskViewScroller.AddHandler(PointerPressedEvent, (_, e) => this.FollowBoardCard(e.Source), RoutingStrategies.Tunnel, handledEventsToo: true);
        this.TaskViewScroller.AddHandler(GotFocusEvent, (_, e) => this.FollowBoardCard(e.Source), RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private static string PanelKeyText() => new KeyGesture(Key.I, TodoKeys.Command).ToString("p", CultureInfo.CurrentCulture);

    private void PaintPanelChrome(Border footer)
    {
        this.TaskPanelHost.Background = this.FindBrush("fill-200");
        this.TaskPanelHost.BorderBrush = this.FindBrush("border-200");
        footer.BorderBrush = this.FindBrush("border-200");
        footer.Background = this.FindBrush("fill-100");
        if (this.panelLinesBox != null)
        {
            this.panelLinesBox.Background = this.FindBrush("fill-300");
        }

        this.panelLinesTitle.Foreground = this.FindBrush("text-300");
        if (this.panelEmpty is TextBlock empty)
        {
            empty.Foreground = this.FindBrush("text-200");
        }
    }

    private double ClampPanelWidth(double width)
    {
        // On a phone the panel covers the sheet, as wide as the screen allows.
        if (this.IsCompact && this.Bounds.Width > 0)
        {
            return System.Math.Min(420, this.Bounds.Width);
        }

        // The list or the board keeps room to work: about 640 px for the views and the main area, plus the guide when it
        // shows beside the panel. Before the first layout the view has no width yet, and only the saved bounds apply.
        double guide = this.viewModel?.ShowGuide == true ? 320 : 0;
        double room = this.Bounds.Width > 0 ? this.Bounds.Width - 640 - guide : TodoAppearance.MaxTaskPanelWidth;
        double max = Math.Max(TodoAppearance.MinTaskPanelWidth, Math.Min(TodoAppearance.MaxTaskPanelWidth, room));
        return Math.Clamp(width, TodoAppearance.MinTaskPanelWidth, max);
    }

    private void OnHiddenViewsSetting(object? sender, EventArgs e) => this.viewModel?.RefreshHiddenViews();

    private void OnTaskPanelSetting(object? sender, EventArgs e)
    {
        if (!this.panelResizing)
        {
            this.TaskPanelHost.Width = this.ClampPanelWidth(TodoAppearance.TaskPanelWidth);
        }

        this.PanelToggle.IsChecked = TodoAppearance.TaskPanel;
        this.QueueTaskPanel();
    }

    private void OnPanelToggle(object? sender, RoutedEventArgs e) => TodoAppearance.SetTaskPanel(this.PanelToggle.IsChecked == true);

    private void OnTaskPanelViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TodoWorkspaceViewModel.Text) or nameof(TodoWorkspaceViewModel.CurrentView))
        {
            // The card picked on the board is not a row of the view now shown.
            if (e.PropertyName == nameof(TodoWorkspaceViewModel.CurrentView))
            {
                this.panelBoardLine = -1;
            }

            this.QueueTaskPanel();
        }
        else if (e.PropertyName == nameof(TodoWorkspaceViewModel.ShowGuide) && !this.panelResizing)
        {
            this.TaskPanelHost.Width = this.ClampPanelWidth(TodoAppearance.TaskPanelWidth);
        }
    }

    private void FollowBoardCard(object? source)
    {
        // A card on the board, or a row of a task view: a row of another sheet is left out, the panel edits this one.
        for (Visual? v = source as Visual; v != null && v != this.BoardScroller && v != this.TaskViewScroller; v = v.GetVisualParent())
        {
            if (v is StyledElement { DataContext: TodoRowViewModel { Owner: null } row })
            {
                this.panelBoardLine = row.Task.Line;
                this.QueueTaskPanel();
                return;
            }
        }
    }

    // Many things move the selection at once (a click moves the caret and the selection): one refresh for all of them.
    private void QueueTaskPanel()
    {
        if (this.panelQueued)
        {
            return;
        }

        this.panelQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            this.panelQueued = false;
            this.RefreshTaskPanel();
        }, DispatcherPriority.Background);
    }

    private List<int> PanelTargets(TodoDocument doc)
    {
        bool IsTask(int i) => i >= 0 && i < doc.LineInfo.Count && doc.LineInfo[i].Kind == TodoLineKind.Task;
        if (this.viewModel!.IsListView)
        {
            if (this.SelectionSpan() is { } span && span.EndLine > span.Line)
            {
                return this.SelectedTaskLines();
            }

            int caret = this.Editor.TextArea.Caret.Line - 1;
            return IsTask(caret) ? [caret] : [];
        }

        if (this.viewModel.IsBoardView && this.boardSelection.Count > 0)
        {
            return [.. this.boardSelection.Where(IsTask).Order()];
        }

        return IsTask(this.panelBoardLine) ? [this.panelBoardLine] : [];
    }

    private void RefreshTaskPanel()
    {
        bool shown = TodoAppearance.TaskPanel && this.viewModel is { IsListView: true } or { IsBoardView: true } or { IsTaskView: true };
        this.TaskPanelHost.IsVisible = shown;
        if (!shown || this.viewModel == null)
        {
            return;
        }

        // While typing in the list the parse waits for a pause; its own change refreshes the panel after it. Forcing it
        // here would parse the whole sheet on every key.
        if (this.parsePending)
        {
            return;
        }

        if (this.viewModel.Document.Text != this.Editor.Text)
        {
            this.viewModel.SetText(this.Editor.Text);
        }

        TodoDocument doc = this.viewModel.Document;

        // The panel's own text box keeps what is being typed: a rebuild while it has the keys would undo the typing. After
        // Tab from one field to the next, the lines still show what the last field wrote; the rest follows when the keys
        // leave the panel.
        if (this.panelFields.IsKeyboardFocusWithin && this.TopLevelFocus() is TextBox)
        {
            this.panelLines.Text = string.Join("\n", this.panelTargets.Where(i => i < doc.Lines.Count).Select(i => doc.Lines[i].Trim()));
            return;
        }
        this.panelTargets = this.PanelTargets(doc);
        List<TodoTask> tasks = [.. this.panelTargets.Select(i => doc.LineInfo[i].Task).OfType<TodoTask>()];
        bool any = tasks.Count > 0;
        this.panelScroller!.IsVisible = any;
        this.panelEmpty!.IsVisible = !any;
        this.panelFooter!.IsVisible = any;
        this.panelFields.Children.Clear();
        if (!any)
        {
            this.panelTitle.Text = ViewStrings.Panel_Title_None;
            return;
        }

        bool one = tasks.Count == 1;
        TodoTask first = tasks[0];
        this.panelTitle.Text = one ? Fmt(ViewStrings.Panel_Title_One, first.Line + 1) : Fmt(ViewStrings.Panel_Title_Many, tasks.Count);
        this.panelLinesTitle.Text = one ? ViewStrings.Panel_Lines_One : Fmt(ViewStrings.Panel_Lines_Other, tasks.Count);
        this.panelLines.Text = string.Join("\n", this.panelTargets.Select(i => doc.Lines[i].Trim()));

        bool Same<T>(Func<TodoTask, T> value) => tasks.All(t => EqualityComparer<T>.Default.Equals(value(t), value(first)));

        if (one)
        {
            this.panelFields.Children.Add(this.PanelText(first.Title, string.Empty, ViewStrings.Panel_Title_Name, text =>
                text.Trim().Length > 0 && this.PanelUpdate(_ => new TodoUpdateRequest { Title = text.Trim() }, ViewStrings.Status_Panel_Title), big: true));
        }
        else
        {
            this.panelFields.Children.Add(new Border
            {
                Background = this.FindBrush("fill-100"),
                BorderBrush = this.FindBrush("border-200"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 8),
                Child = new TextBlock { Text = ViewStrings.Panel_Mixed, TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = this.FindBrush("text-200") },
            });
        }

        // Status: the sheet's own statuses, in its order.
        char? status = Same(t => t.Char) ? first.Char : null;
        this.panelFields.Children.Add(this.PanelField(ViewStrings.Panel_Status, null, this.PanelChips(doc.Statuses.Select(s =>
            (Label: s.Name, Code: "[" + s.Char + "]", Icon: (Control?)null, On: status == s.Char, Apply: (Action)(() => this.PanelBulk(TodoBulkAction.Status, s.Char.ToString())))))));

        int? priority = Same(t => t.Priority) ? first.Priority : null;
        this.panelFields.Children.Add(this.PanelField(ViewStrings.Panel_Priority, null, this.PanelChips(Enumerable.Range(0, 4).Select(level =>
            (Label: level switch { 3 => ViewStrings.Panel_Priority_High, 2 => ViewStrings.Panel_Priority_Medium, 1 => ViewStrings.Panel_Priority_Low, _ => ViewStrings.Panel_None },
             Code: level > 0 ? new string('!', level) : string.Empty,
             Icon: level > 0 ? this.PanelFlag(level) : null,
             On: priority == level,
             Apply: (Action)(() => this.PanelBulk(TodoBulkAction.Priority, level.ToString(CultureInfo.InvariantCulture))))))));

        // Colour: the same six as the board, with its keys. A task holds several, so each swatch is a switch, on when
        // every task has that colour.
        WrapPanel swatches = new() { ItemSpacing = 8, LineSpacing = 8 };
        for (int i = 0; i < TodoTaskStyle.Colors.Length; i++)
        {
            string key = TodoTaskStyle.Colors[i];
            bool on = tasks.All(t => TodoTaskStyle.HasColor(t, key));
            Button swatch = new()
            {
                Width = 26,
                Height = 26,
                MinHeight = 0,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(13),
                Background = TodoRowViewModel.BrushOf(key),
                BorderThickness = new Thickness(on ? 3 : 0),
                BorderBrush = this.FindBrush("text-400"),
                [ToolTip.TipProperty] = ColorName(key) + " (" + (i + 1) + ")",
                [global::Avalonia.Automation.AutomationProperties.NameProperty] = ColorName(key),
            };
            swatch.Click += (_, _) => this.PanelBulk(TodoBulkAction.Color, key);
            swatches.Children.Add(swatch);
        }

        Button noColor = this.PanelChip(ViewStrings.Panel_Color_None, null, null, tasks.All(static t => TodoTaskStyle.ColorsOf(t).Count == 0));
        noColor.Click += (_, _) => this.PanelBulk(TodoBulkAction.Color, TodoUpdate.None);
        swatches.Children.Add(noColor);
        this.panelFields.Children.Add(this.PanelField(ViewStrings.Panel_Color, null, swatches));

        // Progress: a bar, then the steps the board offers.
        bool progressSame = Same(TodoTaskStyle.Progress);
        int? progress = progressSame ? TodoTaskStyle.Progress(first) : null;
        StackPanel progressBox = new() { Spacing = 8 };
        progressBox.Children.Add(new ProgressBar
        {
            Minimum = 0,
            Maximum = 100,
            Value = progress ?? 0,
            Height = 6,
            MinHeight = 6,
            Foreground = this.FindBrush(progress == 100 ? "accent-success-500" : "accent-brand-500"),
            [ToolTip.TipProperty] = progress is { } p ? Fmt(ViewStrings.Pill_ProgressTip, p) : null,
        });
        progressBox.Children.Add(this.PanelChips(PanelProgressSteps.Select(step =>
            (Label: step.ToString(CultureInfo.InvariantCulture) + "%", Code: string.Empty, Icon: (Control?)null, On: progressSame && progress == step,
             Apply: (Action)(() => this.PanelBulk(TodoBulkAction.Progress, step.ToString(CultureInfo.InvariantCulture)))))
            .Append((Label: ViewStrings.Panel_Progress_None, Code: string.Empty, Icon: (Control?)null, On: progressSame && progress == null,
             Apply: (Action)(() => this.PanelBulk(TodoBulkAction.Progress, TodoUpdate.None))))));
        this.panelFields.Children.Add(this.PanelField(ViewStrings.Panel_Progress, progressSame ? null : ViewStrings.Panel_MixedShort, progressBox));

        // Due and estimate side by side; a word works for the due date as everywhere else (friday, next week).
        Grid two = new() { ColumnDefinitions = new ColumnDefinitions("*,12,*") };
        Control due = this.PanelField(ViewStrings.Panel_Due, null, this.DueBox(Same(t => t.Due) ? first.Due : null, tasks.Any(static t => t.Due != null), this.PanelText(Same(t => t.Due) ? first.Due ?? string.Empty : string.Empty, Same(t => t.Due) ? ViewStrings.Panel_Due_Placeholder : ViewStrings.Panel_MixedShort, ViewStrings.Panel_Due, text =>
        {
            if (text.Trim().Length == 0)
            {
                return this.PanelUpdate(_ => new TodoUpdateRequest { Due = TodoUpdate.None }, ViewStrings.Status_Panel_Due);
            }

            if (this.PanelBulk(TodoBulkAction.Due, text.Trim()))
            {
                return true;
            }

            this.viewModel.Status = ViewStrings.Bulk_BadDate;
            return false;
        })));
        Control estimate = this.PanelField(ViewStrings.Panel_Estimate, null, this.PanelText(Same(EstimateOf) ? EstimateOf(first) : string.Empty, Same(EstimateOf) ? "30m, 2h, 1.5d" : ViewStrings.Panel_MixedShort, ViewStrings.Panel_Estimate, text =>
        {
            string value = text.Trim().TrimStart('~');
            if (value.Length > 0 && !TodoParser.IsEstimateValue(value))
            {
                this.viewModel.Status = ViewStrings.Panel_BadEstimate;
                return false;
            }

            return this.PanelUpdate(_ => new TodoUpdateRequest { Estimate = value }, ViewStrings.Status_Panel_Estimate);
        }));
        two.Children.Add(due);
        Grid.SetColumn(estimate, 2);
        two.Children.Add(estimate);
        this.panelFields.Children.Add(two);

        this.panelFields.Children.Add(this.PanelField(ViewStrings.Panel_Category, null, this.PanelText(Same(t => t.Category) ? first.Category ?? string.Empty : string.Empty, Same(t => t.Category) ? ViewStrings.Panel_None : ViewStrings.Panel_MixedShort, ViewStrings.Panel_Category, text =>
            this.PanelUpdate(_ => new TodoUpdateRequest { Category = text.Trim().TrimStart('@').Length == 0 ? TodoUpdate.None : text.Trim().TrimStart('@') }, ViewStrings.Status_Panel_Category))));

        // People and tags show what every task shares; a name taken out goes from all of them, a name added goes on all.
        List<string> people = [.. PeopleOf(first).Where(n => tasks.All(t => PeopleOf(t).Contains(n, StringComparer.OrdinalIgnoreCase)))];
        this.panelFields.Children.Add(this.PanelField(ViewStrings.Panel_People, ViewStrings.Panel_SpacesHint, this.PanelText(string.Join(' ', people), string.Empty, ViewStrings.Panel_People, text =>
        {
            List<string> wanted = [.. text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static n => TodoCompletion.ToName(n.TrimStart('#'))).Where(static n => n.Length > 0)];
            bool written = this.PanelUpdate(_ => new TodoUpdateRequest
            {
                RemovePeople = [.. people.Where(n => !wanted.Contains(n, StringComparer.OrdinalIgnoreCase))],
                AddPeople = [.. wanted.Where(n => !people.Contains(n, StringComparer.OrdinalIgnoreCase))],
            }, ViewStrings.Status_Panel_People);
            people = written ? wanted : people;
            return written;
        })));

        List<string> tags = [.. TagsOf(first).Where(n => tasks.All(t => TagsOf(t).Contains(n, StringComparer.OrdinalIgnoreCase)))];
        this.panelFields.Children.Add(this.PanelField(ViewStrings.Panel_Tags, ViewStrings.Panel_SpacesHint, this.PanelText(string.Join(' ', tags), string.Empty, ViewStrings.Panel_Tags, text =>
        {
            List<string> wanted = [.. text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static n => TodoCompletion.ToName(n.TrimStart('@'))).Where(static n => n.Length > 0)];
            bool written = this.PanelUpdate(_ => new TodoUpdateRequest
            {
                RemoveTags = [.. tags.Where(n => !wanted.Contains(n, StringComparer.OrdinalIgnoreCase))],
                AddTags = [.. wanted.Where(n => !tags.Contains(n, StringComparer.OrdinalIgnoreCase))],
            }, ViewStrings.Status_Panel_Tags);
            tags = written ? wanted : tags;
            return written;
        })));
    }

    private IInputElement? TopLevelFocus() => TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();

    // ~2h as typed, without its ~; an estimate written as @estimate=2h shows the same way.
    private static string EstimateOf(TodoTask task) =>
        task.Markers.FirstOrDefault(static m => m.Type == TodoMarkerType.Estimate)?.Raw.TrimStart('~')
        ?? task.Markers.FirstOrDefault(static m => m.Type == TodoMarkerType.Tag && string.Equals(m.Name, "estimate", StringComparison.OrdinalIgnoreCase))?.Value
        ?? string.Empty;

    private static List<string> PeopleOf(TodoTask task) => [.. task.People.Select(static m => (m.Type == TodoMarkerType.Person ? m.Name : m.Value) ?? string.Empty).Where(static n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];

    // Plain tags only (@spec): a tag with a value is a field or a property, edited where it belongs.
    private static List<string> TagsOf(TodoTask task) => [.. task.Tags.Where(static m => string.IsNullOrEmpty(m.Value) && m.Name is { Length: > 0 }).Select(static m => m.Name!).Distinct(StringComparer.OrdinalIgnoreCase)];

    private Control PanelField(string label, string? hint, Control content)
    {
        StackPanel caption = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
        caption.Children.Add(new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = this.FindBrush("text-300") });
        if (hint != null)
        {
            caption.Children.Add(new TextBlock { Text = hint, FontSize = 12, Foreground = this.FindBrush("text-200") });
        }

        return new StackPanel { Spacing = 6, Children = { caption, content } };
    }

    private WrapPanel PanelChips(IEnumerable<(string Label, string Code, Control? Icon, bool On, Action Apply)> chips)
    {
        WrapPanel panel = new() { ItemSpacing = 6, LineSpacing = 6 };
        foreach ((string label, string code, Control? icon, bool on, Action apply) in chips)
        {
            Button chip = this.PanelChip(label, code, icon, on);
            chip.Click += (_, _) => apply();
            panel.Children.Add(chip);
        }

        return panel;
    }

    private Button PanelChip(string label, string? code, Control? icon, bool on)
    {
        StackPanel content = new() { Orientation = Orientation.Horizontal, Spacing = 5 };
        if (icon != null)
        {
            content.Children.Add(icon);
        }

        if (!string.IsNullOrEmpty(code) && icon == null)
        {
            content.Children.Add(new TextBlock { Text = code, FontFamily = TodoAppearance.Font, FontSize = 11, Foreground = this.FindBrush("text-200"), VerticalAlignment = VerticalAlignment.Center });
        }

        content.Children.Add(new TextBlock { Text = label, FontSize = 12, FontWeight = on ? FontWeight.SemiBold : FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center });
        if (!string.IsNullOrEmpty(code) && icon != null)
        {
            content.Children.Add(new TextBlock { Text = code, FontFamily = TodoAppearance.Font, FontSize = 11, Foreground = this.FindBrush("text-200"), VerticalAlignment = VerticalAlignment.Center });
        }

        return new Button
        {
            Content = content,
            Height = 28,
            MinHeight = 0,
            Padding = new Thickness(10, 0),
            CornerRadius = new CornerRadius(14),
            VerticalContentAlignment = VerticalAlignment.Center,
            BorderThickness = new Thickness(1),
            BorderBrush = this.FindBrush(on ? "accent-brand-500" : "border-300"),
            Background = this.FindBrush(on ? "accent-brand-100" : "fill-100"),
            Foreground = this.FindBrush(on ? "text-brand" : "text-400"),
            [global::Avalonia.Automation.AutomationProperties.NameProperty] = label,
        };
    }

    private Control PanelFlag(int level)
    {
        IBrush? color = this.FindBrush(level switch { 3 => "accent-danger-500", 2 => "accent-warning-500", _ => "text-brand" });
        return new Viewbox
        {
            Width = 12,
            Height = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new Canvas
            {
                Width = 16,
                Height = 16,
                Children =
                {
                    new Path { Data = Geometry.Parse("M3 1v14"), Stroke = color, StrokeThickness = 2 },
                    new Path { Data = Geometry.Parse("M4 2h9l-2 3.5 2 3.5H4z"), Fill = color },
                },
            },
        };
    }

    // A text field written on Enter or when it loses the keys; Escape puts back what it showed. The panel keeps its fields
    // while the keys stay in it, so after a commit what was written is the value the next edit starts from.
    // The due date's box keeps taking a word or a date; beside it, a calendar button offers the usual choices and a day to
    // pick, as the editor's menu does.
    private Grid DueBox(string? current, bool anyDue, TextBox box)
    {
        Button pick = new()
        {
            Classes = { "ghost" },
            Padding = new Thickness(6, 4),
            Margin = new Thickness(4, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Stretch,
            Content = new TodoIcon { Kind = "calendar", Width = 16, Height = 16 },
            [ToolTip.TipProperty] = WorkspaceStrings.Menu_Due_Pick,
            [global::Avalonia.Automation.AutomationProperties.NameProperty] = WorkspaceStrings.Menu_Due_Pick,
        };
        pick.Click += (_, _) =>
        {
            DateTime? day = DateTime.TryParseExact(current, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime d) ? d : null;
            global::Avalonia.Controls.Calendar calendar = new() { SelectionMode = CalendarSelectionMode.SingleDate, DisplayDate = day ?? this.viewModel?.Now.Date ?? DateTime.Today, SelectedDate = day, IsTodayHighlighted = true };
            StackPanel choices = new() { Spacing = 2 };
            Flyout flyout = new() { Placement = global::Avalonia.Controls.PlacementMode.BottomEdgeAlignedRight, Content = new StackPanel { Spacing = 6, Children = { choices, calendar } } };
            void Choice(string label, string value)
            {
                Button button = new() { Content = label, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Classes = { "ghost" } };
                button.Click += (_, _) =>
                {
                    flyout.Hide();
                    this.SetPanelDue(value);
                };
                choices.Children.Add(button);
            }

            foreach ((string word, Func<string> label) in DueChips)
            {
                Choice(label(), word);
            }

            if (anyDue)
            {
                Choice(WorkspaceStrings.Menu_Due_Clear, string.Empty);
            }

            calendar.SelectedDatesChanged += (_, _) =>
            {
                if (calendar.SelectedDate is { } picked)
                {
                    flyout.Hide();
                    this.SetPanelDue(picked.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                }
            };
            flyout.ShowAt(pick);
        };

        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        grid.Children.Add(box);
        Grid.SetColumn(pick, 1);
        grid.Children.Add(pick);
        return grid;
    }

    // Empty takes the due date off.
    private void SetPanelDue(string value)
    {
        if (value.Length == 0)
        {
            this.PanelUpdate(_ => new TodoUpdateRequest { Due = TodoUpdate.None }, ViewStrings.Status_Panel_Due);
        }
        else
        {
            this.PanelBulk(TodoBulkAction.Due, value);
        }

        this.FocusPanelSource();
    }

    private TextBox PanelText(string value, string placeholder, string name, Func<string, bool> commit, bool big = false)
    {
        TextBox box = new()
        {
            Text = value,
            PlaceholderText = placeholder,
            Classes = { "field" },
            FontSize = big ? 15 : 13,
            FontWeight = big ? FontWeight.SemiBold : FontWeight.Normal,
            TextWrapping = big ? TextWrapping.Wrap : TextWrapping.NoWrap,
            [global::Avalonia.Automation.AutomationProperties.NameProperty] = name,
        };
        void Commit()
        {
            string typed = box.Text ?? string.Empty;
            if (typed == value)
            {
                return;
            }

            if (commit(typed))
            {
                value = typed;
            }
            else
            {
                box.Text = value;
            }

            this.QueueTaskPanel();
        }

        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Commit();
                this.FocusPanelSource();
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                box.Text = value;
                this.FocusPanelSource();
            }
        };
        box.LostFocus += (_, _) => Commit();
        return box;
    }

    // Back to where the selection lives, so the next key works on the list or the board.
    private void FocusPanelSource()
    {
        if (this.viewModel?.IsListView == true)
        {
            this.Editor.TextArea.Focus();
        }
        else if (this.panelTargets.Count > 0)
        {
            this.FocusRowLater(this.panelTargets[0]);
        }

        this.QueueTaskPanel();
    }

    private bool PanelBulk(TodoBulkAction action, string value) => this.PanelEdit(() => this.ApplyBulk(action, value, [.. this.panelTargets]));

    private bool PanelUpdate(Func<TodoTask, TodoUpdateRequest> request, string said)
    {
        return this.PanelEdit(() =>
        {
            if (this.viewModel == null || TodoBulk.Update(this.viewModel.Document, this.panelTargets, request) is not { } edited)
            {
                return false;
            }

            int count = this.panelTargets.Count;
            this.ApplyLines(edited, this.panelTargets.Min());
            this.viewModel.Status = TodoWorkspaceViewModel.Undoable(Fmt(said, Plural.Pick(count, ViewStrings.Tasks_One, ViewStrings.Tasks_Other)));
            return true;
        });
    }

    // An edit moves the caret to the first task; in the list the selection the panel was showing comes back after it.
    private bool PanelEdit(Func<bool> apply)
    {
        if (this.viewModel == null || this.panelTargets.Count == 0)
        {
            return false;
        }

        (int Line, int Start, int End, int EndLine)? span = this.viewModel.IsListView ? this.SelectionSpan() : null;
        List<string> before = [.. this.viewModel.Document.Lines.Select(static l => l.TrimEnd('\r'))];
        HashSet<int> targets = [.. this.panelTargets];
        if (!apply())
        {
            return false;
        }

        string[] after = this.Editor.Text.Split('\n');
        bool inPlace = after.Length == before.Count && Enumerable.Range(0, before.Count).All(i => targets.Contains(i) || after[i].TrimEnd('\r') == before[i]);
        if (!inPlace)
        {
            this.panelTargets = [];
            this.panelBoardLine = -1;
            if (this.boardSelection.Count > 0)
            {
                this.ClearBoardSelection();
            }
        }

        if (inPlace && span is { } s && s.EndLine > s.Line)
        {
            AvaloniaEdit.Document.TextDocument document = this.Editor.Document;
            int start = document.GetLineByNumber(s.Line + 1).Offset;
            int end = document.GetLineByNumber(Math.Min(s.EndLine + 1, document.LineCount)).EndOffset;
            this.Editor.Select(start, end - start);
        }

        this.QueueTaskPanel();
        return true;
    }
}
