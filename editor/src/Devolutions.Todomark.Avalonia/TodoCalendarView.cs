namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Devolutions.Todomark.Views.Resources;
using global::Avalonia;
using global::Avalonia.Automation;
using global::Avalonia.Controls;
using global::Avalonia.Controls.Primitives;
using global::Avalonia.Input;
using global::Avalonia.Layout;
using global::Avalonia.Media;
using global::Avalonia.VisualTree;

// The calendar: a week of days and hours (or a month of days), the open tasks with no date beside it, and a panel that
// sets the picked task's day, time and estimate. Every change is one of three edits to the task's line: "-> date",
// "@at=HH:mm" and "~2h". Rebuilt whole on each change of the sheet; it keeps only what the file does not hold (the week
// shown, the search, the picked task).
public sealed class TodoCalendarView : UserControl
{
    private const int FirstHour = 7;

    private const int LastHour = 20;

    // Day and month names are words of the screen: they follow the app's language, like "Free" beside them. Times and
    // numbers keep the regional format.
    private static CultureInfo Names => CultureInfo.CurrentUICulture;

    private const double HourHeight = 48;

    private const double DragThreshold = 6;

    // A card is never drawn shorter than this many minutes of the grid (22 px at 48 px an hour, rounded up).
    private const int MinCardMinutes = 30;

    private static readonly int[] TimeChoices = [9, 11, 14, 16];

    private static readonly int[] EstimateChoices = [30, 60, 120, 240];

    private readonly Grid weekOrMonth = new();

    private readonly StackPanel side = new() { Spacing = 16, Margin = new Thickness(14) };

    private readonly Border sideFrame = new() { Width = 280, BorderThickness = new Thickness(1, 0, 0, 0) };

    private readonly ContentControl scheduleHost = new() { IsVisible = false };

    private readonly StackPanel trayList = new() { Spacing = 6 };

    private readonly TextBlock trayCount = Small(string.Empty);

    private readonly Border trayFrame = new() { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Background = Brushes.Transparent };

    private readonly TextBlock range = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 14 };

    private readonly Button weekTab = new() { Content = ViewStrings.Cal_Week };

    private readonly Button monthTab = new() { Content = ViewStrings.Cal_Month };

    private readonly TextBox search = new() { PlaceholderText = ViewStrings.Cal_Search, [AutomationProperties.NameProperty] = ViewStrings.Cal_Search };

    private readonly Canvas dragLayer = new() { IsHitTestVisible = false };

    private readonly Border ghost = new() { CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 4), IsVisible = false, Opacity = 0.9, BorderThickness = new Thickness(1) };

    // Where a dragged card can land: the control under the pointer, and what a drop at that point of it does.
    private readonly List<(Control Zone, Action<TodoTask, Point> Drop)> zones = [];

    private readonly HashSet<string> closedSections = [];

    private TodoWorkspaceViewModel? viewModel;

    private bool month;

    private DateOnly? shown;

    private int? selectedLine;

    // The picked line's title when it was picked: another edit can move a different task onto that line.
    private string? selectedTitle;

    private ScrollViewer? hoursScroller;

    private double? hoursOffset;

    private bool hoursPlaced;

    private TodoTask? pressed;

    private Point pressedAt;

    private bool dragging;

    private Control? hotZone;

    private readonly global::Avalonia.Threading.DispatcherTimer clock = new() { Interval = TimeSpan.FromMinutes(1) };

    // What the last build drew for the time: a redraw only when the line would move or the day changed.
    private DateTime drawnAt;

    public TodoCalendarView()
    {
        Res(this, BackgroundProperty, "fill-100");

        Button previous = Tool("‹", ViewStrings.Cal_Previous);
        previous.Click += (_, _) => this.Move(-1);
        Button today = Tool(ViewStrings.Cal_Today, ViewStrings.Cal_Today);
        today.Click += (_, _) =>
        {
            this.shown = null;
            this.Rebuild();
        };
        Button next = Tool("›", ViewStrings.Cal_Next);
        next.Click += (_, _) => this.Move(1);
        this.weekTab.Click += (_, _) => this.SetMonth(false);
        this.monthTab.Click += (_, _) => this.SetMonth(true);
        foreach (Button tab in new[] { this.weekTab, this.monthTab })
        {
            tab.Padding = new Thickness(14, 6);
            tab.BorderThickness = new Thickness(0);
        }

        this.weekTab.CornerRadius = new CornerRadius(7, 0, 0, 7);
        this.monthTab.CornerRadius = new CornerRadius(0, 7, 7, 0);

        StackPanel tabs = new() { Orientation = Orientation.Horizontal };
        tabs.Children.Add(this.weekTab);
        tabs.Children.Add(this.monthTab);
        Border tabsFrame = new() { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = tabs, VerticalAlignment = VerticalAlignment.Center };
        Res(tabsFrame, Border.BorderBrushProperty, "border-300");
        Res(this.range, TextBlock.ForegroundProperty, "text-300");

        StackPanel left = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
        left.Children.Add(previous);
        left.Children.Add(today);
        left.Children.Add(next);
        this.range.Margin = new Thickness(14, 0, 10, 0);
        this.range.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid bar = new() { Margin = new Thickness(16, 10), ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        bar.Children.Add(left);
        Grid.SetColumn(this.range, 1);
        bar.Children.Add(this.range);
        Grid.SetColumn(tabsFrame, 2);
        bar.Children.Add(tabsFrame);

        DockPanel main = new();
        DockPanel.SetDock(bar, Dock.Top);
        main.Children.Add(bar);
        main.Children.Add(this.weekOrMonth);

        Border sideFrame = this.sideFrame;
        sideFrame.IsVisible = TodoAppearance.TaskPanel;
        sideFrame.Child = new ScrollViewer { Content = this.side, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Res(sideFrame, Border.BorderBrushProperty, "border-200");

        Grid root = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        root.Children.Add(main);
        Grid.SetColumn(sideFrame, 1);
        root.Children.Add(sideFrame);
        Grid.SetColumnSpan(this.dragLayer, 2);
        this.dragLayer.Children.Add(this.ghost);
        Res(this.ghost, Border.BackgroundProperty, "accent-brand-100");
        Res(this.ghost, Border.BorderBrushProperty, "text-brand");
        root.Children.Add(this.dragLayer);
        this.Content = root;

        StackPanel tray = new() { Spacing = 6, Margin = new Thickness(10) };
        Grid heading = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        heading.Children.Add(Caption(ViewStrings.Cal_NoDate));
        Grid.SetColumn(this.trayCount, 1);
        heading.Children.Add(this.trayCount);
        tray.Children.Add(heading);
        tray.Children.Add(this.search);
        tray.Children.Add(this.trayList);
        TextBlock hint = Small(ViewStrings.Cal_Hint);
        hint.TextWrapping = TextWrapping.Wrap;
        hint.Margin = new Thickness(0, 6, 0, 0);
        tray.Children.Add(hint);
        this.trayFrame.Child = tray;
        Res(this.trayFrame, Border.BorderBrushProperty, "border-300");
        this.side.Children.Add(this.scheduleHost);
        this.side.Children.Add(this.trayFrame);

        this.search.TextChanged += (_, _) => this.RebuildSide();
        this.PointerMoved += this.OnPointerMoved;
        this.PointerReleased += this.OnPointerReleased;
        this.PointerCaptureLost += (_, _) => this.EndDrag();
        this.clock.Tick += (_, _) =>
        {
            DateTime now = this.viewModel?.Now ?? DateTime.Now;
            if (this.pressed == null && (now.Date != this.drawnAt.Date || (!this.month && (now - this.drawnAt).TotalMinutes >= 5)))
            {
                this.Rebuild();
            }
        };
        this.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty)
            {
                this.clock.IsEnabled = this.IsVisible;
                if (this.IsVisible)
                {
                    this.Rebuild();
                }
            }
        };
        void PanelChanged(object? sender, EventArgs e) => sideFrame.IsVisible = TodoAppearance.TaskPanel;
        this.DetachedFromVisualTree += (_, _) =>
        {
            this.clock.Stop();
            TodoAppearance.TaskPanelChanged -= PanelChanged;
        };
        this.AttachedToVisualTree += (_, _) =>
        {
            this.clock.IsEnabled = this.IsVisible;
            sideFrame.IsVisible = TodoAppearance.TaskPanel;
            TodoAppearance.TaskPanelChanged += PanelChanged;
        };
    }

    private DateOnly Today => DateOnly.FromDateTime(this.viewModel?.Now ?? DateTime.Now);

    private bool Sunday => this.viewModel != null && TodoPlanning.WeekStartsSunday(this.viewModel.Document);

    // On a phone seven days leave a card two letters: the week becomes three days from the one shown, today at first.
    private bool Touch => this.viewModel?.Touch == true;

    private int Days => this.Touch ? 3 : 7;

    private DateOnly Start => this.month
        ? TodoCalendar.MonthGridStart(this.shown ?? this.Today, this.Sunday)
        : this.Touch ? this.shown ?? this.Today : TodoCalendar.WeekStart(this.shown ?? this.Today, this.Sunday);

    private TodoTask? Selected => this.selectedLine is { } line && this.viewModel != null
        ? TodoEdits.AllTasks(this.viewModel.Document).FirstOrDefault(t => t.Line == line && !t.IsClosed && t.Title == this.selectedTitle)
        : null;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (this.viewModel != null)
        {
            this.viewModel.CalendarChanged -= this.OnCalendarChanged;
            this.viewModel.PropertyChanged -= this.OnViewModelChanged;
        }

        this.viewModel = this.DataContext as TodoWorkspaceViewModel;
        this.selectedLine = null;
        this.selectedTitle = null;
        if (this.viewModel != null)
        {
            this.viewModel.CalendarChanged += this.OnCalendarChanged;
            this.viewModel.PropertyChanged += this.OnViewModelChanged;
        }

        this.ApplyTouch();
        this.Rebuild();
    }

    private void OnCalendarChanged(object? sender, EventArgs e) => this.Rebuild();

    private void OnViewModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TodoWorkspaceViewModel.Touch))
        {
            this.shown = null;
            this.ApplyTouch();
            this.Rebuild();
        }
    }

    // The task panel beside the calendar would leave it no room on a phone: there it covers the calendar's right side.
    private void ApplyTouch()
    {
        bool touch = this.Touch;
        this.weekTab.Content = touch ? ViewStrings.Cal_Days : ViewStrings.Cal_Week;
        Grid.SetColumn(this.sideFrame, touch ? 0 : 1);
        Grid.SetColumnSpan(this.sideFrame, touch ? 2 : 1);
        this.sideFrame.HorizontalAlignment = touch ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
        this.sideFrame.ZIndex = touch ? 5 : 0;
        if (touch)
        {
            Res(this.sideFrame, Border.BackgroundProperty, "fill-100");
        }
        else
        {
            this.sideFrame.ClearValue(Border.BackgroundProperty);
        }
    }

    private void Move(int by)
    {
        DateOnly from = this.month ? this.shown ?? this.Today : this.Start;
        this.shown = this.month ? from.AddMonths(by) : from.AddDays(this.Days * by);
        this.Rebuild();
    }

    private void SetMonth(bool value)
    {
        this.month = value;
        this.Rebuild();
    }

    private void Select(TodoTask? task)
    {
        this.selectedLine = task?.Line;
        this.selectedTitle = task?.Title;
        this.Rebuild();
    }

    // ---------- building ----------

    private void Rebuild()
    {
        if (this.viewModel == null || !this.IsVisible)
        {
            return;
        }

        // A scroller that was never laid out has no position of its own to keep.
        if (this.hoursScroller != null && this.hoursPlaced)
        {
            this.hoursOffset = this.hoursScroller.Offset.Y;
        }

        this.drawnAt = this.viewModel.Now;
        this.zones.Clear();
        this.zones.Add((this.trayFrame, (dropped, _) => this.Schedule(dropped, null, null)));
        this.weekOrMonth.Children.Clear();
        this.weekOrMonth.RowDefinitions.Clear();
        this.weekOrMonth.ColumnDefinitions.Clear();
        this.hoursScroller = null;
        this.hoursPlaced = false;
        Tab(this.weekTab, !this.month);
        Tab(this.monthTab, this.month);

        DateOnly start = this.Start;
        CultureInfo culture = CultureInfo.CurrentCulture;
        if (this.month)
        {
            this.range.Text = (this.shown ?? this.Today).ToString("MMMM yyyy", Names);
            this.BuildMonth(start);
        }
        else
        {
            DateOnly end = start.AddDays(this.Days - 1);
            this.range.Text = start.ToString(start.Month == end.Month ? "%d" : "d MMM", Names) + " – " + end.ToString("d MMM yyyy", Names);
            this.BuildWeek(start);
        }

        this.RebuildSide();
    }

    private void BuildWeek(DateOnly start)
    {
        TodoDocument doc = this.viewModel!.Document;
        int days = this.Days;
        List<TodoCalendarItem> items = TodoCalendar.Between(doc, start, start.AddDays(days - 1));
        DateOnly today = this.Today;
        CultureInfo culture = CultureInfo.CurrentCulture;

        // The hours' column: wider on a phone, whose font sets "10:00 AM" wider than the desktop's.
        double gutter = this.Touch ? 62 : 52;
        string columns = gutter.ToString(CultureInfo.InvariantCulture) + string.Concat(Enumerable.Repeat(",*", days));
        Grid head = new() { ColumnDefinitions = new ColumnDefinitions(columns) };
        Grid any = new() { ColumnDefinitions = new ColumnDefinitions(columns) };
        Grid hours = new() { ColumnDefinitions = new ColumnDefinitions(columns), Height = (LastHour - FirstHour) * HourHeight, VerticalAlignment = VerticalAlignment.Top };

        TextBlock anyLabel = Small(ViewStrings.Cal_AnyTime);
        anyLabel.Margin = new Thickness(0, 8, 6, 0);
        anyLabel.TextAlignment = TextAlignment.Right;
        anyLabel.TextWrapping = TextWrapping.Wrap;
        any.Children.Add(anyLabel);

        Canvas labels = new();
        for (int h = FirstHour; h < LastHour; h++)
        {
            TextBlock label = Small(new TimeOnly(h, 0).ToString("t", culture));
            label.Width = gutter - 6;
            label.TextAlignment = TextAlignment.Right;
            Canvas.SetTop(label, ((h - FirstHour) * HourHeight) + 2);
            labels.Children.Add(label);
        }

        hours.Children.Add(labels);

        for (int i = 0; i < days; i++)
        {
            DateOnly day = start.AddDays(i);
            bool isToday = day == today;
            bool weekend = day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            List<TodoCalendarItem> mine = [.. items.Where(x => x.Day == day)];
            int planned = TodoViews.TotalMinutes(mine.Select(static x => x.Task));

            // Day name, number and the hours its estimates add up to.
            StackPanel title = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
            TextBlock name = Small(day.ToString("ddd", Names));
            name.VerticalAlignment = VerticalAlignment.Bottom;
            name.Margin = new Thickness(0, 0, 0, 2);
            TextBlock number = new() { Text = day.Day.ToString(culture), FontSize = 18, FontWeight = FontWeight.Bold };
            Res(number, TextBlock.ForegroundProperty, isToday ? "text-brand" : "text-400");
            title.Children.Add(name);
            title.Children.Add(number);
            TextBlock load = Small(planned > 0 ? string.Format(culture, ViewStrings.Cal_Planned, TodoPlanning.FormatMinutes(planned)) : ViewStrings.Cal_Free);
            if (planned > 6 * 60)
            {
                Res(load, TextBlock.ForegroundProperty, "accent-danger-500");
                load.FontWeight = FontWeight.SemiBold;
            }

            load.TextTrimming = TextTrimming.CharacterEllipsis;
            StackPanel headCell = new() { Margin = new Thickness(6, 6, 2, 6) };
            headCell.Children.Add(title);
            headCell.Children.Add(load);
            Border headFrame = Cell(headCell, isToday, false, bottom: true);
            Grid.SetColumn(headFrame, i + 1);
            head.Children.Add(headFrame);

            // Tasks of the day with no time.
            StackPanel anyCards = new() { Spacing = 4, Margin = new Thickness(4), MinHeight = 50 };
            foreach (TodoCalendarItem item in mine.Where(static x => !InHours(x)))
            {
                anyCards.Children.Add(this.Card(item.Task, null, compact: true, time: item.At));
            }

            Border anyFrame = Cell(anyCards, isToday, weekend, bottom: true);
            Grid.SetColumn(anyFrame, i + 1);
            any.Children.Add(anyFrame);
            this.zones.Add((anyFrame, (task, _) => this.Schedule(task, day, null)));

            // The hours: a line per hour, the cards at their time, side by side when they overlap.
            Grid column = new();
            for (int h = 1; h < LastHour - FirstHour; h++)
            {
                Border line = new() { Height = 1, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, h * HourHeight, 0, 0), IsHitTestVisible = false };
                Res(line, Border.BackgroundProperty, "border-200");
                column.Children.Add(line);
            }

            foreach ((TodoCalendarItem drawn, int lane, int lanes) in TodoCalendar.Layout(mine.Where(InHours).Select(static x => x with { Minutes = Math.Max(x.Minutes, MinCardMinutes) })))
            {
                TodoCalendarItem item = mine.First(x => ReferenceEquals(x.Task, drawn.Task));
                double from = item.At!.Value.ToTimeSpan().TotalHours;
                double length = Math.Min(item.Minutes / 60.0, LastHour - from);
                double height = Math.Max(22, (length * HourHeight) - 2);
                Control card = this.Card(item.Task, item, compact: false, lines: Math.Max(1, (int)((height - 6) / 16)));
                card.Height = height;
                card.VerticalAlignment = VerticalAlignment.Top;
                card.Margin = new Thickness(3, ((from - FirstHour) * HourHeight) + 1, 3, 0);
                Grid slot = new() { ColumnDefinitions = new ColumnDefinitions(string.Join(",", Enumerable.Repeat("*", lanes))) };
                Grid.SetColumn(card, lane);
                slot.Children.Add(card);
                column.Children.Add(slot);
            }

            if (isToday && this.viewModel.Now.TimeOfDay.TotalHours is >= FirstHour and < LastHour and double nowHours)
            {
                Border now = new() { Height = 2, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, (nowHours - FirstHour) * HourHeight, 0, 0), IsHitTestVisible = false };
                Res(now, Border.BackgroundProperty, "accent-danger-500");
                column.Children.Add(now);
            }

            Border columnFrame = Cell(column, isToday, weekend, bottom: false);
            Grid.SetColumn(columnFrame, i + 1);
            hours.Children.Add(columnFrame);
            this.zones.Add((columnFrame, (task, at) => this.Schedule(task, day, TodoCalendar.Snap(FirstHour + (at.Y / HourHeight), FirstHour, LastHour))));
        }

        this.hoursScroller = new ScrollViewer { Content = hours, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };


        double offset = this.hoursOffset ?? HourHeight;
        ScrollViewer scroller = this.hoursScroller;
        void Place(object? sender, EventArgs e)
        {
            // Only once it has been measured: before that there is nothing to scroll.
            if (scroller.Extent.Height > 0 && scroller.Viewport.Height > 0)
            {
                scroller.LayoutUpdated -= Place;
                // After this layout pass, which would put the hours back at the top.
                global::Avalonia.Threading.Dispatcher.UIThread.Post(
                    () =>
                    {
                        scroller.Offset = new Vector(0, offset);
                        this.hoursPlaced = ReferenceEquals(scroller, this.hoursScroller);
                    },
                    global::Avalonia.Threading.DispatcherPriority.Background);
            }
        }

        scroller.LayoutUpdated += Place;

        this.weekOrMonth.RowDefinitions = new RowDefinitions("Auto,Auto,*");
        Border top = new() { BorderThickness = new Thickness(0, 1, 0, 0), Child = head };
        Res(top, Border.BorderBrushProperty, "border-200");
        this.weekOrMonth.Children.Add(top);
        ScrollViewer anyScroller = new() { Content = any, MaxHeight = 3.5 * HourHeight, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(anyScroller, 1);
        this.weekOrMonth.Children.Add(anyScroller);
        Grid.SetRow(this.hoursScroller, 2);
        this.weekOrMonth.Children.Add(this.hoursScroller);
    }

    private static bool InHours(TodoCalendarItem item) => item.At is { } at && at.Hour >= FirstHour && at.Hour < LastHour;

    private void BuildMonth(DateOnly start)
    {
        TodoDocument doc = this.viewModel!.Document;
        List<TodoCalendarItem> items = TodoCalendar.Between(doc, start, start.AddDays(41));
        DateOnly today = this.Today;
        int monthShown = (this.shown ?? today).Month;
        CultureInfo culture = CultureInfo.CurrentCulture;
        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("*,*,*,*,*,*,*"), RowDefinitions = new RowDefinitions("Auto,*,*,*,*,*,*") };
        for (int i = 0; i < 7; i++)
        {
            TextBlock name = Small(start.AddDays(i).ToString("ddd", Names));
            name.Margin = new Thickness(8, 4);
            Grid.SetColumn(name, i);
            grid.Children.Add(name);
        }

        for (int i = 0; i < 42; i++)
        {
            DateOnly day = start.AddDays(i);
            bool inMonth = day.Month == monthShown;
            TextBlock number = new() { Text = day.Day == 1 ? day.ToString("d MMM", Names) : day.Day.ToString(culture), FontSize = 12, FontWeight = inMonth ? FontWeight.SemiBold : FontWeight.Normal };
            Res(number, TextBlock.ForegroundProperty, day == today ? "text-brand" : inMonth ? "text-400" : "text-300");
            StackPanel cell = new() { Spacing = 3, Margin = new Thickness(5) };
            cell.Children.Add(number);
            List<TodoCalendarItem> mine = [.. items.Where(x => x.Day == day)];
            foreach (TodoCalendarItem item in mine.Take(3))
            {
                cell.Children.Add(this.Card(item.Task, null, compact: true, time: item.At));
            }

            if (mine.Count > 3)
            {
                cell.Children.Add(Small(string.Format(culture, ViewStrings.Cal_More, mine.Count - 3)));
            }

            Border frame = Cell(cell, day == today, !inMonth, bottom: true);
            Grid.SetColumn(frame, i % 7);
            Grid.SetRow(frame, 1 + (i / 7));
            grid.Children.Add(frame);

            // A drop on a day of the month keeps the time the task had.
            this.zones.Add((frame, (task, _) => this.Schedule(task, day, TodoCalendar.TimeOf(task))));
        }

        Border top = new() { BorderThickness = new Thickness(0, 1, 0, 0), Child = grid };
        Res(top, Border.BorderBrushProperty, "border-200");
        this.weekOrMonth.Children.Add(top);
    }

    private void RebuildSide()
    {
        if (this.viewModel == null)
        {
            return;
        }

        TodoTask? picked = this.Selected;
        if (picked == null)
        {
            this.selectedLine = null;
        }

        string? focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Button chip && this.scheduleHost.IsVisualAncestorOf(chip) ? KeyOf(chip) : null;
        this.scheduleHost.Content = picked is { } task ? this.SchedulePanel(task) : null;
        if (focused != null && this.scheduleHost.Content is Control panel)
        {
            global::Avalonia.Threading.Dispatcher.UIThread.Post(
                () => panel.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => KeyOf(b) == focused)?.Focus(NavigationMethod.Tab),
                global::Avalonia.Threading.DispatcherPriority.Loaded);
        }
        this.scheduleHost.IsVisible = this.scheduleHost.Content != null;

        TodoDocument doc = this.viewModel.Document;
        string query = this.search.Text ?? string.Empty;
        List<(string Section, List<TodoTask> Tasks)> groups = TodoCalendar.Undated(doc, query, this.viewModel.Now);
        int found = groups.Sum(static g => g.Tasks.Count);
        int all = query.Trim().Length == 0 ? found : TodoCalendar.Undated(doc, string.Empty, this.viewModel.Now).Sum(static g => g.Tasks.Count);

        this.trayCount.Text = found == all ? all.ToString(CultureInfo.CurrentCulture) : string.Format(CultureInfo.CurrentCulture, ViewStrings.Cal_Count, found, all);
        StackPanel tray = this.trayList;
        tray.Children.Clear();
        foreach ((string section, List<TodoTask> tasks) in groups)
        {
            // A search opens every section; otherwise each stays as the user folded it.
            bool open = query.Trim().Length > 0 || !this.closedSections.Contains(section);
            string name = section.Length > 0 ? "# " + section : ViewStrings.Cal_NoSection;
            Grid row = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            row.Children.Add(new TextBlock { Text = (open ? "▾ " : "▸ ") + name, FontFamily = new FontFamily(TodoAppearance.Font), FontSize = 12, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            TextBlock n = Small(tasks.Count.ToString(CultureInfo.CurrentCulture));
            Grid.SetColumn(n, 1);
            row.Children.Add(n);
            Button fold = new() { Content = row, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(2, 6), [AutomationProperties.NameProperty] = name };
            string key = section;
            fold.Click += (_, _) =>
            {
                if (!this.closedSections.Remove(key))
                {
                    this.closedSections.Add(key);
                }

                this.RebuildSide();
            };
            tray.Children.Add(fold);
            if (open)
            {
                foreach (TodoTask t in tasks)
                {
                    tray.Children.Add(this.Card(t, null, compact: false, estimate: true));
                }
            }
        }

        if (found == 0)
        {
            tray.Children.Add(Small(all == 0 ? ViewStrings.Cal_NoneLeft : ViewStrings.Cal_NoMatch));
        }

    }

    private Control SchedulePanel(TodoTask task)
    {
        TodoWorkspaceViewModel vm = this.viewModel!;
        CultureInfo culture = CultureInfo.CurrentCulture;
        DateOnly today = this.Today;
        DateOnly? day = TodoCalendar.DayOf(task, this.Sunday);
        TimeOnly? at = TodoCalendar.TimeOf(task);
        StackPanel p = new() { Spacing = 8 };
        p.Children.Add(Caption(ViewStrings.Cal_Schedule));
        p.Children.Add(Badged(new TextBlock { FontFamily = new FontFamily(TodoAppearance.Font), FontSize = 13, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap }, string.Empty, task));
        if (task.Section?.Name is { Length: > 0 } section)
        {
            p.Children.Add(Small(string.Format(culture, ViewStrings.Cal_InSection, section)));
        }

        // Day: the three everyday answers, the week on screen, then any other day.
        p.Children.Add(Label(ViewStrings.Cal_Day));
        WrapPanel days = new();
        DateOnly nextWeek = TodoCalendar.WeekStart(today, this.Sunday).AddDays(7);
        days.Children.Add(this.Chip(ViewStrings.Cal_Today, day == today, () => this.Schedule(task, today, at)));
        days.Children.Add(this.Chip(ViewStrings.Cal_Tomorrow, day == today.AddDays(1), () => this.Schedule(task, today.AddDays(1), at)));
        days.Children.Add(this.Chip(ViewStrings.Cal_NextWeek, day == nextWeek, () => this.Schedule(task, nextWeek, at)));
        days.Children.Add(this.Chip(ViewStrings.Cal_NoDate, day == null, () => this.Schedule(task, null, null)));
        p.Children.Add(days);

        DateOnly weekStart = TodoCalendar.WeekStart(this.shown ?? today, this.Sunday);
        UniformGrid strip = new() { Columns = 7 };
        for (int i = 0; i < 7; i++)
        {
            DateOnly d = weekStart.AddDays(i);
            StackPanel two = new() { HorizontalAlignment = HorizontalAlignment.Center };
            two.Children.Add(new TextBlock { Text = d.ToString("ddd", Names), FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center });
            two.Children.Add(new TextBlock { Text = d.Day.ToString(culture), FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
            Button b = this.Chip(two, day == d, () => this.Schedule(task, d, at));
            b.Padding = new Thickness(0, 4);
            b.CornerRadius = new CornerRadius(8);
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            b.HorizontalContentAlignment = HorizontalAlignment.Center;
            b.Margin = new Thickness(0, 0, i < 6 ? 4 : 0, 0);
            AutomationProperties.SetName(b, d.ToString("D", Names));
            strip.Children.Add(b);
        }

        p.Children.Add(strip);
        CalendarDatePicker picker = new() { SelectedDate = day?.ToDateTime(TimeOnly.MinValue), HorizontalAlignment = HorizontalAlignment.Stretch, PlaceholderText = ViewStrings.Cal_AnotherDay, [AutomationProperties.NameProperty] = ViewStrings.Cal_AnotherDay };
        picker.SelectedDateChanged += (_, _) =>
        {
            if (picker.SelectedDate is { } picked && DateOnly.FromDateTime(picked) != day)
            {
                // The calendar follows to that day's week.
                this.shown = DateOnly.FromDateTime(picked);
                this.Schedule(task, this.shown, at);
            }
        };
        p.Children.Add(picker);

        // Time: a few usual hours, and half-hour steps for the rest.
        p.Children.Add(Label(ViewStrings.Cal_Time));
        WrapPanel times = new();
        times.Children.Add(this.Chip(ViewStrings.Cal_AnyTime, at == null, () => this.Schedule(task, day, null)));
        foreach (int h in TimeChoices)
        {
            TimeOnly t = new(h, 0);
            times.Children.Add(this.Chip(t.ToString("t", culture), at == t, () => this.Schedule(task, day ?? today, t)));
        }

        void Step(int minutes)
        {
            TimeOnly from = at ?? new TimeOnly(9, 0);
            int total = Math.Clamp((from.Hour * 60) + from.Minute + (at == null ? 0 : minutes), 0, (23 * 60) + 59);
            this.Schedule(task, day ?? today, new TimeOnly(total / 60, total % 60));
        }

        Button earlier = this.Chip("−30m", false, () => Step(-30));
        AutomationProperties.SetName(earlier, ViewStrings.Cal_Earlier);
        Button later = this.Chip("+30m", false, () => Step(30));
        AutomationProperties.SetName(later, ViewStrings.Cal_Later);
        times.Children.Add(earlier);
        times.Children.Add(later);
        p.Children.Add(times);

        // Estimate: picking the one it has takes it off.
        p.Children.Add(Label(ViewStrings.Cal_Duration));
        WrapPanel estimates = new();
        foreach (int minutes in EstimateChoices)
        {
            bool on = task.Estimate == minutes;
            estimates.Children.Add(this.Chip(TodoCalendar.EstimateText(minutes), on, () => vm.CalendarEstimate(task, on ? null : minutes)));
        }

        p.Children.Add(estimates);

        // The file is the truth: the line as it is written.
        p.Children.Add(Label(ViewStrings.Cal_Written));
        string raw = vm.Document.Lines[task.Line].TrimStart();
        Border written = new() { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(10, 8), Child = new SelectableTextBlock { Text = raw, FontFamily = new FontFamily(TodoAppearance.Font), FontSize = 12, TextWrapping = TextWrapping.Wrap } };
        Res(written, Border.BackgroundProperty, "fill-300");
        Res(written, Border.BorderBrushProperty, "border-200");
        p.Children.Add(written);
        Button open = new() { Content = ViewStrings.Cal_OpenInList, Classes = { "ghost" }, Padding = new Thickness(0, 4), HorizontalAlignment = HorizontalAlignment.Left };
        Res(open, ForegroundProperty, "text-brand");
        open.Click += (_, _) => vm.RevealInList(task.Line);
        p.Children.Add(open);
        return p;
    }

    private void Schedule(TodoTask task, DateOnly? day, TimeOnly? at)
    {
        this.selectedLine = task.Line;
        this.selectedTitle = task.Title;
        if (this.viewModel?.CalendarSchedule(task, day, at) != true)
        {
            // Nothing to write (dropped where it was): the pick still shows.
            this.Rebuild();
        }
    }

    // ---------- pieces ----------

    private Control Card(TodoTask task, TodoCalendarItem? timed, bool compact, TimeOnly? time = null, bool estimate = false, int lines = 1)
    {
        CultureInfo culture = CultureInfo.CurrentCulture;
        bool picked = task.Line == this.selectedLine && task.Title == this.selectedTitle;
        TextBlock title = new() { Text = (time is { } t ? t.ToString("t", culture) + " " : string.Empty) + task.Title, FontFamily = new FontFamily(TodoAppearance.Font), FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = compact ? TextWrapping.NoWrap : TextWrapping.Wrap };
        Control head = Badged(title, time is { } at0 ? at0.ToString("t", culture) + " " : string.Empty, task);
        Control content = head;
        if (timed != null && lines < 2)
        {
            title.MaxLines = 1;
            title.TextWrapping = TextWrapping.NoWrap;
        }
        else if (timed != null)
        {
            title.MaxLines = lines - 1;
            TimeOnly from = timed.At!.Value;
            StackPanel two = new() { Spacing = 1 };
            two.Children.Add(head);
            two.Children.Add(Small(from.ToString("t", culture) + " – " + from.AddMinutes(timed.Minutes).ToString("t", culture)));
            content = two;
        }
        else if (estimate && task.Estimate > 0)
        {
            Grid two = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            two.Children.Add(head);
            TextBlock length = Small("~" + TodoCalendar.EstimateText(task.Estimate));
            length.Margin = new Thickness(8, 0, 0, 0);
            length.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(length, 1);
            two.Children.Add(length);
            content = two;
        }

        Border card = new()
        {
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(picked ? 2 : 1),
            Padding = compact ? new Thickness(6, 3) : new Thickness(6, timed != null ? 2 : 8),
            Child = content,
            ClipToBounds = true,
            Cursor = new Cursor(StandardCursorType.Hand),
            Focusable = true,
            [ToolTip.TipProperty] = this.viewModel!.Document.Lines[task.Line].TrimStart(),
            [AutomationProperties.NameProperty] = task.Title,
        };
        Res(card, Border.BackgroundProperty, task.Priority > 0 ? "accent-danger-100" : "accent-brand-100");
        Res(card, Border.BorderBrushProperty, picked ? "text-brand" : task.Priority > 0 ? "accent-danger-200" : "accent-brand-200");
        card.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && e.ClickCount == 2)
            {
                this.viewModel?.RevealInList(task.Line);
                e.Handled = true;
            }
            else if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                this.pressed = task;
                this.pressedAt = e.GetPosition(this);
                this.ghost.Child = new TextBlock { Text = TodoLabels.Plain(task.Title), FontFamily = new FontFamily(TodoAppearance.Font), FontSize = 12, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis };
                e.Pointer.Capture(this);
                e.Handled = true;
            }
        };
        card.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Space)
            {
                this.Select(task);
                e.Handled = true;
            }
        };

        return card;
    }

    private Button Chip(object content, bool on, Action click)
    {
        Button chip = new() { Content = content, CornerRadius = new CornerRadius(14), Padding = new Thickness(11, 5), Margin = new Thickness(0, 0, 6, 6), BorderThickness = new Thickness(1), FontSize = 12 };
        Res(chip, BackgroundProperty, on ? "text-brand" : "fill-100");
        Res(chip, ForegroundProperty, on ? "fill-100" : "text-400");
        Res(chip, BorderBrushProperty, on ? "text-brand" : "border-300");
        chip.Click += (_, _) => click();
        return chip;
    }

    // The title's words after its time, with each leading "{Group}" drawn as a badge in front, as in the list.
    private static Control Badged(TextBlock title, string prefix, TodoTask task)
    {
        IReadOnlyList<TodoLabel> badges = TodoLabels.Badges(task.Title);
        string words = TodoLabels.WithoutBadges(task.Title);
        if (badges.Count == 0 || words.Length == 0)
        {
            title.Text = prefix + task.Title;
            return title;
        }

        title.Text = prefix + words;
        DockPanel line = new() { LastChildFill = true };
        foreach (TodoLabel badge in badges)
        {
            Border pill = new() { CornerRadius = new CornerRadius(4), Padding = new Thickness(4, 0), Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Top, Child = new TextBlock { Text = badge.Name, FontSize = 11 } };
            Res(pill, Border.BackgroundProperty, "fill-400");
            Res((TextBlock)pill.Child, TextBlock.ForegroundProperty, "text-400");
            DockPanel.SetDock(pill, Dock.Left);
            line.Children.Add(pill);
        }

        line.Children.Add(title);
        return line;
    }

    // What a panel button is, the same before and after the panel is built again.
    private static string? KeyOf(Button button) => AutomationProperties.GetName(button) is { Length: > 0 } name ? name : button.Content as string;

    private static void Tab(Button tab, bool on)
    {
        Res(tab, BackgroundProperty, on ? "text-brand" : "fill-100");
        Res(tab, ForegroundProperty, on ? "fill-100" : "text-400");
    }

    private static Button Tool(string text, string name) =>
        new() { Content = text, MinWidth = 32, HorizontalContentAlignment = HorizontalAlignment.Center, Padding = new Thickness(10, 6), [AutomationProperties.NameProperty] = name, [ToolTip.TipProperty] = name };

    private static Border Cell(Control child, bool today, bool dim, bool bottom)
    {
        Border cell = new() { BorderThickness = new Thickness(1, 0, 0, bottom ? 1 : 0), Child = child };
        Res(cell, Border.BorderBrushProperty, "border-200");
        Res(cell, Border.BackgroundProperty, today ? "accent-brand-100" : dim ? "fill-200" : "fill-100");
        if (today)
        {
            // A wash of the accent, not its full tint, so cards still stand out on it.
            cell.Background = null;
            cell.Bind(Border.BackgroundProperty, cell.GetResourceObservable("accent-brand-100", static v => v is Color c ? new SolidColorBrush(c, 0.35) : v is ISolidColorBrush b ? new SolidColorBrush(b.Color, 0.35) : v));
        }

        return cell;
    }

    private static TextBlock Small(string text)
    {
        TextBlock block = new() { Text = text, FontSize = 11 };
        Res(block, TextBlock.ForegroundProperty, "text-300");
        return block;
    }

    private static TextBlock Caption(string text)
    {
        TextBlock block = new() { Text = text.ToUpper(CultureInfo.CurrentCulture), FontSize = 11, FontWeight = FontWeight.Bold };
        Res(block, TextBlock.ForegroundProperty, "text-300");
        return block;
    }

    private static TextBlock Label(string text) => new() { Text = text, FontSize = 12, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 4, 0, 0) };

    private static void Res(Control control, AvaloniaProperty property, string key) =>
        control.Bind(property, control.GetResourceObservable(key, static v => v is Color c ? new SolidColorBrush(c) : v));

    // ---------- dragging ----------

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (this.pressed == null)
        {
            return;
        }

        Point at = e.GetPosition(this);
        if (!this.dragging && (Math.Abs(at.X - this.pressedAt.X) > DragThreshold || Math.Abs(at.Y - this.pressedAt.Y) > DragThreshold))
        {
            this.dragging = true;
            this.ghost.IsVisible = true;
        }

        if (this.dragging)
        {
            Canvas.SetLeft(this.ghost, at.X + 10);
            Canvas.SetTop(this.ghost, at.Y + 10);
            this.Highlight(this.ZoneAt(e)?.Zone);
        }
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (this.pressed is not { } task)
        {
            return;
        }

        bool wasDragging = this.dragging;
        (Control Zone, Action<TodoTask, Point> Drop)? target = wasDragging ? this.ZoneAt(e) : null;
        Point inZone = target is { } z ? e.GetPosition(z.Zone) : default;
        e.Pointer.Capture(null);
        this.EndDrag();
        if (!wasDragging)
        {
            this.Select(task);
        }
        else
        {
            target?.Drop(task, inZone);
        }
    }

    private void EndDrag()
    {
        this.pressed = null;
        this.dragging = false;
        this.ghost.IsVisible = false;
        this.Highlight(null);
    }

    private (Control Zone, Action<TodoTask, Point> Drop)? ZoneAt(PointerEventArgs e)
    {
        foreach ((Control zone, Action<TodoTask, Point> drop) in this.zones)
        {
            if (!zone.IsEffectivelyVisible || this.ClippedOut(zone, e))
            {
                continue;
            }

            Point p = e.GetPosition(zone);
            if (p.X >= 0 && p.Y >= 0 && p.X < zone.Bounds.Width && p.Y < zone.Bounds.Height)
            {
                return (zone, drop);
            }
        }

        return null;
    }

    // The hours scroll: the part of a day's column that is scrolled out of sight is not under the pointer.
    private bool ClippedOut(Control zone, PointerEventArgs e)
    {
        if (this.hoursScroller is not { } scroller || !scroller.IsVisualAncestorOf(zone))
        {
            return false;
        }

        Point p = e.GetPosition(scroller);
        return p.Y < 0 || p.Y >= scroller.Bounds.Height;
    }

    private void Highlight(Control? zone)
    {
        if (ReferenceEquals(zone, this.hotZone))
        {
            return;
        }

        if (this.hotZone is Border old)
        {
            old.Opacity = 1;
        }

        this.hotZone = zone;
        if (zone is Border hot)
        {
            hot.Opacity = 0.6;
        }
    }
}
