namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using Devolutions.Todomark.Views.Resources;
using static Devolutions.Todomark.Views.ViewText;
using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Input;
using global::Avalonia.Layout;
using global::Avalonia.Media;
using global::Avalonia.Threading;

// Find and replace in the sheet (Ctrl+H), as in a code editor: a bar over the top right of the list. Ctrl+F stays the
// sheet filter in the title bar. Replace all is one edit, so one Ctrl+Z puts every match back.
public partial class TodoWorkspaceView
{
    private Border? findBar;

    private TextBox? findBox;

    private TextBox? replaceBox;

    private CheckBox? matchCase;

    private TextBlock? findCount;

    private void ShowFindReplace()
    {
        if (this.viewModel == null)
        {
            return;
        }

        this.viewModel.CurrentView = TodoWorkspaceViewModel.ListKey;
        this.findBar ??= this.BuildFindBar();
        this.findBar.IsVisible = true;

        // The selected words, when they sit on one line, are what one usually wants to find.
        string selected = this.Editor.SelectedText;
        if (selected.Length > 0 && !selected.Contains('\n', StringComparison.Ordinal))
        {
            this.findBox!.Text = selected;
        }

        this.UpdateFindCount();
        Dispatcher.UIThread.Post(() =>
        {
            this.findBox!.Focus();
            this.findBox.SelectAll();
        }, DispatcherPriority.Input);
    }

    private void HideFindReplace()
    {
        if (this.findBar is { IsVisible: true })
        {
            this.findBar.IsVisible = false;
            this.Editor.TextArea.Focus();
        }
    }

    private Border BuildFindBar()
    {
        this.findBox = new TextBox { Classes = { "field" }, PlaceholderText = ViewStrings.Find_Find, Width = 220, [global::Avalonia.Automation.AutomationProperties.NameProperty] = ViewStrings.Find_Find };
        this.replaceBox = new TextBox { Classes = { "field" }, PlaceholderText = ViewStrings.Find_ReplaceWith, Width = 220, [global::Avalonia.Automation.AutomationProperties.NameProperty] = ViewStrings.Find_ReplaceWith };
        this.matchCase = new CheckBox { Content = "Aa", [ToolTip.TipProperty] = ViewStrings.Find_MatchCase, [global::Avalonia.Automation.AutomationProperties.NameProperty] = ViewStrings.Find_MatchCase, MinWidth = 0 };
        this.findCount = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, MinWidth = 64 };
        this.findBox.TextChanged += (_, _) => this.UpdateFindCount();
        this.matchCase.IsCheckedChanged += (_, _) => this.UpdateFindCount();
        this.findBox.KeyDown += (_, e) => this.OnFindBarKey(e, replacing: false);
        this.replaceBox.KeyDown += (_, e) => this.OnFindBarKey(e, replacing: true);

        Button previous = this.FindBarButton("↑", ViewStrings.Find_Previous, () => this.FindNext(backwards: true));
        Button next = this.FindBarButton("↓", ViewStrings.Find_Next, () => this.FindNext(backwards: false));
        Button replace = this.FindBarButton(ViewStrings.Find_Replace, ViewStrings.Find_Replace_Tip, this.ReplaceOne);
        Button all = this.FindBarButton(ViewStrings.Find_ReplaceAll, ViewStrings.Find_ReplaceAll_Tip, this.ReplaceAll);
        Button close = this.FindBarButton("✕", ViewStrings.Find_Close, this.HideFindReplace);

        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto,Auto,Auto,Auto"), RowDefinitions = new RowDefinitions("Auto,Auto"), RowSpacing = 6, ColumnSpacing = 4 };
        Add(grid, this.findBox, 0, 0);
        Add(grid, this.matchCase, 0, 1);
        Add(grid, this.findCount, 0, 2);
        Add(grid, previous, 0, 3);
        Add(grid, next, 0, 4);
        Add(grid, close, 0, 5);
        Add(grid, this.replaceBox, 1, 0);
        Add(grid, replace, 1, 1);
        Grid.SetColumnSpan(replace, 2);
        Add(grid, all, 1, 3);
        Grid.SetColumnSpan(all, 3);

        Border bar = new()
        {
            Child = grid,
            Padding = new Thickness(10, 8),
            Margin = new Thickness(0, 6, 22, 0),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BoxShadow = new BoxShadows(new BoxShadow { OffsetY = 2, Blur = 8, Color = Color.FromArgb(0x33, 0, 0, 0) }),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            IsVisible = false,
        };
        BindToken(bar, Border.BorderBrushProperty, "border-200");
        BindToken(bar, Border.BackgroundProperty, "fill-100");
        BindToken(this.findCount, TextBlock.ForegroundProperty, "text-200");
        bar.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                this.HideFindReplace();
                e.Handled = true;
            }
        };

        // Over the list, in the editor's own cell.
        if (this.Editor.Parent is Grid host)
        {
            Grid.SetRow(bar, Grid.GetRow(this.Editor));
            host.Children.Add(bar);
        }

        return bar;
    }

    // The colour tokens are Colors in some themes and brushes in others; bound, they follow a theme switch too.
    private static void BindToken(Control control, AvaloniaProperty property, string key) =>
        control.Bind(property, control.GetResourceObservable(key, static v => v is Color c ? new SolidColorBrush(c) : v));

    private static void Add(Grid grid, Control control, int row, int column)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }

    private Button FindBarButton(string label, string tip, Action click)
    {
        Button button = new()
        {
            Content = label,
            Classes = { "ghost" },
            Padding = new Thickness(8, 4),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            [ToolTip.TipProperty] = tip,
            [global::Avalonia.Automation.AutomationProperties.NameProperty] = tip,
        };
        button.Click += (_, _) => click();
        return button;
    }

    private void OnFindBarKey(KeyEventArgs e, bool replacing)
    {
        if (e.Key == Key.Enter && e.KeyModifiers == (TodoKeys.Command | KeyModifiers.Alt))
        {
            this.ReplaceAll();
        }
        else if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.Shift)
        {
            this.FindNext(backwards: true);
        }
        else if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
        {
            if (replacing)
            {
                this.ReplaceOne();
            }
            else
            {
                this.FindNext(backwards: false);
            }
        }
        else if (e.Key == Key.Escape)
        {
            this.HideFindReplace();
        }
        else
        {
            return;
        }

        e.Handled = true;
    }

    private StringComparison Comparison => this.matchCase?.IsChecked == true ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    private string Needle => this.findBox?.Text ?? string.Empty;

    private List<int> Matches()
    {
        List<int> found = [];
        string needle = this.Needle;
        if (needle.Length == 0)
        {
            return found;
        }

        string text = this.Editor.Text;
        for (int at = text.IndexOf(needle, this.Comparison); at >= 0; at = text.IndexOf(needle, at + needle.Length, this.Comparison))
        {
            found.Add(at);
        }

        return found;
    }

    private void UpdateFindCount()
    {
        if (this.findCount == null)
        {
            return;
        }

        List<int> found = this.Matches();
        int current = found.IndexOf(this.Editor.SelectionStart);
        this.findCount.Text = this.Needle.Length == 0 ? string.Empty
            : found.Count == 0 ? ViewStrings.Find_NoResults
            : current >= 0 && this.Editor.SelectionLength == this.Needle.Length ? Fmt(ViewStrings.Find_Position, current + 1, found.Count)
            : Plural.Pick(found.Count, ViewStrings.Find_Matches_One, ViewStrings.Find_Matches_Other);
    }

    private void FindNext(bool backwards)
    {
        List<int> found = this.Matches();
        if (found.Count == 0)
        {
            this.UpdateFindCount();
            return;
        }

        // From the caret; past the match already selected, so Enter walks through them. Both ends wrap around.
        int from = this.Editor.SelectionStart;
        int start = this.SelectionIsMatch() ? from + 1 : from;
        int before = found.FindLastIndex(o => o < from);
        int after = found.FindIndex(o => o >= start);
        int at = backwards ? found[before >= 0 ? before : found.Count - 1] : found[after >= 0 ? after : 0];
        this.UnfoldAt(at);
        this.Editor.Select(at, this.Needle.Length);
        this.Editor.TextArea.Caret.BringCaretToView();
        this.UpdateFindCount();
    }

    private bool SelectionIsMatch()
    {
        string needle = this.Needle;
        return needle.Length > 0 && this.Editor.SelectionLength == needle.Length && string.Equals(this.Editor.SelectedText, needle, this.Comparison);
    }

    private void ReplaceOne()
    {
        if (this.SelectionIsMatch())
        {
            string with = this.replaceBox?.Text ?? string.Empty;
            int start = this.Editor.SelectionStart;
            this.Editor.Document.Replace(start, this.Editor.SelectionLength, with);
            this.Editor.Select(start + with.Length, 0);
        }

        this.FindNext(backwards: false);
    }

    private void ReplaceAll()
    {
        List<int> found = this.Matches();
        if (found.Count == 0 || this.viewModel == null)
        {
            this.UpdateFindCount();
            return;
        }

        string with = this.replaceBox?.Text ?? string.Empty;
        int length = this.Needle.Length;
        this.Editor.Document.BeginUpdate();
        try
        {
            // From the end, so the earlier offsets stay right.
            for (int i = found.Count - 1; i >= 0; i--)
            {
                this.Editor.Document.Replace(found[i], length, with);
            }
        }
        finally
        {
            this.Editor.Document.EndUpdate();
        }

        this.viewModel.Status = Plural.Pick(found.Count, ViewStrings.Status_Replaced_One, ViewStrings.Status_Replaced_Other);
        this.UpdateFindCount();
    }
}
