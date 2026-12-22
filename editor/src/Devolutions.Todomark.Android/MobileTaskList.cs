namespace Devolutions.Todomark.Mobile;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Devolutions.Todomark.Mobile.Resources;
using Devolutions.Todomark.Views;

// The sheet as a phone list: its tasks in file order under its own headings, one row each. Tap the circle to finish a
// task, tap its words to type, swipe right for done and left for tomorrow, hold it for its details. Every change is a
// plain edit of the sheet's lines, made through its editor so undo and the save after it work as they do on a desktop.
public sealed class MobileTaskList : UserControl
{
    private readonly StackPanel chips = new() { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(16, 0, 16, 8) };

    private readonly StackPanel rows = new() { Margin = new Thickness(16, 0, 16, MobileUi.BarRoom) };

    private readonly ScrollViewer scroll;

    private readonly HashSet<string> folded = new(StringComparer.Ordinal);

    // Each heading drawn, with where it is: the + adds to the one at the top of the screen.
    private readonly List<(Control Header, TodoOutlineEntry? Section)> headers = [];

    private MobileSheet? sheet;

    private TextBox? editor;

    // What the open editor writes on commit: an existing task (its line), or a new one in a section after a line.
    private (int Line, bool IsNew, int? Section, int InsertAt, int Indent)? editing;

    private bool refreshPending;

    private bool committing;

    private bool menuOpen;

    public MobileTaskList()
    {
        this.scroll = new ScrollViewer
        {
            Content = this.rows,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };
        DockPanel root = new();
        ScrollViewer chipRow = MobileUi.ChipRow(this.chips);
        DockPanel.SetDock(chipRow, Dock.Top);
        root.Children.Add(chipRow);
        root.Children.Add(this.scroll);
        this.Content = root;

        // The keyboard came up and the list got shorter: the line being typed is brought back into sight, whenever the
        // resize lands (it can come after the keyboard says it is open).
        this.scroll.SizeChanged += (_, e) =>
        {
            if (this.editingRow is { } row && e.NewSize.Height < e.PreviousSize.Height)
            {
                Dispatcher.UIThread.Post(row.BringIntoView, DispatcherPriority.Background);
            }
        };
    }

    // The row of the line being typed, while it is.
    private Control? editingRow;

    // A task held or its (i) tapped: the host shows its details.
    public event Action<TodoTask>? DetailsRequested;

    // A change worth telling, with undo: "Done: Call the ISP".
    public event Action<string>? Toast;

    // The editor opened or closed: the host swaps the floating bar for the keyboard's bar.
    public event Action<bool>? EditingChanged;

    // A heading's + tapped: that section becomes where the capture line adds.
    public event Action<string?>? SectionPicked;

    // The section the capture line adds to, when it is in this sheet: its heading's + shows it.
    public string? TargetSection { get; set; }

    // Only show what matches: "today", "important", "planned", "#tag", or null for everything.
    public string? Filter { get; private set; }

    // The one section shown, picked from the chips or opened from Home, as SectionKey names it; LooseSection for the
    // tasks above the first heading; null shows them all.
    public string? Section { get; private set; }

    // The tasks above the first heading, shown alone: Home's "Tasks" row, and the chip of that name.
    public const string LooseSection = "\u0001";

    // How a chip or a pill remembers its section: by its name and, where several share a name, by which of them it is
    // in the sheet's order, so the second "Later" is not taken for the first. A name alone is the first of that name.
    public static string SectionKey(IReadOnlyList<TodoOutlineEntry> outline, int index)
    {
        string name = outline[index].Name;
        int before = 0;
        for (int i = 0; i < index; i++)
        {
            if (outline[i].Name == name)
            {
                before++;
            }
        }

        return before == 0 ? name : name + "\u0002" + before.ToString(CultureInfo.InvariantCulture);
    }

    public static string SectionName(string key) => key.Split('\u0002')[0];

    // Where the section a key names is in the outline now; -1 once it was renamed or removed.
    public static int SectionIndex(IReadOnlyList<TodoOutlineEntry> outline, string key)
    {
        for (int i = 0; i < outline.Count; i++)
        {
            if (SectionKey(outline, i) == key)
            {
                return i;
            }
        }

        return -1;
    }

    // Typed in the search at the top: words the titles must contain.
    public string Search { get; private set; } = string.Empty;

    public bool IsEditing => this.editor != null;

    public TextBox? Editor => this.editor;

    public void Attach(MobileSheet? next)
    {
        if (this.sheet != null)
        {
            this.sheet.ViewModel.PropertyChanged -= this.OnSheetChanged;
        }

        this.CloseEditor();
        this.sheet = next;
        this.DropUndo();
        this.folded.Clear();
        this.Section = null;
        if (next != null)
        {
            next.ViewModel.PropertyChanged += this.OnSheetChanged;
            // The finished tasks' section starts folded: they are kept, not looked at.
            string done = TodoActions.DoneSectionName(next.ViewModel.Document);
            if (done.Length > 0)
            {
                this.folded.Add(done);
            }
        }

        this.Refresh();
    }

    // Not on screen (List 2.0 is): drawn again only when it comes back, not at every key typed there.
    public bool Paused
    {
        get;
        set
        {
            bool resumed = field && !value;
            field = value;
            if (resumed)
            {
                this.Refresh();
            }
        }
    }

    public void SetFilter(string? filter)
    {
        this.Filter = filter;
        this.Refresh();
    }

    // A section's chip, or a section tapped on Home: only its lines show, from the top, unfolded. "All" (null) shows
    // every section again.
    public void SetSection(string? key)
    {
        // While typing: the line is written first.
        this.CommitEdit();
        this.Section = key;
        if (key != null && key != LooseSection)
        {
            this.folded.Remove(SectionName(key));
        }

        this.Refresh();
        this.scroll.Offset = default;
    }

    public void SetSearch(string text)
    {
        if (this.Search == text.Trim())
        {
            return;
        }

        this.CommitEdit();
        this.Search = text.Trim();
        this.Refresh();
    }

    private void OnSheetChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(TodoWorkspaceViewModel.Text) || this.committing)
        {
            return;
        }

        // Undo would put back a copy from before this change, losing it.
        this.DropUndo();
        if (this.editor != null)
        {
            this.sheetMoved = true;
        }

        // A sync or the plain-text screen changed the sheet: drawn again, but never under the user's typing.
        if (this.editor != null)
        {
            this.refreshPending = true;
            return;
        }

        if (!this.refreshPending && !this.Paused)
        {
            this.refreshPending = true;
            Dispatcher.UIThread.Post(this.Refresh, DispatcherPriority.Background);
        }
    }

    private TodoDocument? Doc => this.sheet?.ViewModel.Document;

    private string Me => this.sheet?.ViewModel.Me ?? string.Empty;

    // ---------- drawing ----------

    public void Refresh()
    {
        this.refreshPending = false;
        if (this.Paused)
        {
            return;
        }

        this.rows.Children.Clear();
        this.chips.Children.Clear();
        this.headers.Clear();
        if (this.Doc is not { } doc)
        {
            return;
        }

        List<(TodoOutlineEntry? Section, List<TodoTask> Tasks)> groups = Groups(doc);
        List<TodoOutlineEntry> outline = [.. groups.Where(static g => g.Section != null).Select(static g => g.Section!)];
        // Tasks above the first heading, in a sheet that has headings too: a group to show alone, as a section is.
        bool loose = groups.Count > 1 && groups[0].Section == null;
        // The section shown was renamed or removed (here, by a sync, in the plain text): every section shows again.
        if (this.Section != null && (this.Section == LooseSection ? !loose : SectionIndex(outline, this.Section) < 0))
        {
            this.Section = null;
        }

        int? shownLine = this.Section is { } shownKey && shownKey != LooseSection ? outline[SectionIndex(outline, shownKey)].Line : null;

        bool filtering = this.Filter != null || this.Search.Length > 0;
        // A filter on (Today from Home, or one picked in the menu) shows first and is turned off with a tap, so a list
        // showing two lines out of thirty says why.
        if (this.Filter is { } on)
        {
            string name = on switch
            {
                "today" => AppStrings.Filter_Today,
                "important" => AppStrings.Filter_Important,
                "planned" => AppStrings.Filter_Planned,
                _ => on,
            };
            this.chips.Children.Add(MobileUi.Chip(name + "  \u2715", true, () => this.SetFilter(null)));
        }

        // A section's chip shows that section alone; "All" shows them all. The one lit says which. The section shown is
        // also where the capture line adds, as when it is opened from Home: a line added would not be seen otherwise.
        this.chips.Children.Add(MobileUi.Chip(AppStrings.Section_All, this.Section == null, () => this.SetSection(null)));
        if (loose)
        {
            // The tasks above the first heading have their chip, as Home has a row for them.
            this.chips.Children.Add(MobileUi.Chip(AppStrings.Section_Tasks, this.Section == LooseSection, () => this.SetSection(LooseSection)));
        }

        for (int i = 0; i < outline.Count; i++)
        {
            string name = outline[i].Name;
            string chipKey = SectionKey(outline, i);
            this.chips.Children.Add(MobileUi.Chip(name, chipKey == this.Section, () =>
            {
                this.SetSection(chipKey);
                this.SectionPicked?.Invoke(name);
            }));
        }

        int shown = 0;
        foreach ((TodoOutlineEntry? section, List<TodoTask> tasks) in groups)
        {
            if (this.Section != null && (this.Section == LooseSection ? section != null : section?.Line != shownLine))
            {
                continue;
            }

            List<TodoTask> visible = filtering ? Flatten(tasks).Where(this.Matches).ToList() : tasks;
            if (filtering && visible.Count == 0)
            {
                continue;
            }

            bool isFolded = !filtering && section != null && this.folded.Contains(section.Name);
            if (section != null || groups.Count > 1)
            {
                this.AddHeader(doc, section, tasks, isFolded);
            }

            if (isFolded)
            {
                continue;
            }

            foreach (TodoTask task in visible)
            {
                this.AddTask(task, filtering ? 0 : task.Indent, recurse: !filtering);
                shown++;
            }

            if (!filtering && visible.Count == 0)
            {
                TextBlock empty = MobileUi.Text(AppStrings.Empty_Section, 14, "text-100");
                empty.Margin = new Thickness(44, 10, 0, 10);
                this.rows.Children.Add(empty);
            }
        }

        if (filtering && shown == 0)
        {
            TextBlock none = MobileUi.Text(AppStrings.Empty_Filter, 15, "text-200");
            none.Margin = new Thickness(0, 32, 0, 0);
            none.HorizontalAlignment = HorizontalAlignment.Center;
            this.rows.Children.Add(none);
        }
    }

    // The top-level tasks under each section, in file order; tasks before the first section come first. Sections are the
    // sheet's outline, as the desktop's side panel shows it: its headings, and the plain title lines over tasks.
    private static List<(TodoOutlineEntry? Section, List<TodoTask> Tasks)> Groups(TodoDocument doc)
    {
        List<TodoOutlineEntry> outline = TodoOutline.Build(doc);
        List<(TodoOutlineEntry?, List<TodoTask>)> groups = [];
        List<TodoTask> loose = doc.Tasks.Where(t => outline.Count == 0 || t.Line < outline[0].Line).ToList();
        if (loose.Count > 0 || outline.Count == 0)
        {
            groups.Add((null, loose));
        }

        for (int i = 0; i < outline.Count; i++)
        {
            int from = outline[i].Line;
            int to = i + 1 < outline.Count ? outline[i + 1].Line : int.MaxValue;
            groups.Add((outline[i], doc.Tasks.Where(t => t.Line > from && t.Line < to).ToList()));
        }

        return groups;
    }

    // Due by today, or planned for today ("@day=", as the desktop's Today view plans a day): what Home's Today counts.
    // The desktop's Today and Planned, rule for rule: a day picked, a scheduled or due day reached (a week or a month due
    // counts by its last day), never a task that has not started yet.
    public static bool IsToday(TodoTask task, TodoDocument doc) => TodoPlanning.IsToday(task, DateTime.Now, TodoPlanning.WeekStartsSunday(doc));

    public static bool IsPlanned(TodoTask task, TodoDocument doc) => TodoPlanning.PlannedBucket(task, DateTime.Now, TodoPlanning.WeekStartsSunday(doc)) != null;

    private static IEnumerable<TodoTask> Flatten(IEnumerable<TodoTask> tasks)
    {
        foreach (TodoTask task in tasks)
        {
            yield return task;
            foreach (TodoTask child in Flatten(task.Children))
            {
                yield return child;
            }
        }
    }

    private bool Matches(TodoTask task)
    {
        if (this.Search.Length > 0 && !this.Search.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => task.Text.Contains(w, StringComparison.CurrentCultureIgnoreCase)))
        {
            return false;
        }

        return this.Filter switch
        {
            null => true,
            "today" => this.Doc is { } doc && IsToday(task, doc),
            "important" => !task.IsClosed && task.Priority > 0,
            "planned" => this.Doc is { } plannedIn && IsPlanned(task, plannedIn),
            // A tag or a person, as written in the sheet ("@waiting", "#sam").
            _ => task.Tags.Any(t => string.Equals(t.Raw, this.Filter, StringComparison.OrdinalIgnoreCase)) || task.People.Any(p => string.Equals(p.Raw, this.Filter, StringComparison.OrdinalIgnoreCase)),
        };
    }

    public static DateTime? DueDate(TodoTask task) =>
        task.Due != null && DateTime.TryParseExact(task.Due.Replace('/', '-'), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime due) ? due : null;

    private void AddHeader(TodoDocument doc, TodoOutlineEntry? section, List<TodoTask> tasks, bool isFolded)
    {
        string name = section?.Name ?? AppStrings.Section_Tasks;
        List<TodoTask> all = Flatten(tasks).ToList();
        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), MinHeight = 44, Margin = new Thickness(0, 14, 0, 2) };
        TodoIcon chevron = MobileUi.Icon("chevron", 16, "text-200");
        chevron.RenderTransform = isFolded ? new RotateTransform(-90) : null;
        chevron.Margin = new Thickness(4, 0, 10, 0);
        grid.Children.Add(chevron);
        // iOS: a bold title over the group, as Reminders does. Android: Material 3's subheader, small and tinted.
        TextBlock title = MobileUi.IsApple ? MobileUi.Text(name, 19, "text-400", FontWeight.Bold) : MobileUi.Text(name, 14, "text-brand", FontWeight.Medium);
        title.TextWrapping = TextWrapping.NoWrap;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetColumn(title, 1);
        grid.Children.Add(title);
        TextBlock count = MobileUi.Text(string.Format(CultureInfo.CurrentCulture, AppStrings.Section_Count, all.Count(static t => t.IsClosed), all.Count), 13, "text-200");
        count.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(count, 2);
        grid.Children.Add(count);
        Button add = MobileUi.IconButton("plus", string.Format(CultureInfo.CurrentCulture, AppStrings.Section_Add, name), () =>
        {
            this.SectionPicked?.Invoke(section?.Name);
            this.StartNew(section);
        }, 20);
        ((TodoIcon)add.Content!).Res(TodoIcon.ForegroundProperty, "text-brand");
        if (section != null && section.Name == this.TargetSection)
        {
            // Where the capture line adds: its + sits in a tinted circle.
            add.Res(Button.BackgroundProperty, "accent-brand-100");
            add.CornerRadius = new CornerRadius(22);
            Avalonia.Automation.AutomationProperties.SetHelpText(add, AppStrings.Home_Target_Here);
        }
        Grid.SetColumn(add, 3);
        grid.Children.Add(add);

        Border header = new() { Child = grid, Background = Brushes.Transparent };
        header.Tapped += (_, e) =>
        {
            if (e.Source is Visual v && v.FindAncestorOfType<Button>() != null)
            {
                return;
            }

            this.CommitEdit();
            if (!this.folded.Remove(name))
            {
                this.folded.Add(name);
            }

            this.Refresh();
        };
        this.headers.Add((header, section));
        this.rows.Children.Add(header);
    }


    private void AddTask(TodoTask task, int indent, bool recurse)
    {
        if (this.editing is { IsNew: false } open && open.Line == task.Line)
        {
            this.rows.Children.Add(this.EditorRow(task.Text, indent, task));
        }
        else
        {
            this.rows.Children.Add(this.TaskRow(task, indent));
        }

        if (recurse)
        {
            foreach (TodoTask child in task.Children)
            {
                this.AddTask(child, child.Indent, recurse);
            }
        }

        // A new task typed right after this one (Return at the end of it).
        if (this.editing is { IsNew: true } next && next.InsertAt == task.End && next.Indent == task.Indent)
        {
            this.rows.Children.Add(this.EditorRow(string.Empty, next.Indent, null));
        }
    }

    private Control TaskRow(TodoTask task, int indent)
    {
        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("44,*,Auto"), MinHeight = 52 };

        Border circle = Circle(task);
        Border hit = new() { Child = circle, Width = 44, MinHeight = 44, Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Top };
        hit.Tapped += (_, e) =>
        {
            e.Handled = true;
            this.ToggleDone(task);
        };
        AsCheckBox(hit, task, () => this.ToggleDone(task));
        grid.Children.Add(hit);

        StackPanel words = new() { Spacing = 2, Margin = new Thickness(4, 13, 0, 13), VerticalAlignment = VerticalAlignment.Center };
        TextBlock title = MobileUi.Text(TaskRowText.Title(task), 16, task.IsClosed ? "text-100" : "text-400");
        if (task.IsClosed)
        {
            title.TextDecorations = TextDecorations.Strikethrough;
        }

        words.Children.Add(title);
        if (Meta(task) is { } meta)
        {
            words.Children.Add(meta);
        }

        Grid.SetColumn(words, 1);
        grid.Children.Add(words);

        // A photo taken for the line: small at its end, its details on a tap.
        if (this.ImageOf(task) is { } image)
        {
            Border thumb = new()
            {
                Width = 44,
                Height = 44,
                CornerRadius = new CornerRadius(8),
                ClipToBounds = true,
                Margin = new Thickness(8, 4, 0, 4),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new Image { Source = image, Stretch = Stretch.UniformToFill },
            };
            thumb.Tapped += (_, e) =>
            {
                e.Handled = true;
                this.CommitEdit();
                if (this.Current(task) is { } now)
                {
                    this.DetailsRequested?.Invoke(now);
                }
            };
            Grid.SetColumn(thumb, 2);
            grid.Children.Add(thumb);
        }

        // Behind the row, what a swipe does: done on the left as it moves right, tomorrow on the right as it moves left.
        Border doneSide = Behind(AppStrings.Swipe_Done, "check", "accent-success-500", HorizontalAlignment.Left);
        Border laterSide = Behind(AppStrings.Swipe_Tomorrow, "snooze", "accent-warning-500", HorizontalAlignment.Right);
        // iOS separates rows with a hairline that starts at the words; Material 3 lists have none.
        Panel face = new() { Children = { grid } };
        if (MobileUi.IsApple)
        {
            Border hairline = new() { Height = 0.5, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(48, 0, 0, 0) };
            hairline.Res(Border.BackgroundProperty, "border-200");
            face.Children.Add(hairline);
        }

        Border front = new() { Child = face, RenderTransform = new TranslateTransform() };
        front.Res(Border.BackgroundProperty, "fill-100");
        Panel row = new() { Children = { doneSide, laterSide, front }, Margin = new Thickness(indent * 6, 0, 0, 0), ClipToBounds = true };

        this.WireGestures(row, front, doneSide, laterSide, words, task);
        return row;
    }

    // The file of the first image the line links to, when it is there.
    public string? ImageFile(TodoTask task)
    {
        try
        {
            return TodoImages.FirstImage(task) is { } target && this.sheet?.Store?.Path is { } sheetPath ? TodoLinks.ResolveFile(target, sheetPath) : null;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // A link to a place the app may not read, or not a path at all: no picture.
            return null;
        }
    }

    // That image, small: decoded once per file and kept while the file is unchanged.
    private Bitmap? ImageOf(TodoTask task)
    {
        if (this.ImageFile(task) is not { } file)
        {
            return null;
        }

        try
        {
            DateTime stamp = System.IO.File.GetLastWriteTimeUtc(file);
            if (Thumbs.TryGetValue(file, out (DateTime Stamp, Bitmap Image) kept) && kept.Stamp == stamp)
            {
                return kept.Image;
            }

            using System.IO.FileStream stream = System.IO.File.OpenRead(file);
            Bitmap image = Bitmap.DecodeToWidth(stream, 132);
            Thumbs[file] = (stamp, image);
            return image;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException || MobilePlatform.IsError(ex))
        {
            return null;
        }
    }

    private static readonly Dictionary<string, (DateTime Stamp, Bitmap Image)> Thumbs = new(StringComparer.Ordinal);

    private static Border Behind(string label, string icon, string brush, HorizontalAlignment side)
    {
        StackPanel content = new() { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0) };
        content.Children.Add(MobileUi.Icon(icon, 20, "fill-100"));
        content.Children.Add(MobileUi.Text(label, 15, "fill-100", FontWeight.Bold));
        Border behind = new() { Child = content, IsVisible = false };
        return behind.Res(Border.BackgroundProperty, brush);
    }

    // The circle is drawn, not a CheckBox: it says so itself, with the task's name, and takes the focus and Space.
    public static void AsCheckBox(Border hit, TodoTask task, Action toggle)
    {
        hit.Focusable = true;
        Avalonia.Automation.AutomationProperties.SetControlTypeOverride(hit, Avalonia.Automation.Peers.AutomationControlType.CheckBox);
        Avalonia.Automation.AutomationProperties.SetName(hit, (task.IsClosed ? AppStrings.Swipe_Done + ": " : string.Empty) + TaskRowText.Title(task));
        hit.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Space or Key.Enter)
            {
                e.Handled = true;
                toggle();
            }
        };
    }

    // The status as a round box: blue and ticked when done, amber while it is under way, red or amber for priority.
    public static Border Circle(TodoTask task, double size = 24)
    {
        Border circle = new()
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            BorderThickness = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 14, 0, 0),
        };
        string border = task.IsDone ? "accent-brand-500"
            : task.IsClosed ? "text-100"
            : task.Status.Kind == TodoStatusKind.Active ? "accent-warning-500"
            : task.Priority >= 2 ? "accent-danger-500"
            : task.Priority == 1 ? "accent-warning-500"
            : "text-100";
        circle.Res(Border.BorderBrushProperty, border);
        if (task.IsDone)
        {
            circle.Res(Border.BackgroundProperty, "accent-brand-500");
            circle.Child = MobileUi.Icon("check", size * 0.62, "fill-100");
            ((TodoIcon)circle.Child).Thickness = 2.6;
        }
        else if (task.IsClosed)
        {
            circle.Child = MobileUi.Icon("close", size * 0.55, "text-100");
        }
        else if (task.Status.Kind == TodoStatusKind.Active)
        {
            circle.Res(Border.BackgroundProperty, "accent-warning-100");
            circle.Child = MobileUi.Icon("minus", size * 0.6, "accent-warning-600");
            ((TodoIcon)circle.Child).Thickness = 2.6;
        }
        else if (task.Char != ' ')
        {
            circle.Child = new TextBlock { Text = task.Char.ToString(), FontSize = size * 0.5, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                .Res(TextBlock.ForegroundProperty, "text-200");
        }

        return circle;
    }

    // One line under the title, plain text in a few colours, instead of the desktop's pills: date, size, tags, people.
    private static TextBlock? Meta(TodoTask task)
    {
        TextBlock meta = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap };
        meta.Res(TextBlock.ForegroundProperty, "text-200");
        void Add(string text, string? brush = null)
        {
            if (meta.Inlines!.Count > 0)
            {
                meta.Inlines.Add(new Avalonia.Controls.Documents.Run("   "));
            }

            Avalonia.Controls.Documents.Run run = new(text);
            if (brush != null)
            {
                run.Res(Avalonia.Controls.Documents.TextElement.ForegroundProperty, brush);
            }

            meta.Inlines.Add(run);
        }

        meta.Inlines = new Avalonia.Controls.Documents.InlineCollection();
        if (DueDate(task) is { } due && !task.IsClosed)
        {
            Add(DueText(due), due < DateTime.Today ? "accent-danger-500" : due == DateTime.Today ? "accent-warning-600" : null);
        }

        if (task.Estimate > 0)
        {
            Add("~" + (task.Estimate >= 60 ? (task.Estimate / 60) + "h" + (task.Estimate % 60 > 0 ? (task.Estimate % 60).ToString("00", CultureInfo.InvariantCulture) : string.Empty) : task.Estimate + "m"));
        }

        if (task.Category != null)
        {
            Add("@@" + task.Category, "accent-brand-500");
        }

        foreach (TodoMarker tag in task.NonTwinTags.Where(static t => t.Value == null && t.Name != null).Take(3))
        {
            Add(tag.Raw, "accent-success-500");
        }

        foreach (TodoMarker person in task.People.Where(static p => p.Name != null).Take(2))
        {
            Add(person.Raw, "accent-purple-500");
        }

        if (task.Notes.Count > 0)
        {
            Add(task.Notes.Count == 1 ? "1 note" : task.Notes.Count + " notes");
        }

        return meta.Inlines.Count > 0 ? meta : null;
    }

    public static string DueText(DateTime due)
    {
        DateTime today = DateTime.Today;
        if (due == today)
        {
            return AppStrings.Date_Today;
        }

        if (due == today.AddDays(1))
        {
            return AppStrings.Date_Tomorrow;
        }

        if (due > today && due < today.AddDays(7))
        {
            return CultureInfo.CurrentCulture.DateTimeFormat.GetDayName(due.DayOfWeek);
        }

        return due.ToString(due.Year == today.Year ? "d MMM" : "d MMM yyyy", CultureInfo.CurrentCulture);
    }

    // ---------- gestures ----------

    private void WireGestures(Panel row, Border front, Border doneSide, Border laterSide, Control words, TodoTask task)
    {
        Point? start = null;
        bool swiping = false;
        TranslateTransform shift = (TranslateTransform)front.RenderTransform!;

        row.PointerPressed += (_, e) =>
        {
            start = e.GetPosition(row);
            swiping = false;
        };
        row.PointerMoved += (_, e) =>
        {
            if (start is not { } from)
            {
                return;
            }

            Point now = e.GetPosition(row);
            double dx = now.X - from.X;
            double dy = now.Y - from.Y;
            if (!swiping)
            {
                // Sideways first: a vertical move belongs to the scroll.
                if (Math.Abs(dy) > 12 && Math.Abs(dy) > Math.Abs(dx))
                {
                    start = null;
                    return;
                }

                if (Math.Abs(dx) < 14)
                {
                    return;
                }

                swiping = true;
                e.Pointer.Capture(row);
            }

            shift.X = dx;
            doneSide.IsVisible = dx > 0;
            laterSide.IsVisible = dx < 0;
            e.Handled = true;
        };
        void End(PointerEventArgs e, bool cancelled)
        {
            if (!swiping)
            {
                start = null;
                return;
            }

            double dx = shift.X;
            start = null;
            swiping = false;
            e.Pointer.Capture(null);
            shift.X = 0;
            doneSide.IsVisible = laterSide.IsVisible = false;
            e.Handled = true;
            if (cancelled)
            {
                return;
            }

            double reach = Math.Min(120, row.Bounds.Width * 0.3);
            if (dx > reach)
            {
                this.SetDone(task, true);
            }
            else if (dx < -reach)
            {
                this.Snooze(task);
            }
        }

        row.PointerReleased += (_, e) => End(e, false);
        row.PointerCaptureLost += (_, _) =>
        {
            if (swiping)
            {
                shift.X = 0;
                doneSide.IsVisible = laterSide.IsVisible = false;
                swiping = false;
                start = null;
            }
        };
        // The whole row, not only the letters, opens the words for typing (the circle has its own tap).
        front.Tapped += (_, e) =>
        {
            if (e.Handled)
            {
                return;
            }

            e.Handled = true;
            this.StartEdit(task);
        };
        // A long press (or a right click) opens its details.
        row.ContextRequested += (_, e) =>
        {
            e.Handled = true;
            start = null;
            this.CommitEdit();
            this.DetailsRequested?.Invoke(task);
        };
    }

    // ---------- edits ----------

    // Writes the new lines through the editor (one undo step, saved and synced after), then draws the list again.
    public void Apply(List<string> lines)
    {
        if (this.sheet == null || this.Doc is not { } doc)
        {
            return;
        }

        this.committing = true;
        try
        {
            this.DropUndo();
            this.undoText = doc.Text;
            this.sheet.View.ReplaceText(string.Join(doc.Eol, lines));
        }
        finally
        {
            this.committing = false;
        }

        this.Refresh();
    }

    private string? undoText;

    // The toast's Undo is for the change it names: another change, or typing, takes it away.
    public event Action? UndoGone;

    private void DropUndo()
    {
        this.undoText = null;
        this.UndoGone?.Invoke();
    }

    // Puts back the text from before the last change made here: the toast's Undo.
    public bool Undo()
    {
        if (this.undoText is not { } before || this.sheet == null)
        {
            return false;
        }

        this.undoText = null;
        this.committing = true;
        try
        {
            this.sheet.View.ReplaceText(before);
        }
        finally
        {
            this.committing = false;
        }

        this.Refresh();
        return true;
    }

    // This task in the newest parse: a row's task is from the parse it was drawn from, and a commit just before may
    // have shifted the lines. Found by its words, the nearest to its old line; never whatever now sits on that line.
    public TodoTask? Current(TodoTask task) => this.Doc?.AllTasks()
        .Where(t => t.Text == task.Text && t.Char == task.Char)
        .OrderBy(t => Math.Abs(t.Line - task.Line))
        .FirstOrDefault();

    public void ToggleDone(TodoTask task) => this.SetDone(task, !task.IsClosed);

    // The capture line's words, to a section of this sheet by name (the inbox when null): one undo step, as any change
    // made in the list.
    public bool AddLine(string? sectionName, string text)
    {
        this.CommitEdit();
        if (this.Doc is not { } doc || text.Trim().Length == 0)
        {
            return false;
        }

        this.Apply(TodoActions.AddTo(doc, sectionName, text, DateTime.Now).Lines);
        return true;
    }

    private void SetDone(TodoTask task, bool done)
    {
        this.CommitEdit();
        if (this.Doc is not { } doc || this.Current(task) is not { } now || now.IsClosed == done)
        {
            return;
        }

        this.Apply(TodoActions.ToggleDone(doc, now, this.Me, DateTime.Now));
        this.Toast?.Invoke(string.Format(CultureInfo.CurrentCulture, done ? AppStrings.Toast_Done : AppStrings.Toast_Reopened, TaskRowText.Title(now)));
    }

    private void Snooze(TodoTask task)
    {
        this.CommitEdit();
        if (this.Doc is not { } doc || this.Current(task) is not { } now)
        {
            return;
        }

        string date = DateTime.Today.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        this.Apply(TodoEdits.SetText(doc.Lines, now.Line, TodoEdits.SetDue(now.Text, date)));
        this.Toast?.Invoke(string.Format(CultureInfo.CurrentCulture, AppStrings.Toast_Snoozed, TaskRowText.Title(now)));
    }

    // ---------- typing in the list ----------

    // + in a heading, or the round + with no heading chosen: a new empty row at the end of that section.
    public void StartNew(TodoOutlineEntry? section)
    {
        this.CommitEdit();
        if (this.Doc is not { } doc)
        {
            return;
        }

        // No section picked: the sheet's inbox, or its first open section, as the capture line would add.
        if (section == null)
        {
            List<TodoOutlineEntry> outline = TodoOutline.Build(doc);
            string? name = TodoOutline.DefaultAddSection(doc, outline);
            section = outline.FirstOrDefault(e => e.Name == name);
        }

        this.Filter = null;
        this.Search = string.Empty;
        // One section showing, and the new row goes to another: that one shows instead, so the row can be seen.
        if (this.Section != null)
        {
            List<TodoOutlineEntry> sections = TodoOutline.Build(doc);
            int found = section == null ? -1 : sections.FindIndex(e => e.Line == section.Line);
            this.Section = found < 0 ? null : SectionKey(sections, found);
        }

        if (section != null)
        {
            this.folded.Remove(section.Name);
        }

        this.editing = (-1, true, section?.Line, -1, 0);
        this.RememberEdit();
        this.Refresh();
        // At the end of its section: after its last row, before the next heading.
        Control box = this.EditorRow(string.Empty, 0, null);
        int at = this.EndOfSection(section);
        this.rows.Children.Insert(at, box);
        this.FocusEditor(box);
    }

    // The section whose heading is at the top of the screen, for the round +.
    public TodoOutlineEntry? SectionInView()
    {
        TodoOutlineEntry? best = this.headers.Count > 0 ? this.headers[0].Section : null;
        foreach ((Control header, TodoOutlineEntry? section) in this.headers)
        {
            if (header.TranslatePoint(default, this.rows) is { } at && at.Y <= this.scroll.Offset.Y + 24)
            {
                best = section;
            }
        }

        return best;
    }

    private int EndOfSection(TodoOutlineEntry? section)
    {
        int index = this.headers.FindIndex(h => h.Section?.Line == section?.Line);
        if (index < 0)
        {
            return this.rows.Children.Count;
        }

        if (index + 1 < this.headers.Count)
        {
            int next = this.rows.Children.IndexOf(this.headers[index + 1].Header);
            // Before an empty section's "Nothing here yet".
            return next;
        }

        return this.rows.Children.Count;
    }

    private void StartEdit(TodoTask task)
    {
        this.CommitEdit();
        if (this.Current(task) is not { } now)
        {
            return;
        }

        this.editing = (now.Line, false, now.Section?.Line, -1, now.Indent);
        this.RememberEdit();
        this.Refresh();
        if (this.editor?.Parent?.Parent is Control box)
        {
            this.FocusEditor(box);
        }
    }

    private Control EditorRow(string text, int indent, TodoTask? task)
    {
        TextBox box = new TextBox
        {
            Text = text,
            PlaceholderText = AppStrings.New_Placeholder,
            FontSize = MobileUi.Native(16),
            AcceptsReturn = false,
            TextWrapping = TextWrapping.Wrap,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Padding = new Thickness(4, 13),
            VerticalContentAlignment = VerticalAlignment.Center,
        }.Flat();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                this.CommitEdit(andNext: true);
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                this.CommitEdit();
            }
        };
        box.LostFocus += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            // Off to a menu of the keyboard's bar: still typing. Anywhere else: written.
            if (this.editor == box && !box.IsFocused && !this.menuOpen)
            {
                this.CommitEdit();
            }
        }, DispatcherPriority.Background);
        this.editor = box;

        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("44,*,Auto"), MinHeight = 52 };
        Border circle = task != null ? Circle(task) : new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 14, 0, 0) }.Res(Border.BorderBrushProperty, "text-100");
        grid.Children.Add(circle);
        Grid.SetColumn(box, 1);
        grid.Children.Add(box);
        if (task != null)
        {
            Button info = MobileUi.IconButton("info", AppStrings.Details_Section, () =>
            {
                TodoTask t = task;
                this.CommitEdit();
                if (this.Current(t) is { } now)
                {
                    this.DetailsRequested?.Invoke(now);
                }
            }, 22);
            info.Focusable = false;
            ((TodoIcon)info.Content!).Res(TodoIcon.ForegroundProperty, "text-brand");
            Grid.SetColumn(info, 2);
            grid.Children.Add(info);
        }

        Border row = new() { Child = grid, Margin = new Thickness(indent * 6 - 16, 0, -16, 0), Padding = new Thickness(16, 0) };
        row.Res(Border.BackgroundProperty, "accent-brand-100");
        return row;
    }

    private void FocusEditor(Control row)
    {
        this.EditingChanged?.Invoke(true);
        this.editingRow = row;
        Dispatcher.UIThread.Post(() =>
        {
            row.BringIntoView();
            if (this.editor is { } box)
            {
                box.Focus();
                box.CaretIndex = box.Text?.Length ?? 0;
            }
        }, DispatcherPriority.Background);
    }

    // The keyboard's bar works on the line being typed: a date, a priority, a tag.
    public void EditText(Func<string, string> change)
    {
        if (this.editor is not { } box)
        {
            return;
        }

        box.Text = change(box.Text ?? string.Empty);
        box.CaretIndex = box.Text.Length;
        box.Focus();
    }

    // While a menu of the keyboard's bar is open the line stays open, though the box lost the focus.
    public void MenuOpened(bool open)
    {
        this.menuOpen = open;
        if (!open)
        {
            this.editor?.Focus();
        }
    }

    // The section a new task goes into, from the keyboard's bar.
    public void SetNewSection(TodoOutlineEntry? section)
    {
        if (this.editing is { IsNew: true } open)
        {
            string text = this.editor?.Text ?? string.Empty;
            this.CloseEditor();
            this.StartNew(section);
            this.EditText(_ => text);
        }
        else if (this.editing is { IsNew: false } edit && this.Doc is { } doc)
        {
            this.CommitEdit();
            if (doc.AllTasks().FirstOrDefault(t => t.Line == edit.Line) is { } task && this.Doc is { } fresh)
            {
                (List<string> lines, _) = TodoEdits.MoveToSection(fresh, task.Line, task.End, section?.Line, null);
                this.Apply(lines);
                this.Toast?.Invoke(string.Format(CultureInfo.CurrentCulture, AppStrings.Toast_Moved, section?.Name ?? AppStrings.Section_Tasks));
            }
        }
    }

    public TodoTask? EditedTask => this.editing is { IsNew: false } open ? this.Doc?.AllTasks().FirstOrDefault(t => t.Line == open.Line) : null;

    // Writes what was typed. Return goes on to a new task under it, as in a note.
    public void CommitEdit(bool andNext = false)
    {
        if (this.editing is not { } open || this.editor is not { } box || this.Doc is not { } doc)
        {
            this.CloseEditor();
            return;
        }

        string text = (box.Text ?? string.Empty).Trim();
        this.CloseEditor();
        open = this.Relocate(open, doc);
        TodoOutlineEntry? section = open.Section is int s ? TodoOutline.Build(doc).FirstOrDefault(h => h.Line == s) : null;
        int? nextAt = null;
        int indent = open.Indent;
        if (open.IsNew)
        {
            if (text.Length > 0)
            {
                string body = (TodoSettings.IsOn(doc, TodoSettings.TypedDates) ? TodoPlanning.WithTypedDate(text, DateTime.Now) : null) ?? text;
                List<string> lines;
                if (open.InsertAt >= 0)
                {
                    lines = TodoEdits.Insert(doc.Lines, open.InsertAt, new string(' ', indent) + "[ ] " + body);
                    nextAt = open.InsertAt + 1;
                }
                else
                {
                    lines = TodoActions.QuickAdd(doc, body, DateTime.Now, section?.Line);
                }

                this.Apply(lines);
                if (andNext && nextAt == null)
                {
                    this.StartNew(this.Doc is { } now && section != null ? TodoOutline.Build(now).FirstOrDefault(h => h.Name == section.Name) : null);
                    return;
                }
            }
        }
        else if (doc.AllTasks().FirstOrDefault(t => t.Line == open.Line) is { } task)
        {
            if (text.Length > 0 && text != task.Text)
            {
                string body = (TodoSettings.IsOn(doc, TodoSettings.TypedDates) ? TodoPlanning.WithTypedDate(text, DateTime.Now) : null) ?? text;
                this.Apply(TodoEdits.SetText(doc.Lines, task.Line, body));
            }

            nextAt = (this.Doc?.AllTasks().FirstOrDefault(t => t.Line == task.Line)?.End) ?? task.End;
            indent = task.Indent;
        }

        if (andNext && nextAt is int at && (text.Length > 0 || !open.IsNew))
        {
            this.editing = (-1, true, section?.Line, at, indent);
            this.RememberEdit();
            this.Refresh();
            if (this.editor?.Parent?.Parent is Control row)
            {
                this.FocusEditor(row);
            }

            return;
        }

        if (this.refreshPending)
        {
            this.Refresh();
        }
        else if (!open.IsNew || text.Length == 0)
        {
            this.Refresh();
        }
    }

    // What an edit points at, by its words rather than its line number: a sync can move lines while one types.
    private (string? Line, string? Section, string? Before) remembered;

    private bool sheetMoved;

    private void RememberEdit()
    {
        this.DropUndo();
        this.sheetMoved = false;
        if (this.editing is not { } open || this.Doc is not { } doc)
        {
            return;
        }

        string? At(int line) => line >= 0 && line < doc.Lines.Count ? doc.Lines[line] : null;
        this.remembered = (open.IsNew ? null : At(open.Line), TodoOutline.Build(doc).FirstOrDefault(h => h.Line == open.Section)?.Name, open.InsertAt > 0 ? At(open.InsertAt - 1) : null);
    }

    // After a change from elsewhere: the edited line, the line it was typed under and its section, found again by their text.
    // An edited line that is gone becomes a new task, so the words typed are never lost.
    private (int Line, bool IsNew, int? Section, int InsertAt, int Indent) Relocate((int Line, bool IsNew, int? Section, int InsertAt, int Indent) open, TodoDocument doc)
    {
        if (!this.sheetMoved)
        {
            return open;
        }

        this.sheetMoved = false;
        // Of several lines that read the same, the nearest to where it was: one that never moved is itself.
        int Find(string? raw, int near)
        {
            int best = -1;
            for (int i = 0; raw != null && i < doc.Lines.Count; i++)
            {
                if (doc.Lines[i] == raw && (best < 0 || Math.Abs(i - near) < Math.Abs(best - near)))
                {
                    best = i;
                }
            }

            return best;
        }

        int? section = this.remembered.Section is { } name ? TodoOutline.Build(doc).FirstOrDefault(h => h.Name == name)?.Line : null;
        if (!open.IsNew)
        {
            int line = Find(this.remembered.Line, open.Line);
            return line >= 0 ? (line, false, section, -1, open.Indent) : (-1, true, section, -1, 0);
        }

        int before = open.InsertAt > 0 ? Find(this.remembered.Before, open.InsertAt - 1) : -1;
        return (-1, true, section, before >= 0 ? before + 1 : -1, before >= 0 ? open.Indent : 0);
    }

    private void CloseEditor()
    {
        bool was = this.editor != null;
        this.editor = null;
        this.editingRow = null;
        this.editing = null;
        this.menuOpen = false;
        if (was)
        {
            this.EditingChanged?.Invoke(false);
        }
    }
}
