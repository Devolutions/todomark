namespace Devolutions.Todomark.Desktop;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Devolutions.Todomark.Desktop.Resources;
using Devolutions.Todomark.Views;
using Devolutions.Todomark.Views.Resources;

// Ctrl+K: one box over the window that jumps to a sheet, a section, a task or a view, or runs a command. It covers the
// window with a dim layer; a click on that layer, Escape or Ctrl+K again closes it.
public sealed class CommandPalette : Panel
{
    private readonly Func<IReadOnlyList<TodoPaletteItem>> items;

    private readonly IReadOnlyList<string> recent;

    private readonly Action<TodoPaletteItem> run;

    private readonly Action close;

    private readonly Func<string, IBrush?> brush;

    private readonly Action<string> filter;

    private readonly bool canFilter;

    private bool openedEmpty;

    private readonly TextBox box;

    private readonly StackPanel list;

    private readonly ScrollViewer scroller;

    private readonly TextBlock footer;

    private readonly List<(Border Row, TodoPaletteItem Item)> rows = [];

    private IReadOnlyList<TodoPaletteItem> all = [];

    private int selected;

    private Point lastPointer = new(double.NaN, double.NaN);

    public CommandPalette(Func<IReadOnlyList<TodoPaletteItem>> items, IReadOnlyList<string> recent, Action<TodoPaletteItem> run, Action close, Func<string, IBrush?> brush, Action<string> filter, bool canFilter)
    {
        this.items = items;
        this.recent = recent;
        this.run = run;
        this.close = close;
        this.brush = brush;
        this.filter = filter;
        this.canFilter = canFilter;

        Border dim = new() { Background = new SolidColorBrush(Color.FromArgb(0x40, 0x10, 0x16, 0x1c)) };
        dim.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            this.close();
        };

        this.box = new TextBox
        {
            Classes = { "field" },
            PlaceholderText = WindowStrings.Palette_Placeholder,
            FontSize = 15,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Padding = new Thickness(4, 12),
            InnerLeftContent = new TodoIcon { Kind = "search", Width = 16, Height = 16, Margin = new Thickness(14, 0, 4, 0), Foreground = brush("text-300") },
            [AutomationProperties.NameProperty] = WindowStrings.Palette_Name,
        };
        this.box.TextChanged += (_, _) => this.Refresh();
        this.box.AddHandler(KeyDownEvent, this.OnBoxKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        // The right margin keeps the shortcuts, aligned right, clear of the scroll bar a long list shows.
        this.list = new StackPanel { Margin = new Thickness(6, 4, 16, 6) };
        this.scroller = new ScrollViewer { MaxHeight = 460, Content = this.list, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        this.footer = new TextBlock { FontSize = 12, Foreground = brush("text-300"), Margin = new Thickness(14, 7), TextWrapping = TextWrapping.Wrap };

        Border card = new()
        {
            Width = 580,
            Margin = new Thickness(0, 58, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Background = brush("fill-100"),
            BorderBrush = brush("border-200"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            BoxShadow = BoxShadows.Parse("0 18 50 0 #48000000"),
            ClipToBounds = true,
            Child = new DockPanel
            {
                Children =
                {
                    new Border { [DockPanel.DockProperty] = Dock.Top, BorderBrush = brush("border-200"), BorderThickness = new Thickness(0, 0, 0, 1), Child = this.box },
                    new Border { [DockPanel.DockProperty] = Dock.Bottom, BorderBrush = brush("border-200"), BorderThickness = new Thickness(0, 1, 0, 0), Background = brush("fill-200"), Child = this.footer },
                    this.scroller,
                },
            },
        };

        // A click inside the card must not reach the dim layer behind it.
        card.PointerPressed += (_, e) => e.Handled = true;
        this.Children.Add(dim);
        this.Children.Add(card);
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
    }

    // The items are read again at each opening: sheets, sections and tasks change between two.
    public void Open(string query)
    {
        this.all = this.items();
        this.openedEmpty = string.IsNullOrWhiteSpace(query);
        // A changed text refreshes through TextChanged; the same text does not raise it.
        bool same = this.box.Text == query;
        this.box.Text = query;
        if (same)
        {
            this.Refresh();
        }
        this.box.Focus();
        this.box.SelectAll();
    }

    private void Refresh()
    {
        string query = this.box.Text ?? string.Empty;
        List<(string? Group, TodoPaletteMatch Match)> shown = [];
        if (string.IsNullOrWhiteSpace(query))
        {
            // Opened with nothing typed: recent places, the open sheets, then the commands.
            Dictionary<string, TodoPaletteItem> byKey = this.all.GroupBy(static i => i.Key).ToDictionary(static g => g.Key, static g => g.First());
            List<TodoPaletteItem> recentItems = [.. this.recent.Select(k => byKey.GetValueOrDefault(k)).OfType<TodoPaletteItem>().Take(5)];
            shown.AddRange(recentItems.Select(static i => ((string?)WindowStrings.Palette_Group_Recent, new TodoPaletteMatch(i, 0, []))));
            if (this.canFilter && this.openedEmpty)
            {
                AddExample(WindowStrings.Palette_Example_Open, "open");
                AddExample(WindowStrings.Palette_Example_Due, "open due>=today due<+7");
                AddExample(WindowStrings.Palette_Example_Tagged, "@work");
            }

            shown.AddRange(this.all.Where(i => i.Kind == TodoPaletteKind.Sheet && !recentItems.Contains(i)).Select(static i => ((string?)WindowStrings.Palette_Group_OpenSheets, new TodoPaletteMatch(i, 0, []))));
            shown.AddRange(this.all.Where(i => i.Kind == TodoPaletteKind.Command && !recentItems.Contains(i)).Select(static i => ((string?)WindowStrings.Palette_Group_Commands, new TodoPaletteMatch(i, 0, []))));
            this.footer.Text = WindowStrings.Palette_Footer_Idle;
        }
        else
        {
            List<TodoPaletteMatch> matches = TodoPaletteSearch.Search(this.all, query);

            // First, as search was before: keep the list filtered to these words (saved-view syntax too). Not for ">".
            // With "#" or "@" the jumps come first and the filter row after them: those are valid filters as well.
            string words = query.Trim();
            bool jumpFirst = words.StartsWith('#') || words.StartsWith('@');
            TodoPaletteItem filterRow = new(TodoPaletteKind.Command, string.Format(CultureInfo.CurrentCulture, WindowStrings.Palette_FilterRow, words), WindowStrings.Palette_FilterRow_Detail) { Tag = (Action)(() => this.filter(words)) };
            if (!words.StartsWith('>') && !jumpFirst)
            {
                shown.Add((WindowStrings.Palette_Group_Search, new TodoPaletteMatch(filterRow, 0, [])));
            }

            shown.AddRange(matches.Select(static m => ((string?)GroupName(m.Item.Kind), m)));
            if (jumpFirst)
            {
                shown.Add((WindowStrings.Palette_Group_Search, new TodoPaletteMatch(filterRow, 0, [])));
            }
            this.footer.Text = string.Format(CultureInfo.CurrentCulture, WindowStrings.Palette_Footer_Results, matches.Count == 0 ? WindowStrings.Palette_NoMatch : Plural.Pick(matches.Count, WindowStrings.Palette_Result_One, WindowStrings.Palette_Result_Other));
        }

        this.list.Children.Clear();
        this.rows.Clear();
        string? group = null;
        foreach ((string? name, TodoPaletteMatch match) in shown)
        {
            if (name != group)
            {
                group = name;
                this.list.Children.Add(new TextBlock { Text = name, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = this.brush("text-300"), Margin = new Thickness(8, 8, 8, 3) });
            }

            Border row = this.Row(match);
            this.rows.Add((row, match.Item));
            this.list.Children.Add(row);
        }

        this.Select(0);

        void AddExample(string title, string filter)
        {
            TodoPaletteItem item = new(TodoPaletteKind.Command, title, filter) { Tag = (Action)(() => this.filter(filter)) };
            shown.Add((WindowStrings.Palette_Group_Examples, new TodoPaletteMatch(item, 0, [])));
        }
    }

    private Border Row(TodoPaletteMatch match)
    {
        TodoPaletteItem item = match.Item;
        TextBlock title = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 14 };
        HashSet<int> hits = [.. match.Highlight];

        // A task's leading "{Group}" is drawn as a badge, as in the list; the words after it carry the highlight.
        IReadOnlyList<TodoLabel> badges = item.Kind == TodoPaletteKind.Task ? TodoLabels.Badges(item.Title) : [];
        int textStart = 0;
        if (badges.Count > 0)
        {
            textStart = badges[^1].End;
            while (textStart < item.Title.Length && item.Title[textStart] == ' ')
            {
                textStart++;
            }
        }

        if (hits.Count == 0)
        {
            title.Text = item.Title[textStart..];
        }
        else
        {
            // Runs of matched and unmatched characters; the matched ones bold, in the brand colour.
            for (int i = textStart; i < item.Title.Length;)
            {
                bool hit = hits.Contains(i);
                int j = i;
                while (j < item.Title.Length && hits.Contains(j) == hit)
                {
                    j++;
                }

                Run run = new(item.Title[i..j]);
                if (hit)
                {
                    run.FontWeight = FontWeight.Bold;
                    run.Foreground = this.brush("text-brand");
                }

                title.Inlines!.Add(run);
                i = j;
            }
        }

        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("22,*,Auto"), Margin = new Thickness(8, 0) };
        grid.Children.Add(new TextBlock { Text = Glyph(item.Kind), Foreground = this.brush("text-300"), VerticalAlignment = VerticalAlignment.Center, FontSize = 13 });
        Control text = title;
        if (badges.Count > 0)
        {
            DockPanel line = new() { LastChildFill = true };
            foreach (TodoLabel badge in badges)
            {
                Border pill = new() { CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 0), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, Background = this.brush("fill-400"), Child = new TextBlock { Text = badge.Name, FontSize = 12, Foreground = this.brush("text-400") } };
                DockPanel.SetDock(pill, Dock.Left);
                line.Children.Add(pill);
            }

            line.Children.Add(title);
            text = line;
        }

        text[Grid.ColumnProperty] = 1;
        grid.Children.Add(text);
        if (item.Shortcut != null || item.Detail.Length > 0)
        {
            Control right = item.Shortcut != null
                ? new Border { BorderBrush = this.brush("border-200"), BorderThickness = new Thickness(1, 1, 1, 2), CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 0), Background = this.brush("fill-100"), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = item.Shortcut, FontSize = 12, Foreground = this.brush("text-300") } }
                : new TextBlock { Text = item.Detail, FontSize = 12, Foreground = this.brush("text-300"), VerticalAlignment = VerticalAlignment.Center, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis };
            right[Grid.ColumnProperty] = 2;
            right.Margin = new Thickness(12, 0, 0, 0);
            grid.Children.Add(right);
        }

        Border row = new() { Height = 34, CornerRadius = new CornerRadius(6), Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), Child = grid };
        AutomationProperties.SetName(row, item.Title + (item.Detail.Length > 0 ? ", " + item.Detail : string.Empty));
        // Only a pointer that moves picks a row: rows appearing under a resting pointer must not take Enter from the top one.
        row.PointerMoved += (_, e) =>
        {
            Point at = e.GetPosition(this);

            // The first event only says where the pointer rests; a later one at another point is a real move.
            if (double.IsNaN(this.lastPointer.X))
            {
                this.lastPointer = at;
            }
            else if (at != this.lastPointer)
            {
                this.lastPointer = at;
                int index = this.rows.FindIndex(r => r.Row == row);
                if (index != this.selected)
                {
                    this.Select(index);
                }
            }
        };
        row.PointerReleased += (_, e) =>
        {
            e.Handled = true;
            if (e.InitialPressMouseButton == MouseButton.Left)
            {
                this.Choose(item);
            }
        };
        return row;
    }

    private void Select(int index)
    {
        if (this.rows.Count == 0)
        {
            this.selected = -1;
            return;
        }

        this.selected = Math.Clamp(index, 0, this.rows.Count - 1);
        for (int i = 0; i < this.rows.Count; i++)
        {
            this.rows[i].Row.Background = i == this.selected ? this.brush("accent-brand-100") : Brushes.Transparent;
        }

        this.rows[this.selected].Row.BringIntoView();
    }

    private void OnBoxKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                this.Select(this.selected + 1 >= this.rows.Count ? 0 : this.selected + 1);
                e.Handled = true;
                break;
            case Key.Up:
                this.Select(this.selected <= 0 ? this.rows.Count - 1 : this.selected - 1);
                e.Handled = true;
                break;
            case Key.PageDown:
                this.Select(this.selected + 8);
                e.Handled = true;
                break;
            case Key.PageUp:
                this.Select(this.selected - 8);
                e.Handled = true;
                break;
            case Key.Enter:
                if (this.selected >= 0 && this.selected < this.rows.Count)
                {
                    this.Choose(this.rows[this.selected].Item);
                }

                e.Handled = true;
                break;
            case Key.Escape:
                this.close();
                e.Handled = true;
                break;
        }
    }

    private void Choose(TodoPaletteItem item)
    {
        this.close();
        this.run(item);
    }

    private static string GroupName(TodoPaletteKind kind) => kind switch
    {
        TodoPaletteKind.View => WindowStrings.Palette_Group_Views,
        TodoPaletteKind.Sheet => WindowStrings.Palette_Group_OpenSheets,
        TodoPaletteKind.Section => WindowStrings.Palette_Group_Sections,
        TodoPaletteKind.Task => WindowStrings.Palette_Group_Tasks,
        TodoPaletteKind.Tag => WindowStrings.Palette_Group_Tags,
        _ => WindowStrings.Palette_Group_Commands,
    };

    private static string Glyph(TodoPaletteKind kind) => kind switch
    {
        TodoPaletteKind.View => "◫",
        TodoPaletteKind.Sheet => "▤",
        TodoPaletteKind.Section => "#",
        TodoPaletteKind.Task => "○",
        TodoPaletteKind.Tag => "@",
        _ => "›",
    };
}
