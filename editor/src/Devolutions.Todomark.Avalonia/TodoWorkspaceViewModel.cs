namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Devolutions.Todomark.Views.Resources;
using static Devolutions.Todomark.Views.ViewText;



public sealed class TodoNavItem(string key, string name) : ObservableObject
{
    private int count;

    public string Key { get; } = key;

    public string Name { get; } = name;

    public int Count
    {
        get => this.count;
        set
        {
            if (this.SetProperty(ref this.count, value))
            {
                this.OnPropertyChanged(nameof(this.CountText));
            }
        }
    }

    // A separator line between the layouts (List, Board), the built-in filters and the saved views.
    public bool IsSeparator => this.Key.Length == 0;

    public bool IsItem => !this.IsSeparator;

    public bool IsSaved { get; init; }

    // The search being shown, listed under the views until it ends, with a button to pin it as a saved view.
    public bool IsSearch => this.Key == TodoWorkspaceViewModel.SearchKey;

    public string Icon => this.Key switch
    {
        TodoWorkspaceViewModel.SearchKey => "search",
        TodoWorkspaceViewModel.ListKey => "list",
        TodoWorkspaceViewModel.BoardKey => "board",
        TodoWorkspaceViewModel.CalendarKey => "calendar",
        TodoViews.Today => "today",
        TodoViews.Planned => "planned",
        TodoViews.Important => "important",
        _ => "view",
    };

    public string CountText => this.Key == TodoWorkspaceViewModel.ListKey || this.count == 0 ? string.Empty : this.count.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

// A heading or title in the side panel's Sections list; a click goes to its line in the list. A section with subsections
// counts theirs too and has a chevron that folds them; chevrons and colour dots take room only on a sheet that uses them.
public sealed class TodoSectionItem(TodoOutlineEntry entry, bool chevronRoom = false, bool collapsed = false, bool dotRoom = false)
{
    public TodoOutlineEntry Entry { get; } = entry;

    public string Name => this.Entry.Name;

    public bool Collapsed { get; } = collapsed;

    private int Open => this.Entry.HasChildren ? this.Entry.TotalOpen : this.Entry.Open;

    private int Closed => this.Entry.HasChildren ? this.Entry.TotalClosed : this.Entry.Closed;

    // The open tasks; a section with none (Done) shows its closed ones, paler, so it never looks empty.
    public string CountText => (this.Open > 0 ? this.Open : this.Closed) is var n and > 0 ? n.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;

    public double CountOpacity => this.Open > 0 ? 1 : 0.55;

    public global::Avalonia.Thickness Indent => new(Math.Max(0, this.Entry.Level - 1) * 12, 0, 0, 0);

    public bool ShowChevronRoom => chevronRoom;

    public bool HasChevron => this.Entry.HasChildren;

    public string ChevronGlyph => this.Collapsed ? "\u25B8" : "\u25BE";

    public bool ShowDotRoom => dotRoom;

    public global::Avalonia.Media.IBrush? DotBrush => TodoRowViewModel.BrushOf(this.Entry.Color);

    public double DotOpacity => this.Entry.Inherited ? 0.45 : 1;

    public string Tip => this.Entry.Path;

    // What a screen reader says for the row: its path, and folded or not when it has subsections (Left and Right).
    public string AccessibleName => this.Entry.HasChildren
        ? this.Entry.Path + ", " + (this.Collapsed ? Resources.WorkspaceStrings.Sections_Collapsed : Resources.WorkspaceStrings.Sections_Expanded)
        : this.Entry.Path;
}

// One fact of a task on a board card: its due date, estimate, subtasks... Icon is a TodoIcon kind, or null.
public sealed record TodoCardChip(string Text, string Tip, string? Icon = null, bool IsOverdue = false, bool IsToday = false, global::Avalonia.Media.IBrush? Dot = null)
{
    public bool HasIcon => this.Icon != null;

    public bool HasDot => this.Dot != null;
}

// A tag on a card, as the list draws it: purple, or the colour picked for tags in Appearance > Badge colours.
public sealed record TodoCardTag(string Text, string Tip, global::Avalonia.Media.IBrush? Foreground, global::Avalonia.Media.IBrush? Background)
{
    public bool IsCustom => this.Foreground != null;
}

public sealed record TodoCardPerson(string Name)
{
    public string Initials => this.Name.Length <= 2 ? this.Name.ToUpperInvariant() : this.Name[..2].ToUpperInvariant();

    public string Tip => "#" + this.Name;
}

public sealed class TodoRowViewModel(TodoTask task, string? why, bool blocked, string? blockedBy, bool showSection = true) : ObservableObject
{
    // The card colours, by name as @color writes them. Mid tones that read on a light and on a dark card.
    private static readonly Dictionary<string, global::Avalonia.Media.IBrush> ColorBrushes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["green"] = global::Avalonia.Media.Brush.Parse("#22A06B"),
        ["yellow"] = global::Avalonia.Media.Brush.Parse("#E2B203"),
        ["orange"] = global::Avalonia.Media.Brush.Parse("#E8772B"),
        ["red"] = global::Avalonia.Media.Brush.Parse("#E5484D"),
        ["purple"] = global::Avalonia.Media.Brush.Parse("#8F7EE7"),
        ["blue"] = global::Avalonia.Media.Brush.Parse("#388BFF"),
    };

    public static global::Avalonia.Media.IBrush? BrushOf(string? color) => color != null && ColorBrushes.TryGetValue(color, out global::Avalonia.Media.IBrush? brush) ? brush : null;

    // A row of the search's results: a click on its words goes to its line. In the other views it edits the task there.
    public bool IsSearchResult { get; init; }

    public string ClickName => this.IsSearchResult ? WorkspaceStrings.Row_ShowInList : WorkspaceStrings.Row_Edit_Name;

    // One pill per colour, in the order the line writes them.
    public List<global::Avalonia.Media.IBrush> ColorBrushList => [.. TodoTaskStyle.ColorsOf(this.Task).Select(BrushOf).OfType<global::Avalonia.Media.IBrush>()];

    public bool HasColor => TodoTaskStyle.ColorsOf(this.Task).Count > 0;

    // The written @progress, else the share of closed subtasks.
    public int Progress => TodoTaskStyle.ShownProgress(this.Task) ?? 0;

    public bool HasProgress => TodoTaskStyle.ShownProgress(this.Task) != null;

    public string ProgressText => this.Progress.ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";

    public IReadOnlyList<TodoCardPerson> People => [.. this.Task.People.Select(static p => p.Name ?? string.Empty).Where(static n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(4).Select(static n => new TodoCardPerson(n))];

    public bool HasPeople => this.People.Count > 0;

    public bool HasFooter => this.HasProgress || this.HasPeople;

    // set weekstart = sunday: a week due date then ends on Saturday.
    public bool WeekStartsSunday { get; init; }

    // The facts under a card's title, each in its own chip. The list rows keep the one-line Details.
    public IReadOnlyList<TodoCardChip> Chips
    {
        get
        {
            List<TodoCardChip> chips = [];
            if (this.Task.Due is { } due)
            {
                DateOnly today = DateOnly.FromDateTime(DateTime.Now);
                DateOnly? end = TodoPlanning.DueEnd(due, this.WeekStartsSunday);
                bool open = !this.Task.IsClosed;
                string shown = DateOnly.TryParseExact(due, "yyyy-MM-dd", out DateOnly day)
                    ? day.ToString(day.Year == today.Year ? ViewStrings.Date_Short : ViewStrings.Date_ShortYear, DateCulture)
                    : due;
                bool overdue = open && end < today;
                bool isToday = open && end == today;
                chips.Add(new TodoCardChip(shown, overdue ? Fmt(ViewStrings.Chip_Overdue_Tip, due) : isToday ? ViewStrings.Chip_DueToday_Tip : Fmt(ViewStrings.Due_Set, due), "planned", overdue, isToday));
            }

            if (this.Task.Children.Count > 0)
            {
                int closed = this.Task.Children.Count(static c => c.IsClosed);
                chips.Add(new TodoCardChip(closed + "/" + this.Task.Children.Count, Fmt(ViewStrings.Chip_Subtasks_Tip, closed, this.Task.Children.Count), "check"));
            }

            if (this.Task.Estimate > 0)
            {
                chips.Add(new TodoCardChip("~" + TodoPlanning.FormatMinutes(this.Task.Estimate), ViewStrings.Chip_Estimate_Tip));
            }

            if (this.Task.Priority > 0)
            {
                chips.Add(new TodoCardChip(new string('!', this.Task.Priority), Fmt(ViewStrings.Chip_Priority_Tip, this.Task.Priority), IsToday: this.Task.Priority == 2, IsOverdue: this.Task.Priority == 3));
            }

            if (this.Task.Category != null)
            {
                chips.Add(new TodoCardChip("@@" + this.Task.Category, ViewStrings.Chip_Category_Tip));
            }

            int notes = this.Task.Notes.Count + (this.Task.Description.Count > 0 ? 1 : 0);
            if (notes > 0)
            {
                chips.Add(new TodoCardChip("≡ " + notes, ViewStrings.Chip_Notes_Tip));
            }

            if (blockedBy != null)
            {
                chips.Add(new TodoCardChip(Fmt(ViewStrings.Waits_For, "^" + blockedBy), ViewStrings.Chip_Blocked_Tip, "warning"));
            }

            if (this.SheetName != null)
            {
                chips.Add(new TodoCardChip(this.SheetName, ViewStrings.Chip_Sheet_Tip, "file"));
            }

            if (this.Task.Section != null && showSection)
            {
                chips.Add(new TodoCardChip(TodoSections.PathText(this.Task.Section), ViewStrings.Chip_Section_Tip, Dot: this.SectionDot));
            }

            return chips;
        }
    }

    public bool HasChips => this.Chips.Count > 0;

    // The task's own tags (@backend, @sprint=3), which the title leaves out. The parser's NonTwinTags already leave out a
    // field written as a tag with a valid value (@due=2027-01-04); a tag only named like one (@estimate=soon) stays.
    // Left out here too: a tag used as a word in the sentence (it stays in the title), valid colours and progress (the
    // card's bars), and the stamps "set done" writes (@done=<date>, @from).
    public IReadOnlyList<TodoCardTag> Tags
    {
        get
        {
            global::Avalonia.Media.Color? custom = TodoAppearance.ColorFor("Tag");
            global::Avalonia.Media.IBrush? fore = custom is { } c ? new global::Avalonia.Media.SolidColorBrush(c) : null;
            global::Avalonia.Media.IBrush? back = custom is { } w ? new global::Avalonia.Media.SolidColorBrush(global::Avalonia.Media.Color.FromArgb(0x2E, w.R, w.G, w.B)) : null;
            // In words like the list's pills ("day today", not "@day=2026-12-18"); the tooltip keeps what the file says.
            string today = DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            return [.. this.Task.NonTwinTags.Where(this.IsCardTag).Select(m => new TodoCardTag(TodoPreviewGenerator.TagText(m, today), m.Raw, fore, back))];
        }
    }

    public bool HasTags => this.Tags.Count > 0;

    private bool IsCardTag(TodoMarker marker) => marker is { Name: { } name }
        && !(name.Equals("color", StringComparison.OrdinalIgnoreCase) && TodoTaskStyle.IsColor(marker.Value))
        && !(name.Equals("progress", StringComparison.OrdinalIgnoreCase) && TodoTaskStyle.ProgressOf(marker.Value) >= 0)
        && !(name.Equals("done", StringComparison.OrdinalIgnoreCase) && marker.Value is { Length: >= 10 } done && TodoPlanning.ParseIso(done[..10]) != null)
        && !name.Equals("from", StringComparison.OrdinalIgnoreCase)
        && !(marker.Value == null && TodoParser.IsInSentence(this.Task.Text, marker, this.Task.Markers));
    private bool isEditing;

    private string editText = string.Empty;

    public TodoTask Task { get; private set; } = task;

    // The same task in the sheet's new version, for a card the board keeps after an edit that left it unchanged
    // (PatchBoard): drags and edits then work on the current document, and nothing is drawn again.
    public void Rebind(TodoTask same) => this.Task = same;

    // Edited in place in a filtered view: the text after the box, as written in the file.
    public bool IsEditing
    {
        get => this.isEditing;
        set => this.SetProperty(ref this.isEditing, value);
    }

    public string EditText
    {
        get => this.editText;
        set => this.SetProperty(ref this.editText, value);
    }

    // The task's line when the edit began: the edit is written back only to that same line.
    public string? EditOriginal { get; set; }

    // A board card edits its words without its @color tags (the card shows them as pills): what the box held at the
    // start, and the colours put back on save.
    public string? EditShown { get; set; }

    public List<string> EditColors { get; set; } = [];

    public int Line => this.Task.Line;

    // A row of another open sheet in an "All open sheets" view: its edits go to that sheet. Null for this sheet's rows.
    public TodoWorkspaceViewModel? Owner { get; init; }

    public string? SheetName { get; init; }

    // The task's first linked image, resolved against the sheet; a board card shows it under the text.
    public string? ImageFile { get; init; }

    private global::Avalonia.Media.Imaging.Bitmap? image;

    private bool imageLoaded;

    // Decoded on first display, at card width, so a board of screenshots stays light; off the UI thread, so a board
    // full of them scrolls without a stall per card. The card shows its pill until the picture is ready.
    public global::Avalonia.Media.Imaging.Bitmap? Image
    {
        get
        {
            if (!this.imageLoaded && this.ImageFile is { } file)
            {
                this.imageLoaded = true;
                _ = System.Threading.Tasks.Task.Run(() =>
                {
                    global::Avalonia.Media.Imaging.Bitmap? decoded;
                    try
                    {
                        decoded = Devolutions.Todomark.Views.TodoWorkspaceView.DecodeAtMost(file, 720);
                    }
                    catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
                    {
                        decoded = null;
                    }

                    global::Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        this.image = decoded;
                        this.OnPropertyChanged(nameof(this.Image));
                    });
                });
            }

            return this.image;
        }
    }

    public bool HasImage => this.ImageFile != null;

    public string ImageName => "🖼 " + System.IO.Path.GetFileName(this.ImageFile ?? string.Empty);

    // Leading "{Group}" badges are drawn apart (Badges), in front of the title.
    public string Title
    {
        get
        {
            string title = this.Task.Title.Length > 0 ? TaskRowText.Title(this.Task) : this.Task.Text;
            string words = TodoLabels.WithoutBadges(title);
            return words.Length > 0 ? words : title;
        }
    }

    // A task that is nothing but badges keeps them in its title instead.
    public IReadOnlyList<string> Badges => TodoLabels.WithoutBadges(this.Task.Text).Length == 0 ? [] : [.. TodoLabels.Badges(this.Task.Text).Select(static b => b.Name)];

    public bool HasBadges => this.Badges.Count > 0;

    public string Box => this.Task.BoxGlyph;

    public bool IsClosed => this.Task.IsClosed;

    // Dropped and other closed-but-not-done statuses: an outlined box, paler than a done one.
    public bool IsDropped => this.Task.IsClosed && !this.Task.IsDone;

    public bool IsActive => this.Task.Status.Kind == TodoStatusKind.Active;

    public bool IsBlocked { get; } = blocked;

    public string? BlockedBy => blockedBy;

    public double RowOpacity => this.IsBlocked || this.IsClosed ? 0.55 : 1;

    public string? Why { get; } = why;

    public bool HasWhy => this.Why != null;

    public string Details
    {
        get
        {
            List<string> parts = [];
            if (this.SheetName != null)
            {
                parts.Add("📄 " + this.SheetName);
            }

            if (this.Task.Due != null)
            {
                parts.Add("→ " + this.Task.Due);
            }

            if (this.Task.Estimate > 0)
            {
                parts.Add("~" + TodoPlanning.FormatMinutes(this.Task.Estimate));
            }

            if (this.Task.Priority > 0)
            {
                parts.Add(new string('!', this.Task.Priority));
            }

            if (this.Task.Category != null)
            {
                parts.Add("@@" + this.Task.Category);
            }

            if (blockedBy != null)
            {
                parts.Add("⛔ " + Fmt(ViewStrings.Waits_For, "^" + blockedBy));
            }

            // A coloured section shows as its own chip beside these facts; one without a colour stays plain text.
            if (this.Task.Section != null && showSection && !this.HasSectionChip)
            {
                parts.Add(Fmt(ViewStrings.Details_InSection, TodoSections.PathText(this.Task.Section)));
            }

            return string.Join("   ", parts);
        }
    }

    // The sheet's header, for what a section carries there (its colour).
    public TodoHeader? Header { get; init; }

    private string? SectionColor => this.Header != null && this.Task.Section != null ? TodoSections.ColorOf(this.Header, this.Task.Section).Color : null;

    private global::Avalonia.Media.IBrush? SectionDot => BrushOf(this.SectionColor);

    public bool HasSectionChip => showSection && this.Task.Section != null && this.SectionColor != null;

    public bool HasDetailsLine => this.HasSectionChip || this.Details.Length > 0;

    public string SectionChipText => this.Task.Section != null ? TodoSections.PathText(this.Task.Section) : string.Empty;

    public global::Avalonia.Media.IBrush? SectionChipDot => this.SectionDot;

    // The section's colour, faint, behind its path.
    public global::Avalonia.Media.IBrush? SectionChipBackground => this.SectionDot is global::Avalonia.Media.ISolidColorBrush solid
        ? new global::Avalonia.Media.SolidColorBrush(solid.Color, 0.16)
        : null;
}

public sealed class TodoBoardColumnViewModel : ObservableObject
{
    // A closed column (done, dropped) shows this many cards at first, and this many more each time it is asked: a card
    // costs a few hundred kilobytes, so building thousands of done ones takes seconds and gigabytes.
    public const int ClosedLimit = 20;

    public const int ClosedPage = 100;

    private bool isAdding;

    private string addText = string.Empty;

    public TodoBoardColumnViewModel(TodoBoardColumn column, IReadOnlyList<TodoTask> tasks, Func<TodoTask, TodoRowViewModel> row, int closedShown = ClosedLimit, Action? showMore = null, string lane = "", Action<TodoBoardColumnViewModel>? startAdd = null)
    {
        this.Lane = lane;
        this.StartAddCommand = new RelayCommand(_ => startAdd?.Invoke(this));
        this.Name = column.Status.Name + "  [" + column.Status.Char + "]";
        this.Status = column.Status.Char;
        this.StatusName = column.Status.Name;
        // A closed column lists the most recently closed first (by @done; undated ones after, in file order), so its first
        // cards are the last ones done.
        bool closed = column.Status.Kind == TodoStatusKind.Closed;
        this.IsClosed = closed;
        IEnumerable<TodoTask> ordered = closed ? tasks.OrderByDescending(static t => TodoArchive.ClosedAt(t) ?? DateTime.MinValue) : tasks;
        int shown = closed ? Math.Min(tasks.Count, closedShown) : tasks.Count;
        this.Rows = [.. ordered.Take(shown).Select(row)];
        this.Total = tasks.Count;
        this.ShowMoreCommand = new RelayCommand(_ => showMore?.Invoke());
    }

    public string Name { get; }

    public char Status { get; }

    public string StatusName { get; }

    // Observable so an edit that changes cards in place swaps those cards alone (TodoWorkspaceViewModel.PatchBoard).
    public System.Collections.ObjectModel.ObservableCollection<TodoRowViewModel> Rows { get; }

    public int Total { get; }

    public string CountText => this.Total.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public bool HasMore => this.Total > this.Rows.Count;

    public string MoreText => Fmt(ViewStrings.Board_ShowMore, Math.Min(ClosedPage, this.Total - this.Rows.Count).ToString("N0", System.Globalization.CultureInfo.CurrentCulture));

    public System.Windows.Input.ICommand ShowMoreCommand { get; }

    public string Lane { get; }

    public bool IsClosed { get; }

    // Lane and status: the same column again after the board is rebuilt.
    public string Key => this.Lane + "\n" + this.Status;

    public bool IsAdding
    {
        get => this.isAdding;
        set => this.SetProperty(ref this.isAdding, value);
    }

    public string AddText
    {
        get => this.addText;
        set => this.SetProperty(ref this.addText, value);
    }

    public System.Windows.Input.ICommand StartAddCommand { get; }
}

public sealed class TodoBoardLaneViewModel(string name, IEnumerable<TodoBoardColumnViewModel> columns, string parents = "", global::Avalonia.Media.IBrush? dot = null)
{
    public string Name { get; } = name;

    public bool HasName => this.Name.Length > 0;

    // A subsection's lane names its parents first ("Q1 launch › "), quieter, so look-alike lanes tell their project.
    public string Parents { get; } = parents;

    public bool HasParents => this.Parents.Length > 0;

    public global::Avalonia.Media.IBrush? Dot { get; } = dot;

    public bool HasDot => this.Dot != null;

    public List<TodoBoardColumnViewModel> Columns { get; } = columns.ToList();
}

// One line of the explanation of the list's settings header.
public sealed record TodoGuideLine(string Code, string Meaning);

public sealed class TodoGroupViewModel(TodoViewGroup group, IEnumerable<TodoRowViewModel> rows)
{
    public string Name { get; } = group.Name;

    public string Total { get; } = group.Total > 0 ? Fmt(ViewStrings.Group_Planned, TodoPlanning.FormatMinutes(group.Total)) : string.Empty;

    public bool IsSuggestion { get; } = group.IsSuggestion;

    public string Hint => this.IsSuggestion ? ViewStrings.Group_SuggestionHint : string.Empty;

    public List<TodoRowViewModel> Rows { get; } = rows.ToList();

    public bool IsEmpty => this.Rows.Count == 0;

    // What fills an empty group in, said where the user is looking.
    public string EmptyText { get; init; } = ViewStrings.Empty_Default;
}

// The state behind the workspace: the file text, the current view, and edits as whole new line lists. The editor applies
// those edits to its document, so they join its undo history.
public sealed partial class TodoWorkspaceViewModel : ObservableObject
{
    public const string ListKey = "list";

    public const string BoardKey = "board";

    public const string CalendarKey = "calendar";

    public const string SearchKey = "search";

    // The editor settings this editor honours; the others in a file are kept and listed as not applied.
    public static readonly HashSet<string> Supported = [TodoSettings.Inbox, TodoSettings.TypedDates, TodoSettings.Enter, TodoSettings.Indent, TodoSettings.Done, TodoSettings.Images];

    private readonly Func<DateTime> clock;

    private bool showSidePanel = true;

    private bool showGuide;

    private bool showRaw;

    private string contextHint = string.Empty;

    private TodoDocument document = TodoParser.Parse(string.Empty);

    private int quickAddCaretLine;

    private string currentView = ListKey;

    private string quickAddText = string.Empty;

    private string searchText = string.Empty;

    private string viewBeforeSearch = ListKey;

    private string status = string.Empty;

    public TodoWorkspaceViewModel(Func<DateTime>? clock = null)
    {
        this.clock = clock ?? (static () => DateTime.Now);
        this.SelectViewCommand = new RelayCommand(p => this.CurrentView = p as string ?? ListKey);
        this.QuickAddCommand = new RelayCommand(_ => this.QuickAdd());
        this.CycleStatusCommand = new RelayCommand(p => this.EditTask(p, (d, t) => TodoActions.CycleStatus(d, t, this.Me, this.Now)));
        this.AddToTodayCommand = new RelayCommand(p => this.EditTask(p, (d, t) => TodoActions.ToggleDay(d, t, this.Now)));
        this.OpenInListCommand = new RelayCommand(p =>
        {
            if (p is TodoRowViewModel { Owner: { } owner } foreign && owner != this)
            {
                // The host brings that sheet's tab forward, then shows the line there.
                this.RevealInOtherSheetRequested?.Invoke(this, (owner, foreign.Line));
            }
            else if (p is TodoRowViewModel row)
            {
                this.CurrentView = ListKey;
                this.RevealLineRequested?.Invoke(this, row.Line);
            }
        });
    }

    public event EventHandler<(TodoWorkspaceViewModel Sheet, int Line)>? RevealInOtherSheetRequested;

    // The other open sheets, for "All open sheets"; set by a host with tabs.
    public Func<IReadOnlyList<TodoWorkspaceViewModel>>? OtherSheets { get; set; }

    // The name a row of this sheet carries in another sheet's "All open sheets" view.
    public string SheetName => this.FilePath is { } path ? System.IO.Path.GetFileNameWithoutExtension(path) : ViewStrings.Sheet_Unsaved;

    private bool allSheets;

    public bool AllSheets
    {
        get => this.allSheets;
        set
        {
            if (this.SetProperty(ref this.allSheets, value))
            {
                this.RefreshGroups();
            }
        }
    }

    private static readonly HashSet<string> AllSheetsViews = [TodoViews.Today, TodoViews.Planned, TodoViews.Important, SearchKey];

    public bool CanShowAllSheets => AllSheetsViews.Contains(this.currentView) && this.OtherSheets?.Invoke().Count > 0;

    private bool ShowsAllSheets => this.allSheets && this.CanShowAllSheets;

    // Another open sheet changed, or one opened or closed: an "All open sheets" view shows it.
    public void OtherSheetsChanged()
    {
        this.OnPropertyChanged(nameof(this.CanShowAllSheets));
        if (!this.allSheets || !AllSheetsViews.Contains(this.currentView))
        {
            return;
        }

        // A rebuild would throw away the row being edited in place (a sheet saving or reloading in the background):
        // it waits until the edit ends.
        if (this.Groups.Any(static g => g.Rows.Any(static r => r.IsEditing)))
        {
            this.refreshAfterEdit = true;
            return;
        }

        this.RefreshGroups();
    }

    private bool refreshAfterEdit;

    // Escape in a row's edit box: nothing is written.
    public void CancelEdit(TodoRowViewModel row)
    {
        row.IsEditing = false;
        if (this.boardDraftLine == row.Line)
        {
            this.boardDraftLine = null;
            this.RefreshGroups();
        }
        else
        {
            this.RefreshIfDeferred();
        }
    }

    private void RefreshIfDeferred()
    {
        if (this.refreshAfterEdit)
        {
            this.refreshAfterEdit = false;
            this.RefreshGroups();
        }
    }

    // The sheet a row's edits belong to: its own for a row of another sheet.
    private TodoWorkspaceViewModel OwnerOf(TodoRowViewModel row) => row.Owner ?? this;

    // Raised with the whole new file content after a view or quick-add edit.
    public event EventHandler<List<string>>? LinesEdited;

    public event EventHandler<int>? RevealLineRequested;

    // Shows the list with the caret on a 0-based line, for "Todomark open" and links from outside the sheet.
    public void RevealLine(int line)
    {
        this.CurrentView = ListKey;
        this.RevealLineRequested?.Invoke(this, line);
    }

    public event EventHandler<TodoTask>? ReminderDue;

    // A [[link]] to another sheet; the host opens that file and calls RevealLink on its sheet.
    public event EventHandler<(string Path, TodoSheetLink Link)>? OpenSheetRequested;

    // Where this sheet is saved, so links resolve relative to it; null for an unsaved sheet.
    public string? FilePath { get; set; }

    public void FollowLink(TodoSheetLink link)
    {
        if (link.File == null)
        {
            this.RevealLink(link);
            return;
        }

        string? path = TodoLinks.ResolveFile(link.File, this.FilePath);
        if (path == null)
        {
            this.Status = Fmt(ViewStrings.Status_NoSheetNamed, link.File);
            return;
        }

        this.OpenSheetRequested?.Invoke(this, (path, link));
    }

    public void RevealLink(TodoSheetLink link)
    {
        int line = TodoLinks.FindLine(this.Document, link);
        if (line < 0)
        {
            this.Status = Fmt(ViewStrings.Status_LinkNotFound, link.Heading ?? "^" + link.Id);
            return;
        }

        this.CurrentView = ListKey;
        this.RevealLineRequested?.Invoke(this, line);
    }

    public ObservableCollection<TodoNavItem> NavItems { get; } = [];

    public ObservableCollection<TodoGroupViewModel> Groups { get; } = [];

    public ObservableCollection<TodoBoardLaneViewModel> Lanes { get; } = [];

    public ObservableCollection<TodoGuideLine> HeaderGuide { get; } = [];

    public bool ShowSidePanel
    {
        get => this.showSidePanel;
        set => this.SetProperty(ref this.showSidePanel, value);
    }

    public bool ShowGuide
    {
        get => this.showGuide;
        set => this.SetProperty(ref this.showGuide, value);
    }

    // Raw shows the file exactly as saved: settings header unfolded, no colours.
    public bool ShowRaw
    {
        get => this.showRaw;
        set
        {
            if (this.SetProperty(ref this.showRaw, value))
            {
                this.OnPropertyChanged(nameof(this.ShowHeaderBar));
            }
        }
    }

    public bool ShowHeaderBar => this.IsListView && this.HasHeader && !this.showRaw;

    // A short hint for what the caret is on, so the keys are learned where they apply.
    public string ContextHint
    {
        get => this.contextHint;
        set => this.SetProperty(ref this.contextHint, value);
    }

    public bool HasHeader => this.document.Header.Start >= 0;

    public string SettingsTip => Fmt(ViewStrings.Settings_Tip, this.HeaderSummary);

    private static string LaneName(string kind) => kind switch
    {
        "section" => ViewStrings.Lane_Section,
        "category" => ViewStrings.Lane_Category,
        "person" => ViewStrings.Lane_Person,
        _ => kind,
    };

    public string HeaderSummary
    {
        get
        {
            TodoHeader header = this.document.Header;
            List<string> parts = [Plural.Pick(this.document.Statuses.Count, ViewStrings.Summary_Statuses_One, ViewStrings.Summary_Statuses_Other)];
            if (TodoBoard.LaneKind(header) != "none")
            {
                parts.Add(Fmt(ViewStrings.Summary_Lanes, LaneName(TodoBoard.LaneKind(header))));
            }

            int views = TodoViews.SavedViews(header).Count;
            if (views > 0)
            {
                parts.Add(Plural.Pick(views, ViewStrings.Summary_Views_One, ViewStrings.Summary_Views_Other));
            }

            return Fmt(ViewStrings.Summary_Prefix, string.Join(", ", parts));
        }
    }

    public ICommand SelectViewCommand { get; }

    public ICommand QuickAddCommand { get; }

    public ICommand CycleStatusCommand { get; }

    public ICommand AddToTodayCommand { get; }

    public ICommand OpenInListCommand { get; }

    public string Me { get; set; } = "me";

    public DateTime Now => this.clock();

    public TodoDocument Document => this.document;

    public string Text => this.document.Text;

    public bool IsListView => this.currentView == ListKey;

    public bool IsBoardView => this.currentView == BoardKey;

    // Raw text is the List's editor showing the file as saved: the other views have nothing it could change.
    public string RawTip => this.IsListView ? WorkspaceStrings.Toolbar_Raw_Tip : WorkspaceStrings.Toolbar_Raw_ListOnly;

    public bool IsCalendarView => this.currentView == CalendarKey;

    public bool IsTaskView => !this.IsListView && !this.IsBoardView && !this.IsCalendarView;

    // The sheet changed, or the calendar came on screen: the calendar view draws itself again.
    public event EventHandler? CalendarChanged;

    // A task put on a day, at a time or back with no date, from the calendar. False when its line already says so.
    public bool CalendarSchedule(TodoTask task, DateOnly? day, TimeOnly? at)
    {
        if (this.Current(task) is not { } now)
        {
            return false;
        }

        task = now;
        List<string> lines = TodoCalendar.Schedule(this.document, task, day, at);
        if (lines[task.Line] == this.document.Lines[task.Line])
        {
            return false;
        }

        this.Apply(lines);
        string when = day is { } d
            ? d.ToString("ddd d MMM", System.Globalization.CultureInfo.CurrentCulture) + (at is { } t ? " " + t.ToString("t", System.Globalization.CultureInfo.CurrentCulture) : string.Empty)
            : ViewStrings.Cal_NoDate;
        this.Status = Undoable(Fmt(ViewStrings.Cal_Status_Moved, TodoLabels.Plain(task.Title), when));
        return true;
    }

    public void CalendarEstimate(TodoTask task, int? minutes)
    {
        if (this.Current(task) is not { } now)
        {
            return;
        }

        task = now;
        List<string> lines = TodoCalendar.SetEstimate(this.document, task, minutes);
        if (lines[task.Line] != this.document.Lines[task.Line])
        {
            this.Apply(lines);
            this.Status = Undoable(Fmt(ViewStrings.Status_Panel_Estimate, ViewStrings.Tasks_One));
        }
    }

    // The same task in the sheet as it is now: same line, same text. Null when an edit moved or changed it.
    private TodoTask? Current(TodoTask task) =>
        TodoEdits.AllTasks(this.document).FirstOrDefault(t => t.Line == task.Line && t.Text == task.Text);

    public void RevealInList(int line)
    {
        this.CurrentView = ListKey;
        this.RevealLineRequested?.Invoke(this, line);
    }

    public string ViewDescription => this.currentView switch
    {
        ListKey => ViewStrings.View_List_Desc,
        CalendarKey => this.touch ? ViewStrings.View_Calendar_Desc_Touch : ViewStrings.View_Calendar_Desc,
        BoardKey => (this.touch ? ViewStrings.View_Board_Desc_Touch : ViewStrings.View_Board_Desc) + this.SearchUnsupportedNotice(),
        TodoViews.Today => this.touch ? ViewStrings.View_Today_Desc_Touch : ViewStrings.View_Today_Desc,
        TodoViews.Planned => ViewStrings.View_Planned_Desc,
        TodoViews.Important => ViewStrings.View_Important_Desc,
        SearchKey => ViewStrings.View_Search_Desc + this.SearchUnsupportedNotice(),
        _ => Fmt(ViewStrings.View_Saved_Desc, TodoViews.SavedViews(this.document.Header).FirstOrDefault(v => v.Name == this.currentView)?.Query + this.UnsupportedNotice()),
    };

    // An empty view says how a task gets into it, not just that there is none.
    private string EmptyTextFor(TodoViewGroup group) => group.IsSuggestion ? ViewStrings.Empty_SoonDue : this.currentView switch
    {
        TodoViews.Today => ViewStrings.Empty_Today,
        TodoViews.Planned => ViewStrings.Empty_Planned,
        TodoViews.Important => ViewStrings.Empty_Important,
        SearchKey => ViewStrings.Empty_Search,
        _ => ViewStrings.Empty_Default,
    };

    private string UnsupportedNotice()
    {
        IReadOnlyList<string> terms = TodoViews.UnsupportedTerms(this.document, this.currentView, this.Now);
        return terms.Count == 0 ? string.Empty : "  ·  " + Fmt(ViewStrings.View_NotApplied, string.Join(", ", terms));
    }

    private string SearchUnsupportedNotice()
    {
        IReadOnlyList<string> terms = TodoViews.Compile(this.searchText.Trim(), this.Now, prefixNames: true).Unsupported;
        return terms.Count == 0 ? string.Empty : "  ·  " + Fmt(ViewStrings.View_NotApplied, string.Join(", ", terms));
    }

    public string CurrentView
    {
        get => this.currentView;
        set
        {
            // Picking another view ends the search.
            bool clearedSearch = value != SearchKey && this.searchText.Length > 0;
            if (clearedSearch)
            {
                this.searchText = string.Empty;
                this.OnPropertyChanged(nameof(this.SearchText));
            }

            if (this.SetProperty(ref this.currentView, value))
            {
                this.OnPropertyChanged(nameof(this.IsListView));
                this.OnPropertyChanged(nameof(this.RawTip));
                this.OnPropertyChanged(nameof(this.IsTaskView));
                this.OnPropertyChanged(nameof(this.IsBoardView));
                this.OnPropertyChanged(nameof(this.IsCalendarView));
                this.OnPropertyChanged(nameof(this.ShowHeaderBar));
                this.OnPropertyChanged(nameof(this.ViewTitle));
                this.OnPropertyChanged(nameof(this.ViewDescription));
                this.OnPropertyChanged(nameof(this.QuickAddPlaceholder));
                this.OnPropertyChanged(nameof(this.CanShowAllSheets));

                // Adds or removes the search's own entry in the side panel.
                this.RefreshNav();
                this.RefreshGroups();
            }
            else if (clearedSearch)
            {
                this.OnPropertyChanged(nameof(this.ViewDescription));
                this.RefreshGroups();
            }
        }
    }

    public string ViewTitle => this.currentView == SearchKey ? ViewStrings.View_Search_Title : this.NavItems.FirstOrDefault(n => n.Key == this.currentView)?.Name ?? Resources.Strings.Nav_List;

    // Typing shows the matching tasks of this sheet; clearing it returns to the view the search started from.
    public string SearchText
    {
        get => this.searchText;
        set
        {
            value ??= string.Empty;
            if (value == this.searchText)
            {
                return;
            }

            this.searchText = value;
            this.OnPropertyChanged();
            this.OnPropertyChanged(nameof(this.ViewDescription));
            if (this.IsBoardView)
            {
                this.RefreshGroups();
            }
            else if (value.Trim().Length == 0)
            {
                if (this.currentView == SearchKey)
                {
                    this.CurrentView = this.viewBeforeSearch;
                }
            }
            else if (this.currentView != SearchKey)
            {
                this.viewBeforeSearch = this.currentView;
                this.CurrentView = SearchKey;
            }
            else
            {
                this.RefreshNav();
                this.RefreshGroups();
            }
        }
    }

    public string QuickAddText
    {
        get => this.quickAddText;
        set => this.SetProperty(ref this.quickAddText, value);
    }

    // The editor's caret line (0-based): in the List, the add box adds to the section the caret is in.
    public int QuickAddCaretLine
    {
        get => this.quickAddCaretLine;
        set
        {
            if (value != this.quickAddCaretLine)
            {
                // Set while scrolling: only a change of section touches the box, not every line.
                string before = this.QuickAddTarget;
                this.quickAddCaretLine = value;
                if (this.QuickAddTarget != before)
                {
                    this.OnPropertyChanged(nameof(this.QuickAddPlaceholder));
                }
            }
        }
    }

    // Where the add box puts a task: the List adds to the section at the caret; other views, a caret above every heading,
    // and the tray and hotkey add to the inbox.
    // The side panel's sections (headings and plain title lines), so the box names what the panel highlights.
    private TodoOutlineEntry? QuickAddSection => this.currentView == ListKey
        ? this.outline.LastOrDefault(e => e.Line <= this.quickAddCaretLine)
        : null;

    private string QuickAddTarget => this.QuickAddSection?.Name.Trim() is { Length: > 0 } name ? name : this.DefaultTarget;

    // Where a task goes with no section picked, as TodoActions.QuickAdd adds it and the phone names it.
    private string DefaultTarget => TodoOutline.DefaultAddSection(this.document, TodoOutline.Build(this.document))?.Trim() is { Length: > 0 } section
        ? section
        : TodoSettings.Get(this.document, TodoSettings.Inbox).Trim();

    public string QuickAddPlaceholder => this.touch
        ? Fmt(ViewStrings.QuickAdd_Placeholder_Touch, this.QuickAddTarget)
        : Fmt(ViewStrings.QuickAdd_Placeholder, this.QuickAddTarget, OperatingSystem.IsMacOS() ? "⌘N" : Fmt(ViewStrings.Guide_StatusKey, "N"));

    private bool touch;

    // On a phone: the hints speak of taps and holds instead of clicks, right-clicks and shortcut keys.
    public bool Touch
    {
        get => this.touch;
        set
        {
            if (this.touch != value)
            {
                this.touch = value;
                this.OnPropertyChanged();
                this.OnPropertyChanged(nameof(this.QuickAddPlaceholder));
                this.OnPropertyChanged(nameof(this.ViewDescription));
            }
        }
    }

    public string Status
    {
        get => this.status;
        set => this.SetProperty(ref this.status, value);
    }

    // The open sheet's line ending; null until it has one.
    private string? ownEnding;

    // The version a host puts in place (a file opened, changed on disk or merged) brings its own ending.
    public void TakeEndingOf(string text) => this.ownEnding = text.Contains('\n') ? TodoLineEndings.Of(text) : null;

    // What the user puts in, one line or the whole text, takes the sheet's.
    internal string WithOwnEnding(string text) => TodoLineEndings.Convert(text, this.ownEnding ?? TodoLineEndings.Of(text));

    // Called by the editor on every change, and by the host when the file changes on disk.
    public void SetText(string text)
    {
        text = this.WithOwnEnding(text);
        if (this.ownEnding == null)
        {
            this.TakeEndingOf(text);
        }

        if (text == this.document.Text && this.NavItems.Count > 0)
        {
            return;
        }

        this.document = TodoParser.Parse(text);
        this.FollowHideClosedSetting();
        this.OnPropertyChanged(nameof(this.Text));
        this.OnPropertyChanged(nameof(this.HasHeader));
        this.OnPropertyChanged(nameof(this.ShowHeaderBar));
        this.OnPropertyChanged(nameof(this.HeaderSummary));
        this.OnPropertyChanged(nameof(this.SettingsTip));
        this.RefreshNav();
        this.RefreshGroups();
        this.RefreshGuide();

        // After RefreshNav: the box reads the refreshed side-panel sections.
        this.OnPropertyChanged(nameof(this.QuickAddPlaceholder));
    }

    private void RefreshGuide()
    {
        List<TodoGuideLine> lines = [];
        int n = 1;
        foreach (TodoStatus s in this.document.Statuses)
        {
            string kind = s.Kind switch
            {
                TodoStatusKind.Closed => ViewStrings.Guide_Kind_Closed,
                TodoStatusKind.Active => ViewStrings.Guide_Kind_Active,
                _ => ViewStrings.Guide_Kind_Open,
            };
            lines.Add(new TodoGuideLine("[" + s.Char + "]", s.Name + " (" + kind + ")" + (n <= 9 ? "  ·  " + Fmt(ViewStrings.Guide_StatusKey, n) : string.Empty)));
            n++;
        }

        TodoHeader header = this.document.Header;
        string lane = TodoBoard.LaneKind(header);
        lines.Add(new TodoGuideLine("lanes", lane == "none" ? ViewStrings.Guide_OneLane : Fmt(ViewStrings.Guide_Lanes, LaneName(lane))));
        foreach (TodoSavedView view in TodoViews.SavedViews(header))
        {
            lines.Add(new TodoGuideLine("view", view.Name + " = " + view.Query));
        }

        // Settings this editor applies, then any others the file sets: kept, shown, not applied here.
        Dictionary<string, string> set = TodoSettings.Read(header);
        foreach (TodoSettingInfo info in TodoSettings.Known.Where(static k => Supported.Contains(k.Name)))
        {
            string value = set.TryGetValue(info.Name, out string? v) ? v : Fmt(ViewStrings.Guide_Default, info.Default);
            lines.Add(new TodoGuideLine("set", info.Name + " = " + value + " · " + info.Meaning));
        }

        foreach ((string name, string value) in set.Where(static s => !Supported.Contains(s.Key)))
        {
            lines.Add(new TodoGuideLine("set", Fmt(ViewStrings.Guide_NotApplied, name, value)));
        }

        if (!lines.Select(static l => l).SequenceEqual(this.HeaderGuide))
        {
            this.HeaderGuide.Clear();
            foreach (TodoGuideLine line in lines)
            {
                this.HeaderGuide.Add(line);
            }
        }
    }

    private HashSet<string> remindersShown = [];

    // The app's Reminders setting. Off, a due reminder still counts as shown, so turning them back on brings no burst of old ones.
    public static bool Reminders { get; set; } = true;

    // Called every few seconds by the host.
    public void CheckReminders()
    {
        DateTime now = this.Now;
        foreach (TodoTask task in this.document.AllTasks())
        {
            DateTime? at = TodoActions.ReminderTime(task, now);
            if (task.IsClosed || at == null || at > now || now - at.Value > TimeSpan.FromHours(12))
            {
                continue;
            }

            if (this.remindersShown.Add(task.Text + "|" + at) && Reminders)
            {
                this.ReminderDue?.Invoke(this, task);
            }
        }
    }

    // Saves the current search as a view in the sheet's header, so it shows in the side panel.
    public void PinSearch()
    {
        string query = this.searchText.Trim();
        if (TodoHeaderEdits.AddView(this.document, query, query) is not { } lines)
        {
            this.Status = query.Length == 0 ? ViewStrings.Status_TypeSearchFirst : Fmt(ViewStrings.Status_AlreadyPinned, query);
            return;
        }

        this.Apply(lines);
        this.CurrentView = query;
        this.Status = Undoable(Fmt(ViewStrings.Status_Pinned, query));
    }

    public void UnpinView(string name)
    {
        if (TodoHeaderEdits.RemoveView(this.document, name) is { } lines)
        {
            this.Apply(lines);
            this.Status = Undoable(Fmt(ViewStrings.Status_Unpinned, name));
        }
    }

    private void Apply(List<string> lines)
    {
        string eol = this.document.Eol;
        this.LinesEdited?.Invoke(this, lines);

        // A host without an editor attached still sees the change.
        this.SetText(string.Join(eol, lines));
    }

    // A card dropped on the board: into that column's lane and status, beside a card when one is given. False when
    // nothing changed.
    public bool MoveCard(TodoRowViewModel row, string fromLane, TodoBoardColumnViewModel to, TodoTask? beside, bool after)
    {
        if (TodoBoard.MoveCard(this.document, row.Task, fromLane, to.Lane, to.Status, beside, after, this.Me, this.Now) is not { } lines)
        {
            return false;
        }

        this.Apply(lines);
        return true;
    }

    public void DeleteTasks(IEnumerable<int> lines) => this.Apply(TodoActions.DeleteTasks(this.document, lines));

    public void SetTaskStatus(TodoTask task, char status) => this.Apply(TodoActions.SetStatus(this.document, task, status, this.Me, this.Now));

    public void ToggleDone(TodoTask task) => this.Apply(TodoActions.ToggleDone(this.document, task, this.Me, this.Now));

    // A task (with its subtasks) or lines dragged here from another sheet's tab: to this sheet's inbox.
    public void ReceiveLines(IReadOnlyList<string> block)
    {
        (List<string> lines, int at) = TodoActions.ReceiveBlock(this.document, block);
        if (at < 0)
        {
            return;
        }

        this.Apply(lines);
        this.Status = Fmt(ViewStrings.Status_ReceivedFromSheet, TodoSettings.Get(this.document, TodoSettings.Inbox).Trim());
    }

    // A row may be another open sheet's: the change goes to that sheet's file.
    public void SetRowStatus(TodoRowViewModel row, char status) => this.OwnerOf(row).SetTaskStatus(row.Task, status);

    public void ToggleRowDone(TodoRowViewModel row) => this.OwnerOf(row).ToggleDone(row.Task);

    public void StartEdit(TodoRowViewModel row)
    {
        if (this.OwnerOf(row) is { } owner && owner != this)
        {
            owner.StartEdit(row);
            return;
        }

        string line = this.document.Lines[row.Line];
        int start = TodoLabels.TextStart(line);
        string text = start >= 0 && line.Length > start ? line[start..] : string.Empty;
        row.EditColors = this.IsBoardView ? TodoTaskStyle.ColorsOf(row.Task) : [];
        row.EditText = row.EditColors.Count > 0 ? TodoTaskStyle.RemoveColor(text, null) : text;
        row.EditShown = row.EditText;
        row.EditOriginal = line;
        row.IsEditing = true;
    }

    // Writes the edited text back after the box; the view stays filtered, so a task may leave it once saved.
    public void CommitEdit(TodoRowViewModel row)
    {
        if (!row.IsEditing)
        {
            return;
        }

        if (this.OwnerOf(row) is { } owner && owner != this)
        {
            owner.CommitEdit(row);
            this.RefreshIfDeferred();
            return;
        }

        row.IsEditing = false;
        List<string> lines = [.. this.document.Lines];
        bool isBoardDraft = this.boardDraftLine == row.Line;
        if (isBoardDraft)
        {
            this.boardDraftLine = null;
        }

        // The sheet changed under the edit (a reload from disk moved the lines): writing to that line number could
        // overwrite another task, so the edit is dropped and said so.
        if (row.Line >= lines.Count || lines[row.Line] != row.EditOriginal)
        {
            this.Status = ViewStrings.Status_SheetChanged;
            if (isBoardDraft)
            {
                this.RefreshGroups();
            }
            else
            {
                this.RefreshIfDeferred();
            }

            return;
        }

        // Unchanged words leave the line as it was, colours where the user wrote them; edited ones get the colours back
        // at the end.
        if (row.EditColors.Count > 0 && row.EditText.Trim() == row.EditShown?.Trim())
        {
            if (isBoardDraft)
            {
                this.RefreshGroups();
            }
            else
            {
                this.RefreshIfDeferred();
            }

            return;
        }

        string line = lines[row.Line];
        (int _, int indent) = TodoParser.IndentOf(line);
        string text = row.EditColors.Aggregate(row.EditText.Trim(), TodoTaskStyle.AddColor);
        string updated = line[..Math.Min(line.Length, indent + 3)] + (text.Length > 0 ? " " + text : string.Empty);
        if (updated != line)
        {
            lines[row.Line] = updated;
            this.Apply(lines);
        }

        if (isBoardDraft && updated == line)
        {
            this.RefreshGroups();
        }
        else
        {
            this.RefreshIfDeferred();
        }
    }

    private void EditTask(object? parameter, Func<TodoDocument, TodoTask, List<string>> edit)
    {
        if (parameter is TodoRowViewModel { Owner: { } owner } && owner != this)
        {
            owner.EditTask(parameter, edit);
            return;
        }

        TodoTask? task = parameter switch
        {
            TodoRowViewModel row => row.Task,
            TodoTask t => t,
            _ => null,
        };
        if (task != null)
        {
            this.Apply(edit(this.document, task));
        }
    }

    // Quick add from outside the sheet (tray box, hotkey): to the n-th section of the side panel, or, when null, to the
    // inbox the box offers (made at the sheet's end when missing; the top of a sheet without sections). The box starts on
    // the default section, as the phone does, so null is the inbox picked on purpose.
    // The index, not a line number, names the section: tasks added in between move the lines but not the sections.
    public string AddFromOutside(string text, int? sectionIndex)
    {
        List<TodoOutlineEntry> outline = TodoOutline.Build(this.document);
        TodoOutlineEntry? section = sectionIndex is int i && i >= 0 && i < outline.Count ? outline[i] : null;
        // A sheet without sections offers only its default: the top, or the inbox it sets (made then, as on the phone).
        string? inbox = outline.Count == 0 ? TodoOutline.DefaultAddSection(this.document, outline) : null;
        string target = section?.Name.Trim() is { Length: > 0 } name ? name : inbox ?? TodoSettings.Get(this.document, TodoSettings.Inbox).Trim();
        this.Apply(section != null
            ? TodoActions.QuickAdd(this.document, text.Trim(), this.Now, section.Line)
            : TodoActions.AddTo(this.document, inbox, text, this.Now).Lines);
        this.Status = Fmt(ViewStrings.Status_AddedTo, target);
        return target;
    }

    private void QuickAdd()
    {
        string text = this.QuickAddText.Trim();
        if (text.Length == 0)
        {
            return;
        }

        // A task added from a view gets what keeps it in that view.
        text += this.currentView switch
        {
            TodoViews.Today => " @day=" + TodoPlanning.Today(this.Now),
            _ => string.Empty,
        };

        // A single ! that ends the line is punctuation, so the priority goes first.
        if (this.currentView == TodoViews.Important)
        {
            text = "! " + text;
        }

        // The sections of the text as it is now: the side panel's list refreshes when idle, so a heading typed just before
        // is not in it yet.
        TodoOutlineEntry? section = this.currentView == ListKey ? TodoOutline.Build(this.document).LastOrDefault(e => e.Line <= this.quickAddCaretLine) : null;
        string target = section?.Name.Trim() is { Length: > 0 } name ? name : this.DefaultTarget;
        this.Apply(TodoActions.QuickAdd(this.document, text, this.Now, section?.Line));
        this.QuickAddText = string.Empty;
        this.Status = Fmt(ViewStrings.Status_AddedTo, target);
    }

    private void RefreshNav()
    {
        List<(string Key, string Name)> wanted = [(ListKey, Resources.Strings.Nav_List), .. TodoAppearance.HideBoard ? [] : new[] { (BoardKey, Resources.Strings.Nav_Board) }, (CalendarKey, Resources.Strings.Nav_Calendar), (string.Empty, string.Empty), (TodoViews.Today, Resources.Strings.Nav_Today), (TodoViews.Planned, Resources.Strings.Nav_Planned), (TodoViews.Important, Resources.Strings.Nav_Important)];
        // A saved view called "calendar" or "board" would share its key with the built-in one.
        List<TodoSavedView> saved = [.. TodoViews.SavedViews(this.document.Header).Where(v => wanted.All(w => !string.Equals(w.Key, v.Name, StringComparison.Ordinal)) && v.Name != SearchKey)];
        if (saved.Count > 0)
        {
            wanted.Add((string.Empty, string.Empty));
            wanted.AddRange(saved.Select(static v => (v.Name, v.Name)));
        }

        if (this.currentView == SearchKey && this.searchText.Trim() is { Length: > 0 } query)
        {
            if (saved.Count == 0)
            {
                wanted.Add((string.Empty, string.Empty));
            }

            wanted.Add((SearchKey, query));
        }

        if (!wanted.SequenceEqual(this.NavItems.Select(static n => (n.Key, n.Name))))
        {
            this.NavItems.Clear();
            foreach ((string key, string name) in wanted)
            {
                this.NavItems.Add(new TodoNavItem(key, name) { IsSaved = saved.Exists(v => v.Name == key) });
            }

            if (this.currentView != SearchKey && this.NavItems.All(n => n.Key != this.currentView))
            {
                this.CurrentView = ListKey;
            }
        }

        this.OnPropertyChanged(nameof(this.ViewTitle));

        // Each count builds a whole view: on a large sheet that is most of a keystroke, so the counts follow when idle.
        if (!this.countsPending)
        {
            this.countsPending = true;
            global::Avalonia.Threading.Dispatcher.UIThread.Post(this.RefreshCounts, global::Avalonia.Threading.DispatcherPriority.Background);
        }
    }

    private bool countsPending;

    public global::Avalonia.Collections.AvaloniaList<TodoSectionItem> Sections { get; } = [];

    private bool sectionsExpanded = true;

    public bool SectionsExpanded
    {
        get => this.sectionsExpanded;
        set
        {
            if (this.SetProperty(ref this.sectionsExpanded, value))
            {
                this.OnPropertyChanged(nameof(this.SectionsChevron));
                this.OnPropertyChanged(nameof(this.ShowSectionList));
            }
        }
    }

    public string SectionsChevron => this.sectionsExpanded ? "▾" : "▸";

    public bool HasSections => !TodoAppearance.HideSections && this.Sections.Count > 0;

    // The list in the full panel; the compact one has a button that opens it as a flyout.
    public bool ShowSectionsHeader => this.HasSections && !TodoAppearance.CompactNav;

    public bool ShowSectionsButton => this.HasSections && TodoAppearance.CompactNav;

    public bool CompactNav
    {
        get => TodoAppearance.CompactNav;
        set => TodoAppearance.SetCompactNav(value);
    }

    public double NavWidth => TodoAppearance.CompactNav ? 52 : 210;

    public string CompactNavTip => TodoAppearance.CompactNav ? WorkspaceStrings.Nav_Expand : WorkspaceStrings.Nav_Compact;

    public global::Avalonia.Layout.HorizontalAlignment CompactNavAlign => TodoAppearance.CompactNav ? global::Avalonia.Layout.HorizontalAlignment.Center : global::Avalonia.Layout.HorizontalAlignment.Left;

    public string CompactNavGlyph => TodoAppearance.CompactNav ? "»" : "«";

    public bool ShowSectionList => this.sectionsExpanded && this.ShowSectionsHeader;

    // The user turned the board or the sections list off or on in the app settings.
    public void RefreshHiddenViews()
    {
        if (TodoAppearance.HideBoard && this.currentView == BoardKey)
        {
            this.CurrentView = ListKey;
        }

        this.RefreshNav();
        this.OnPropertyChanged(nameof(this.CompactNav));
        this.OnPropertyChanged(nameof(this.ShowSectionsHeader));
        this.OnPropertyChanged(nameof(this.ShowSectionsButton));
        this.OnPropertyChanged(nameof(this.NavWidth));
        this.OnPropertyChanged(nameof(this.CompactNavTip));
        this.OnPropertyChanged(nameof(this.CompactNavGlyph));
        this.OnPropertyChanged(nameof(this.CompactNavAlign));
        this.OnPropertyChanged(nameof(this.HasSections));
        this.OnPropertyChanged(nameof(this.ShowSectionsHeader));
        this.OnPropertyChanged(nameof(this.ShowSectionsButton));
        this.OnPropertyChanged(nameof(this.ShowSectionList));
    }

    // Every entry of the outline, folded ones included; Sections holds only the ones shown.
    private List<TodoOutlineEntry> outline = [];

    // Sections folded in the side panel, by path, for each sheet while the app runs: how one person looks at the sheet,
    // so it is not written in the file.
    private readonly Dictionary<string, HashSet<string>> collapsedSections = new(StringComparer.OrdinalIgnoreCase);

    private HashSet<string> Collapsed
    {
        get
        {
            string key = this.FilePath ?? string.Empty;
            if (!this.collapsedSections.TryGetValue(key, out HashSet<string>? set))
            {
                set = new HashSet<string>(StringComparer.Ordinal);
                this.collapsedSections[key] = set;
            }

            return set;
        }
    }

    // Every section, folded ones included: the compact picker has no chevrons to unfold them.
    public List<TodoSectionItem> AllSectionItems => [.. this.outline.Select(static e => new TodoSectionItem(e))];

    // Folds or unfolds a section's subsections in the side panel.
    public void ToggleSection(TodoSectionItem item)
    {
        if (!item.Entry.HasChildren)
        {
            return;
        }

        if (!this.Collapsed.Remove(item.Entry.Path))
        {
            this.Collapsed.Add(item.Entry.Path);
        }

        this.RefreshSections(force: true);
    }

    // Replaced only when an entry changed, so typing inside a section keeps the list, its scroll and its selection still.
    private void RefreshSections(bool force = false)
    {
        List<TodoOutlineEntry> outline = TodoOutline.Build(this.document);
        if (!force && outline.SequenceEqual(this.outline))
        {
            return;
        }

        this.outline = outline;
        HashSet<string> collapsed = this.Collapsed;
        bool chevronRoom = outline.Any(static e => e.HasChildren);
        bool dotRoom = outline.Any(static e => e.Color != null);
        List<TodoSectionItem> shown = [];
        int hideBelow = int.MaxValue;
        foreach (TodoOutlineEntry entry in outline)
        {
            if (entry.Level > hideBelow)
            {
                continue;
            }

            hideBelow = int.MaxValue;
            bool isCollapsed = entry.HasChildren && collapsed.Contains(entry.Path);
            if (isCollapsed)
            {
                hideBelow = entry.Level;
            }

            shown.Add(new TodoSectionItem(entry, chevronRoom, isCollapsed, dotRoom));
        }

        int at = 0;
        while (at < shown.Count && at < this.Sections.Count && Same(shown[at], this.Sections[at]))
        {
            at++;
        }

        if (at == shown.Count && at == this.Sections.Count)
        {
            return;
        }

        this.Sections.RemoveRange(at, this.Sections.Count - at);
        this.Sections.AddRange(shown.Skip(at));

        this.OnPropertyChanged(nameof(this.HasSections));

        this.OnPropertyChanged(nameof(this.ShowSectionsHeader));

        this.OnPropertyChanged(nameof(this.ShowSectionsButton));
        this.OnPropertyChanged(nameof(this.BoardSectionsLabel));
        this.OnPropertyChanged(nameof(this.ShowSectionList));
        this.SectionsChanged?.Invoke(this, EventArgs.Empty);
    }

    private static bool Same(TodoSectionItem a, TodoSectionItem b) =>
        a.Entry == b.Entry && a.Collapsed == b.Collapsed && a.ShowChevronRoom == b.ShowChevronRoom && a.ShowDotRoom == b.ShowDotRoom;

    // The section's line in the current text: the list refreshes when idle, so lines typed just before a click are not in
    // it yet. Found again by name, the n-th of that name.
    public int CurrentLineOf(TodoSectionItem item)
    {
        int nth = this.outline.Count(e => e.Line < item.Entry.Line && e.Name == item.Name);
        TodoOutlineEntry? entry = TodoOutline.Build(this.document).Where(e => e.Name == item.Name).Skip(nth).FirstOrDefault();
        return entry?.Line ?? item.Entry.Line;
    }

    // The view marks the section the caret is in again once the list changed.
    public event EventHandler? SectionsChanged;

    private void RefreshCounts()
    {
        this.countsPending = false;
        this.RefreshSections();
        _ = this.RefreshArchive();
        DateTime now = this.Now;
        int todayMinutes = 0;
        int todayTasks = 0;
        foreach (TodoNavItem item in this.NavItems)
        {
            if (item.IsSeparator || item.Key is ListKey or BoardKey)
            {
                item.Count = 0;
                continue;
            }

            List<TodoViewGroup> groups = [.. (item.IsSearch ? this.SearchGroups(now) : TodoViews.Build(this.document, item.Key, now)).Where(static g => !g.IsSuggestion)];
            item.Count = groups.Sum(static g => g.Tasks.Count(static t => !t.IsClosed));
            if (item.Key == TodoViews.Today && !item.IsSearch)
            {
                // The status bar's Today load: this sheet's own, as the view was just built for its count.
                todayMinutes = groups.Sum(static g => g.Total);
                todayTasks = item.Count;
            }
        }

        this.RefreshProgress(todayMinutes, todayTasks);
    }

    // `set hide-done` (or the app's default) folds closed tasks in the list; the toggle (Ctrl+Shift+H, the View menu, the
    // folded line itself) overrides it for as long as the sheet is open, never writing the file. A change of the setting
    // itself wins over the toggle.
    private bool? hideClosedToggle;

    private bool hideClosedSetting;

    public bool HideClosed
    {
        get => this.hideClosedToggle ?? this.hideClosedSetting;
        set
        {
            if (value == this.HideClosed)
            {
                return;
            }

            this.hideClosedToggle = value == this.hideClosedSetting ? null : value;
            this.OnPropertyChanged();
        }
    }

    // The app's defaults for sheets changed (Settings): what follows them shows again, a sheet's own setting still wins.
    public void FollowAppDefaults()
    {
        this.FollowHideClosedSetting();
        this.boardLines = null;
        this.RefreshGroups();
        this.RefreshNav();
    }

    private void FollowHideClosedSetting()
    {
        bool setting = TodoSettings.Get(this.document, TodoSettings.HideDone).Trim().Equals("on", StringComparison.OrdinalIgnoreCase);
        if (setting != this.hideClosedSetting)
        {
            this.hideClosedSetting = setting;
            this.hideClosedToggle = null;
            this.OnPropertyChanged(nameof(this.HideClosed));
        }
    }

    // The archive file beside the sheet, where `set archive-after` and "move closed tasks" put closed tasks: the side
    // panel names it with its count, so tasks moved out of the sheet never drop out of sight. Read again only when the
    // file changed.
    private (string Path, DateTime Written, int Count)? archive;

    public bool HasArchive => this.archive != null;

    public string ArchiveText => this.archive is { } a ? Fmt(WorkspaceStrings.Nav_Archive, a.Count.ToString("N0", System.Globalization.CultureInfo.CurrentCulture)) : string.Empty;

    public string ArchiveTip => this.archive is { } a ? Fmt(WorkspaceStrings.Nav_Archive_Tip, System.IO.Path.GetFileName(a.Path)) : string.Empty;

    // The file is read off the UI thread: an archive in a sync folder may have to be downloaded first.
    private int archiveRead;

    public System.Threading.Tasks.Task RefreshArchive()
    {
        int read = ++this.archiveRead;
        string? path = this.FilePath is { } sheet ? TodoArchive.ArchivePath(this.document, sheet) : null;
        (string Path, DateTime Written, int Count)? known = this.archive;
        return System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                if (path == null || !System.IO.File.Exists(path))
                {
                    return ((string Path, DateTime Written, int Count)?)null;
                }

                DateTime written = System.IO.File.GetLastWriteTimeUtc(path);
                return known is { } k && k.Path == path && k.Written == written
                    ? k
                    : (path, written, TodoParser.Parse(System.IO.File.ReadAllText(path)).AllTasks().Count(static t => t.IsClosed));
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
            {
                return known;
            }
        }).ContinueWith(
            done =>
            {
                if (read == this.archiveRead && done.Result != this.archive)
                {
                    this.archive = done.Result;
                    this.OnPropertyChanged(nameof(this.HasArchive));
                    this.OnPropertyChanged(nameof(this.ArchiveText));
                    this.OnPropertyChanged(nameof(this.ArchiveTip));
                }
            },
            System.Threading.CancellationToken.None,
            System.Threading.Tasks.TaskContinuationOptions.None,
            System.Threading.SynchronizationContext.Current != null ? System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext() : System.Threading.Tasks.TaskScheduler.Default);
    }

    public void OpenArchive()
    {
        if (this.archive is { } a)
        {
            this.OpenSheetRequested?.Invoke(this, (a.Path, new TodoSheetLink(System.IO.Path.GetFileName(a.Path), null, null, null)));
        }
    }

    // How many cards each closed column shows, by lane and status, kept for as long as the sheet is open; a column not in
    // it shows the first ClosedLimit.
    private readonly Dictionary<string, int> closedShown = [];

    // The column whose "Add a card" box is open; it stays open after each card, as in Trello, until Esc or a click away.
    private string? addingCardKey;
    private int? boardDraftLine;

    private void StartAddCard(TodoBoardColumnViewModel column)
    {
        foreach (TodoBoardColumnViewModel other in this.Lanes.SelectMany(static l => l.Columns))
        {
            other.IsAdding = other == column;
        }

        this.addingCardKey = column.Key;
    }

    // The sections the board leaves out, by name; kept by the app per sheet, never written into the file.
    private readonly HashSet<string> hiddenBoardSections = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<string> HiddenBoardSections => this.hiddenBoardSections;

    public List<string> BoardSectionNames => TodoBoard.SectionNames(this.document);

    public string BoardSectionsLabel
    {
        get
        {
            List<string> names = this.BoardSectionNames;
            int shown = names.Count(n => !this.hiddenBoardSections.Contains(n));
            return shown == names.Count ? WorkspaceStrings.Board_Sections_All : Fmt(WorkspaceStrings.Board_Sections_Some, shown, names.Count);
        }
    }

    public bool IsBoardSectionShown(string name) => !this.hiddenBoardSections.Contains(name);

    public void SetHiddenBoardSections(IEnumerable<string> names)
    {
        this.hiddenBoardSections.Clear();
        this.hiddenBoardSections.UnionWith(names);
        this.OnBoardSectionsChanged();
    }

    public void ShowBoardSection(string name, bool shown)
    {
        if (shown ? this.hiddenBoardSections.Remove(name) : this.hiddenBoardSections.Add(name))
        {
            this.OnBoardSectionsChanged();
        }
    }

    // A new section goes at the end of the sheet and shows on the board at once, even if one of that name was hidden.
    public bool AddSection(string name)
    {
        string title = name.Trim().TrimStart('#').Trim();
        if (TodoActions.AddSection(this.document, title) is not { } lines)
        {
            this.Status = title.Length == 0 ? ViewStrings.Bulk_TypeName : Fmt(WorkspaceStrings.Board_Section_Exists, title);
            return false;
        }

        this.hiddenBoardSections.Remove(title);
        this.Apply(lines);
        this.OnBoardSectionsChanged();
        this.Status = Undoable(Fmt(WorkspaceStrings.Board_Section_Added, title));
        return true;
    }

    private void OnBoardSectionsChanged()
    {
        this.OnPropertyChanged(nameof(this.BoardSectionsLabel));
        this.OnPropertyChanged(nameof(this.HiddenBoardSections));
        if (this.IsBoardView)
        {
            this.RefreshGroups();
        }
    }

    public void AddCard(TodoBoardColumnViewModel column) => this.AddCards(column, [column.AddText]);

    // Keep an N-key draft visible through the Board filter until its editor closes. Under a closed card the new task
    // stays open, so a newly added card is not born done or hidden beyond the column's closed-card limit.
    public int? AddBoardDraftAfter(TodoRowViewModel row)
    {
        if (this.OwnerOf(row) is { } owner && owner != this)
        {
            return owner.AddBoardDraftAfter(row);
        }

        if (row.Task.Line >= this.document.Lines.Count)
        {
            return null;
        }

        string source = this.document.Lines[row.Task.Line];
        string indent = source[..TodoParser.IndentOf(source).Length];
        List<string> lines = [.. this.document.Lines];
        int at = Math.Min(row.Task.End, lines.Count);
        lines.Insert(at, indent + "[" + (row.Task.IsClosed ? ' ' : row.Task.Char) + "] ");
        this.boardDraftLine = at;
        this.Apply(lines);
        return at;
    }

    // One card per text, in order, as one edit; blank texts are skipped.
    public void AddCards(TodoBoardColumnViewModel column, IReadOnlyList<string> texts)
    {
        List<string> cards = [.. texts.Select(static t => t.Trim()).Where(static t => t.Length > 0)];
        if (cards.Count == 0)
        {
            return;
        }

        column.AddText = string.Empty;
        this.Apply(TodoBoard.AddCards(this.document, column.Lane, column.Status, cards, this.Me, this.Now));
        this.Status = Fmt(ViewStrings.Status_AddedTo, column.Lane.Length > 0 ? column.Lane + " · " + column.StatusName : column.StatusName);
    }

    // Esc drops what was typed; a click away adds it first. The box of a board rebuilt since (after Enter) is gone
    // already: its old column must not close the new one.
    public void CloseAddCard(TodoBoardColumnViewModel column, bool add)
    {
        string text = column.AddText;
        column.AddText = string.Empty;
        column.IsAdding = false;
        if (!this.Lanes.Any(l => l.Columns.Contains(column)))
        {
            return;
        }

        this.addingCardKey = null;
        if (add && text.Trim().Length > 0)
        {
            column.AddText = text;
            this.AddCard(column);
        }
    }

    private void RefreshGroups()
    {
        this.refreshAfterEdit = false;
        this.Groups.Clear();
        if (!this.IsBoardView)
        {
            this.Lanes.Clear();
            this.boardLines = null;
        }

        if (this.IsListView)
        {
            return;
        }

        if (this.IsCalendarView)
        {
            this.CalendarChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        DateTime now = this.Now;
        Dictionary<string, TodoTask> byId = this.document.TasksById();
        if (this.IsBoardView)
        {
            bool bySection = TodoBoard.LaneKind(this.document.Header) == "section";
            bool sunday = TodoPlanning.WeekStartsSunday(this.document);
            Func<TodoTask, bool>? match = this.searchText.Trim() is { Length: > 0 } query
                ? TodoViews.Compile(query, now, sunday, prefixNames: true).Matches
                : null;
            bool Matches(TodoTask task) => task.Line == this.boardDraftLine || match == null || match(task);
            TodoRowViewModel Card(TodoTask t)
            {
                List<TodoTask> blockers = TodoPlanning.BlockedBy(t, byId);
                string? image = TodoImages.FirstImage(t) is { } target ? TodoLinks.ResolveFile(target, this.FilePath) : null;
                return new TodoRowViewModel(t, null, blockers.Count > 0, blockers.FirstOrDefault()?.Id, !bySection) { ImageFile = image, WeekStartsSunday = sunday, Header = this.document.Header };
            }

            List<TodoBoardLaneViewModel> fresh = [];
            foreach (TodoBoardLane lane in TodoBoard.Build(this.document, this.hiddenBoardSections))
            {
                if (match != null && !lane.Columns.Any(c => c.Tasks.Any(Matches)))
                {
                    continue;
                }

                // Same-named sections share one lane: it then names no project and takes no colour.
                List<TodoHeading> named = bySection ? [.. this.document.Sections.Where(h => string.Equals(h.Name, lane.Name, StringComparison.Ordinal))] : [];
                TodoHeading? heading = named.Count == 1 ? named[0] : null;
                string parents = heading is { Path.Count: > 1 } ? string.Join(TodoSections.PathSeparator, heading.Path.Take(heading.Path.Count - 1)) + TodoSections.PathSeparator : string.Empty;
                global::Avalonia.Media.IBrush? dot = heading != null ? TodoRowViewModel.BrushOf(TodoSections.ColorOf(this.document.Header, heading).Color) : null;
                fresh.Add(new TodoBoardLaneViewModel(lane.Name, lane.Columns.Select(c =>
                {
                    string key = lane.Name + "\n" + c.Status.Char;
                    int shown = this.closedShown.GetValueOrDefault(key, TodoBoardColumnViewModel.ClosedLimit);
                    IReadOnlyList<TodoTask> tasks = match == null ? c.Tasks : [.. c.Tasks.Where(Matches)];
                    TodoBoardColumnViewModel column = new(c, tasks, Card, shown, () =>
                    {
                        this.closedShown[key] = shown + TodoBoardColumnViewModel.ClosedPage;
                        this.RefreshGroups();
                    }, lane.Name, this.StartAddCard);
                    column.IsAdding = column.Key == this.addingCardKey;
                    return column;
                }), parents, dot));
            }

            if (!this.PatchBoard(fresh))
            {
                this.Lanes.Clear();
                foreach (TodoBoardLaneViewModel lane in fresh)
                {
                    this.Lanes.Add(lane);
                }
            }

            this.boardLines = this.document.Lines;
            return;
        }

        if (this.ShowsAllSheets)
        {
            this.RefreshAllSheetsGroups(now);
            return;
        }

        List<TodoViewGroup> groups = this.currentView == SearchKey ? this.SearchGroups(now) : TodoViews.Build(this.document, this.currentView, now);
        foreach (TodoViewGroup group in groups)
        {
            this.Groups.Add(new TodoGroupViewModel(group, group.Tasks.Select(t =>
            {
                List<TodoTask> blockers = TodoPlanning.BlockedBy(t, byId);
                return new TodoRowViewModel(t, group.IsSuggestion ? TodoPlanning.Suggestion(t, now, byId) : null, blockers.Count > 0, blockers.FirstOrDefault()?.Id) { Header = this.document.Header, IsSearchResult = this.currentView == SearchKey };
            }))
            { EmptyText = this.EmptyTextFor(group) });
        }
    }

    // The sheet's lines when the board was last built, to tell an edit that only changed cards in place.
    private IReadOnlyList<string>? boardLines;

    // An edit that changes cards where they stand (a colour, a tag, a date) swaps those cards alone: rebuilding a board of
    // hundreds of cards draws every one again, which takes a second or more on a big sheet, and loses the focused card.
    // Anything else (a card that changes column, a line added or removed, the header, a heading) rebuilds the board.
    private bool PatchBoard(List<TodoBoardLaneViewModel> fresh)
    {
        IReadOnlyList<string>? before = this.boardLines;
        IReadOnlyList<string> after = this.document.Lines;
        if (before == null || before.Count != after.Count || fresh.Count != this.Lanes.Count)
        {
            return false;
        }

        List<int> changed = [.. Enumerable.Range(0, after.Count).Where(i => !string.Equals(before[i], after[i], StringComparison.Ordinal))];
        if (changed.Exists(i => i < this.document.Header.End || this.document.LineInfo[i].Kind != TodoLineKind.Task && !this.document.AllTasks().Any(t => i > t.Line && i < t.End)))
        {
            return false;
        }

        for (int l = 0; l < fresh.Count; l++)
        {
            TodoBoardLaneViewModel old = this.Lanes[l];
            TodoBoardLaneViewModel now = fresh[l];
            if (old.Name != now.Name || old.Parents != now.Parents || old.Columns.Count != now.Columns.Count)
            {
                return false;
            }

            for (int c = 0; c < now.Columns.Count; c++)
            {
                TodoBoardColumnViewModel oc = old.Columns[c];
                TodoBoardColumnViewModel nc = now.Columns[c];
                if (oc.Key != nc.Key || oc.Name != nc.Name || oc.Total != nc.Total || oc.IsAdding != nc.IsAdding || oc.Rows.Count != nc.Rows.Count
                    || !oc.Rows.Select(static r => r.Line).SequenceEqual(nc.Rows.Select(static r => r.Line)))
                {
                    return false;
                }
            }
        }

        foreach ((TodoBoardColumnViewModel oc, TodoBoardColumnViewModel nc) in this.Lanes.SelectMany(static l => l.Columns).Zip(fresh.SelectMany(static l => l.Columns)))
        {
            for (int r = 0; r < nc.Rows.Count; r++)
            {
                TodoRowViewModel o = oc.Rows[r];
                TodoRowViewModel n = nc.Rows[r];
                bool dirty = changed.Exists(i => i >= n.Task.Line && i < n.Task.End) || o.IsBlocked != n.IsBlocked || o.BlockedBy != n.BlockedBy || o.ImageFile != n.ImageFile;
                if (dirty)
                {
                    oc.Rows[r] = n;
                }
                else
                {
                    o.Rebind(n.Task);
                }
            }
        }

        return true;
    }

    // This sheet first, then the other open sheets: groups of the same name merge, in this sheet's order, and every row
    // names its sheet. A search counts the tasks of every sheet.
    private void RefreshAllSheetsGroups(DateTime now)
    {
        List<TodoWorkspaceViewModel> sheets = [this, .. this.OtherSheets?.Invoke() ?? []];
        List<(string Name, bool Suggestion, string? Empty, List<TodoRowViewModel> Rows)> merged = [];
        int found = 0;
        foreach (TodoWorkspaceViewModel sheet in sheets)
        {
            Dictionary<string, TodoTask> byId = sheet.document.TasksById();
            List<TodoViewGroup> groups = this.currentView == SearchKey
                ? [new TodoViewGroup(string.Empty, sheet.SearchMatches(this.searchText, now), 0, false)]
                : TodoViews.Build(sheet.document, this.currentView, now);
            foreach (TodoViewGroup group in groups)
            {
                found += group.Tasks.Count;
                int at = merged.FindIndex(g => g.Name == group.Name && g.Suggestion == group.IsSuggestion);
                if (at < 0)
                {
                    merged.Add((group.Name, group.IsSuggestion, sheet == this ? this.EmptyTextFor(group) : null, []));
                    at = merged.Count - 1;
                }

                merged[at].Rows.AddRange(group.Tasks.Select(t =>
                {
                    List<TodoTask> blockers = TodoPlanning.BlockedBy(t, byId);
                    return new TodoRowViewModel(t, group.IsSuggestion ? TodoPlanning.Suggestion(t, now, byId) : null, blockers.Count > 0, blockers.FirstOrDefault()?.Id)
                    {
                        Owner = sheet == this ? null : sheet,
                        SheetName = sheet.SheetName,
                        Header = sheet.document.Header,
                        IsSearchResult = this.currentView == SearchKey,
                    };
                }));
            }
        }

        // In the view's own order: a group only another sheet has (Overdue) goes where it belongs, not at the end, and
        // its rows are sorted as one sheet's would be. OrderBy is stable: ties keep this sheet's rows first.
        foreach ((string name, bool suggestion, string? empty, List<TodoRowViewModel> unordered) in merged.OrderBy(g => TodoViews.GroupOrder(this.currentView, g.Name)))
        {
            List<TodoRowViewModel> rows = TodoViews.OrderInGroup(this.currentView, unordered, static r => r.Task, r => (r.Owner ?? this).document, now);
            string title = this.currentView == SearchKey ? Fmt(ViewStrings.Search_InSheets, CountName(found), sheets.Count) : name;
            TodoViewGroup group = new(title, [.. rows.Select(static r => r.Task)], TodoViews.TotalMinutes(rows.Select(static r => r.Task)), suggestion);
            this.Groups.Add(new TodoGroupViewModel(group, rows) { EmptyText = empty ?? ViewStrings.Empty_Default });
        }
    }

    private List<TodoTask> SearchMatches(string query, DateTime now)
    {
        Func<TodoTask, bool> match = TodoViews.CompileQuery(query.Trim(), now, TodoPlanning.WeekStartsSunday(this.document), prefixNames: true);
        return [.. this.document.AllTasks().Where(match)];
    }

    private static string CountName(int count) => count == 0 ? ViewStrings.Search_NoMatch : Plural.Pick(count, ViewStrings.Tasks_One, ViewStrings.Tasks_Other);

    private List<TodoViewGroup> SearchGroups(DateTime now)
    {
        List<TodoTask> found = this.SearchMatches(this.searchText, now);
        return [new TodoViewGroup(CountName(found.Count), found, TodoViews.TotalMinutes(found), false)];
    }
}
