namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;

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

    public string Icon => this.Key switch
    {
        TodoWorkspaceViewModel.ListKey => "list",
        TodoWorkspaceViewModel.BoardKey => "board",
        TodoViews.Today => "today",
        TodoViews.Planned => "planned",
        TodoViews.Important => "important",
        _ => "view",
    };

    public string CountText => this.Key == TodoWorkspaceViewModel.ListKey || this.count == 0 ? string.Empty : this.count.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

// A heading or title in the side panel's Sections list; a click goes to its line in the list.
public sealed class TodoSectionItem(TodoOutlineEntry entry)
{
    public TodoOutlineEntry Entry { get; } = entry;

    public string Name => this.Entry.Name;

    public string CountText => this.Entry.Open == 0 ? string.Empty : this.Entry.Open.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public global::Avalonia.Thickness Indent => new(Math.Max(0, this.Entry.Level - 1) * 12, 0, 0, 0);
}

public sealed class TodoRowViewModel(TodoTask task, string? why, bool blocked, string? blockedBy, bool showSection = true) : ObservableObject
{
    private bool isEditing;

    private string editText = string.Empty;

    public TodoTask Task { get; } = task;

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

    public int Line => this.Task.Line;

    public string Title => this.Task.Title.Length > 0 ? TaskRowText.Title(this.Task) : this.Task.Text;

    public string Box => this.Task.IsClosed ? "✓" : this.Task.Char == ' ' ? string.Empty : this.Task.Char.ToString();

    public bool IsClosed => this.Task.IsClosed;

    public bool IsActive => this.Task.Status.Kind == TodoStatusKind.Active;

    public bool IsBlocked { get; } = blocked;

    public double RowOpacity => this.IsBlocked || this.IsClosed ? 0.55 : 1;

    public string? Why { get; } = why;

    public bool HasWhy => this.Why != null;

    public string Details
    {
        get
        {
            List<string> parts = [];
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
                parts.Add("⛔ waits for ^" + blockedBy);
            }

            if (this.Task.Section != null && showSection)
            {
                parts.Add("in " + this.Task.Section.Name);
            }

            return string.Join("   ", parts);
        }
    }
}

public sealed class TodoBoardColumnViewModel(TodoBoardColumn column, IEnumerable<TodoRowViewModel> rows)
{
    public string Name { get; } = column.Status.Name + "  [" + column.Status.Char + "]";

    public char Status { get; } = column.Status.Char;

    public string StatusName { get; } = column.Status.Name;

    public List<TodoRowViewModel> Rows { get; } = rows.ToList();

    public string CountText => this.Rows.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

public sealed class TodoBoardLaneViewModel(string name, IEnumerable<TodoBoardColumnViewModel> columns)
{
    public string Name { get; } = name;

    public bool HasName => this.Name.Length > 0;

    public List<TodoBoardColumnViewModel> Columns { get; } = columns.ToList();
}

// One line of the explanation of the list's settings header.
public sealed record TodoGuideLine(string Code, string Meaning);

public sealed class TodoGroupViewModel(TodoViewGroup group, IEnumerable<TodoRowViewModel> rows)
{
    public string Name { get; } = group.Name;

    public string Total { get; } = group.Total > 0 ? TodoPlanning.FormatMinutes(group.Total) + " planned" : string.Empty;

    public bool IsSuggestion { get; } = group.IsSuggestion;

    public string Hint => this.IsSuggestion ? "Suggestions: press + to add one to today" : string.Empty;

    public List<TodoRowViewModel> Rows { get; } = rows.ToList();

    public bool IsEmpty => this.Rows.Count == 0;

    // What fills an empty group in, said where the user is looking.
    public string EmptyText { get; init; } = "Nothing here yet.";
}

// The state behind the workspace: the file text, the current view, and edits as whole new line lists. The editor applies
// those edits to its document, so they join its undo history.
public sealed class TodoWorkspaceViewModel : ObservableObject
{
    public const string ListKey = "list";

    public const string BoardKey = "board";

    public const string SearchKey = "search";

    // The editor settings this editor honours; the others in a file are kept and listed as not applied.
    public static readonly HashSet<string> Supported = [TodoSettings.Inbox, TodoSettings.TypedDates, TodoSettings.Enter, TodoSettings.Indent, TodoSettings.Done];

    private readonly Func<DateTime> clock;

    private bool showSidePanel = true;

    private bool showGuide;

    private bool showRaw;

    private string contextHint = string.Empty;

    private TodoDocument document = TodoParser.Parse(string.Empty);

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
            if (p is TodoRowViewModel row)
            {
                this.CurrentView = ListKey;
                this.RevealLineRequested?.Invoke(this, row.Line);
            }
        });
    }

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
            this.Status = "No sheet named " + link.File + " next to this one";
            return;
        }

        this.OpenSheetRequested?.Invoke(this, (path, link));
    }

    public void RevealLink(TodoSheetLink link)
    {
        int line = TodoLinks.FindLine(this.Document, link);
        if (line < 0)
        {
            this.Status = "Link target not found: " + (link.Heading ?? "^" + link.Id);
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

    public string SettingsTip => "Statuses, board lanes, saved views and editor settings. Now: " + this.HeaderSummary;

    public string HeaderSummary
    {
        get
        {
            TodoHeader header = this.document.Header;
            List<string> parts = [this.document.Statuses.Count + " statuses"];
            if (TodoBoard.LaneKind(header) != "none")
            {
                parts.Add("board lanes by " + TodoBoard.LaneKind(header));
            }

            int views = TodoViews.SavedViews(header).Count;
            if (views > 0)
            {
                parts.Add(views + (views == 1 ? " saved view" : " saved views"));
            }

            return "List settings: " + string.Join(", ", parts);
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

    public bool IsTaskView => !this.IsListView && !this.IsBoardView;

    public string ViewDescription => this.currentView switch
    {
        ListKey => "The whole file. Type tasks as lines starting with [ ].",
        BoardKey => "One column per status. Click a box for done, right-click it to choose a status; Ctrl+← → moves a card.",
        TodoViews.Today => "Tasks marked for today (Ctrl+T), and suggestions due soon.",
        TodoViews.Planned => "Open tasks with a due date (-> date), by when they are due.",
        TodoViews.Important => "Open tasks with a priority (!, !! or !!!).",
        SearchKey => "Words, or the saved-view syntax: @tag @@category #person [x] open closed in:Section -word.",
        _ => "Saved view: " + TodoViews.SavedViews(this.document.Header).FirstOrDefault(v => v.Name == this.currentView)?.Query + this.UnsupportedNotice(),
    };

    // An empty view says how a task gets into it, not just that there is none.
    private string EmptyTextFor(TodoViewGroup group) => group.IsSuggestion ? "Nothing due soon." : this.currentView switch
    {
        TodoViews.Today => "Nothing for today yet. In the list, Ctrl+T on a task puts it here.",
        TodoViews.Planned => "No dates yet. Type a date after a task, like -> friday.",
        TodoViews.Important => "No priorities yet. Ctrl+Shift+1…3 on a task, or end it with !, !! or !!!.",
        SearchKey => "No task matches.",
        _ => "Nothing here yet.",
    };

    private string UnsupportedNotice()
    {
        IReadOnlyList<string> terms = TodoViews.UnsupportedTerms(this.document, this.currentView, this.Now);
        return terms.Count == 0 ? string.Empty : "  ·  Not applied here: " + string.Join(", ", terms);
    }

    public string CurrentView
    {
        get => this.currentView;
        set
        {
            // Picking another view ends the search.
            if (value != SearchKey && this.searchText.Length > 0)
            {
                this.searchText = string.Empty;
                this.OnPropertyChanged(nameof(this.SearchText));
            }

            if (this.SetProperty(ref this.currentView, value))
            {
                this.OnPropertyChanged(nameof(this.IsListView));
                this.OnPropertyChanged(nameof(this.IsTaskView));
                this.OnPropertyChanged(nameof(this.IsBoardView));
                this.OnPropertyChanged(nameof(this.ShowHeaderBar));
                this.OnPropertyChanged(nameof(this.ViewTitle));
                this.OnPropertyChanged(nameof(this.ViewDescription));
                this.RefreshGroups();
            }
        }
    }

    public string ViewTitle => this.currentView == SearchKey ? "Search" : this.NavItems.FirstOrDefault(n => n.Key == this.currentView)?.Name ?? "List";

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
            if (value.Trim().Length == 0)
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
                this.RefreshGroups();
            }
        }
    }

    public string QuickAddText
    {
        get => this.quickAddText;
        set => this.SetProperty(ref this.quickAddText, value);
    }

    public string Status
    {
        get => this.status;
        set => this.SetProperty(ref this.status, value);
    }

    // Called by the editor on every change, and by the host when the file changes on disk.
    public void SetText(string text)
    {
        if (text == this.document.Text && this.NavItems.Count > 0)
        {
            return;
        }

        this.document = TodoParser.Parse(text);
        this.OnPropertyChanged(nameof(this.Text));
        this.OnPropertyChanged(nameof(this.HasHeader));
        this.OnPropertyChanged(nameof(this.ShowHeaderBar));
        this.OnPropertyChanged(nameof(this.HeaderSummary));
        this.OnPropertyChanged(nameof(this.SettingsTip));
        this.RefreshNav();
        this.RefreshGroups();
        this.RefreshGuide();
    }

    private void RefreshGuide()
    {
        List<TodoGuideLine> lines = [];
        int n = 1;
        foreach (TodoStatus s in this.document.Statuses)
        {
            string kind = s.Kind switch
            {
                TodoStatusKind.Closed => "closed",
                TodoStatusKind.Active => "in progress",
                _ => "open",
            };
            lines.Add(new TodoGuideLine("[" + s.Char + "]", s.Name + " (" + kind + ")" + (n <= 9 ? "  ·  Ctrl+" + n : string.Empty)));
            n++;
        }

        TodoHeader header = this.document.Header;
        string lane = TodoBoard.LaneKind(header);
        lines.Add(new TodoGuideLine("lanes", lane == "none" ? "Board has one lane (add “lanes section” to the header to split it)" : "Board lanes by " + lane));
        foreach (TodoSavedView view in TodoViews.SavedViews(header))
        {
            lines.Add(new TodoGuideLine("view", view.Name + " = " + view.Query));
        }

        // Settings this editor applies, then any others the file sets: kept, shown, not applied here.
        Dictionary<string, string> set = TodoSettings.Read(header);
        foreach (TodoSettingInfo info in TodoSettings.Known.Where(static k => Supported.Contains(k.Name)))
        {
            string value = set.TryGetValue(info.Name, out string? v) ? v : info.Default + " (default)";
            lines.Add(new TodoGuideLine("set", info.Name + " = " + value + " · " + info.Meaning));
        }

        foreach ((string name, string value) in set.Where(static s => !Supported.Contains(s.Key)))
        {
            lines.Add(new TodoGuideLine("set", name + " = " + value + " · not applied by this editor"));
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

            if (this.remindersShown.Add(task.Text + "|" + at))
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
            this.Status = query.Length == 0 ? "Type a search first" : "“" + query + "” is already in the side panel";
            return;
        }

        this.Apply(lines);
        this.CurrentView = query;
        this.Status = "Added “" + query + "” to the side panel  ·  Ctrl+Z undoes it";
    }

    public void UnpinView(string name)
    {
        if (TodoHeaderEdits.RemoveView(this.document, name) is { } lines)
        {
            this.Apply(lines);
            this.Status = "Removed “" + name + "” from the side panel  ·  Ctrl+Z undoes it";
        }
    }

    private void Apply(List<string> lines)
    {
        string eol = this.document.Eol;
        this.LinesEdited?.Invoke(this, lines);

        // A host without an editor attached still sees the change.
        this.SetText(string.Join(eol, lines));
    }

    public void SetTaskStatus(TodoTask task, char status) => this.Apply(TodoActions.SetStatus(this.document, task, status, this.Me, this.Now));

    public void ToggleDone(TodoTask task) => this.Apply(TodoActions.ToggleDone(this.document, task, this.Me, this.Now));

    public void StartEdit(TodoRowViewModel row)
    {
        string line = this.document.Lines[row.Line];
        (int _, int indent) = TodoParser.IndentOf(line);
        row.EditText = line.Length > indent + 4 ? line[(indent + 4)..] : string.Empty;
        row.IsEditing = true;
    }

    // Writes the edited text back after the box; the view stays filtered, so a task may leave it once saved.
    public void CommitEdit(TodoRowViewModel row)
    {
        if (!row.IsEditing)
        {
            return;
        }

        row.IsEditing = false;
        List<string> lines = [.. this.document.Lines];
        string line = lines[row.Line];
        (int _, int indent) = TodoParser.IndentOf(line);
        string text = row.EditText.Trim();
        string updated = line[..Math.Min(line.Length, indent + 3)] + (text.Length > 0 ? " " + text : string.Empty);
        if (updated != line)
        {
            lines[row.Line] = updated;
            this.Apply(lines);
        }
    }

    private void EditTask(object? parameter, Func<TodoDocument, TodoTask, List<string>> edit)
    {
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

    // Quick add from outside the sheet (tray box, hotkey): no view rules, straight to the inbox heading.
    public void AddToInbox(string text)
    {
        this.Apply(TodoActions.QuickAdd(this.document, text.Trim(), this.Now));
        this.Status = "Added to Inbox";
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

        this.Apply(TodoActions.QuickAdd(this.document, text, this.Now));
        this.QuickAddText = string.Empty;
        this.Status = "Added to Inbox";
    }

    private void RefreshNav()
    {
        List<(string Key, string Name)> wanted = [(ListKey, "List"), (BoardKey, "Board"), (string.Empty, string.Empty), (TodoViews.Today, "Today"), (TodoViews.Planned, "Planned"), (TodoViews.Important, "Important")];
        List<TodoSavedView> saved = TodoViews.SavedViews(this.document.Header).ToList();
        if (saved.Count > 0)
        {
            wanted.Add((string.Empty, string.Empty));
            wanted.AddRange(saved.Select(static v => (v.Name, v.Name)));
        }
        if (!wanted.Select(static w => w.Key).SequenceEqual(this.NavItems.Select(static n => n.Key)))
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

    public bool HasSections => this.Sections.Count > 0;

    public bool ShowSectionList => this.sectionsExpanded && this.Sections.Count > 0;

    // Replaced only when an entry changed, so typing inside a section keeps the list, its scroll and its selection still.
    private void RefreshSections()
    {
        List<TodoOutlineEntry> outline = TodoOutline.Build(this.document);
        if (outline.SequenceEqual(this.Sections.Select(static s => s.Entry)))
        {
            return;
        }

        int at = 0;
        while (at < outline.Count && at < this.Sections.Count && outline[at] == this.Sections[at].Entry)
        {
            at++;
        }

        this.Sections.RemoveRange(at, this.Sections.Count - at);
        this.Sections.AddRange(outline.Skip(at).Select(static e => new TodoSectionItem(e)));

        this.OnPropertyChanged(nameof(this.HasSections));
        this.OnPropertyChanged(nameof(this.ShowSectionList));
        this.SectionsChanged?.Invoke(this, EventArgs.Empty);
    }

    // The section's line in the current text: the list refreshes when idle, so lines typed just before a click are not in
    // it yet. Found again by name, the n-th of that name.
    public int CurrentLineOf(TodoSectionItem item)
    {
        int nth = this.Sections.TakeWhile(s => !ReferenceEquals(s, item)).Count(s => s.Name == item.Name);
        TodoOutlineEntry? entry = TodoOutline.Build(this.document).Where(e => e.Name == item.Name).Skip(nth).FirstOrDefault();
        return entry?.Line ?? item.Entry.Line;
    }

    // The view marks the section the caret is in again once the list changed.
    public event EventHandler? SectionsChanged;

    private void RefreshCounts()
    {
        this.countsPending = false;
        this.RefreshSections();
        DateTime now = this.Now;
        foreach (TodoNavItem item in this.NavItems)
        {
            item.Count = item.IsSeparator || item.Key is ListKey or BoardKey
                ? 0
                : TodoViews.Build(this.document, item.Key, now).Where(static g => !g.IsSuggestion).Sum(static g => g.Tasks.Count(static t => !t.IsClosed));
        }
    }

    private void RefreshGroups()
    {
        this.Groups.Clear();
        this.Lanes.Clear();
        if (this.IsListView)
        {
            return;
        }

        DateTime now = this.Now;
        Dictionary<string, TodoTask> byId = this.document.TasksById();
        if (this.IsBoardView)
        {
            bool bySection = TodoBoard.LaneKind(this.document.Header) == "section";
            foreach (TodoBoardLane lane in TodoBoard.Build(this.document))
            {
                this.Lanes.Add(new TodoBoardLaneViewModel(lane.Name, lane.Columns.Select(c => new TodoBoardColumnViewModel(c, c.Tasks.Select(t =>
                {
                    List<TodoTask> blockers = TodoPlanning.BlockedBy(t, byId);
                    return new TodoRowViewModel(t, null, blockers.Count > 0, blockers.FirstOrDefault()?.Id, !bySection);
                })))));
            }

            return;
        }

        List<TodoViewGroup> groups = this.currentView == SearchKey ? this.SearchGroups(now) : TodoViews.Build(this.document, this.currentView, now);
        foreach (TodoViewGroup group in groups)
        {
            this.Groups.Add(new TodoGroupViewModel(group, group.Tasks.Select(t =>
            {
                List<TodoTask> blockers = TodoPlanning.BlockedBy(t, byId);
                return new TodoRowViewModel(t, group.IsSuggestion ? TodoPlanning.Suggestion(t, now, byId) : null, blockers.Count > 0, blockers.FirstOrDefault()?.Id);
            }))
            { EmptyText = this.EmptyTextFor(group) });
        }
    }

    private List<TodoViewGroup> SearchGroups(DateTime now)
    {
        Func<TodoTask, bool> match = TodoViews.CompileQuery(this.searchText.Trim(), now, prefixNames: true);
        List<TodoTask> found = this.document.AllTasks().Where(match).ToList();
        string name = found.Count switch
        {
            0 => "No task matches",
            1 => "1 task",
            _ => found.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " tasks",
        };
        return [new TodoViewGroup(name, found, TodoViews.TotalMinutes(found), false)];
    }
}
