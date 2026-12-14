namespace Devolutions.Todomark.Import;

using System;
using System.Collections.Generic;
using System.Linq;

// TickTick's CSV backup (Settings > Account > Generate backup): a few preamble rows, then one row per task.
public sealed class TickTickCsvImporter : ITodoImporter
{
    private const string Ns = "ticktick";

    private const string App = "TickTick";

    public string Id => "ticktick-csv";

    public string Name => "TickTick CSV backup";

    public IReadOnlyList<string> Extensions { get; } = [".csv"];

    public bool LooksLike(string text)
    {
        return text.Contains("\"List Name\"", StringComparison.Ordinal) && text.Contains("\"Title\"", StringComparison.Ordinal) && text.Contains("\"taskId\"", StringComparison.Ordinal);
    }

    public TodoImportResult Import(string text, DateTime now)
    {
        ImportNotes notes = new();
        List<(int Line, List<string> Fields)> records = TodoistCsvImporter.ReadCsv(text);
        int headerIndex = records.FindIndex(static r => r.Fields.Any(static f => f.Trim() == "Title") && r.Fields.Any(static f => f.Trim() == "List Name"));
        List<string> lines = [];
        if (headerIndex < 0)
        {
            notes.Add(1, "file", TodoImportFidelity.Lost, "(no header row)", "(nothing)", "The file has no TickTick header row with Title and List Name, so no task could be read.");
            return new TodoImportResult(lines, notes.All);
        }

        for (int i = 0; i < headerIndex; i++)
        {
            notes.AddOnce(records[i].Line, "preamble", TodoImportFidelity.Lost, string.Join(" ", records[i].Fields).Trim(), "(removed)", "The rows before the header describe the backup (date, version, status legend) and hold no task.");
        }

        Dictionary<string, int> columns = new(StringComparer.OrdinalIgnoreCase);
        List<string> header = records[headerIndex].Fields;
        for (int i = 0; i < header.Count; i++)
        {
            columns.TryAdd(header[i].Trim(), i);
        }

        List<(string Folder, string List, AppTask Task)> rows = [];
        foreach ((int line, List<string> fields) in records.Skip(headerIndex + 1))
        {
            string Field(string name) => columns.TryGetValue(name, out int index) && index < fields.Count ? fields[index].Trim() : string.Empty;
            rows.Add((Field("Folder Name"), Field("List Name"), this.ReadRow(line, Field, notes)));
        }

        List<AppTask> roots = TaskAppsKit.Nest(rows.Select(static r => r.Task).ToList(), App, notes);
        HashSet<AppTask> top = roots.ToHashSet();
        string? lastFolder = null;
        foreach (IGrouping<(string Folder, string List), (string Folder, string List, AppTask Task)> group in rows.GroupBy(static r => (r.Folder, r.List)))
        {
            if (lines.Count > 0)
            {
                lines.Add(string.Empty);
            }

            int level = 1;
            if (group.Key.Folder.Length > 0)
            {
                level = 2;
                if (group.Key.Folder != lastFolder)
                {
                    TaskAppsKit.Heading(lines, 1, group.Key.Folder);
                    notes.Add(group.First().Task.Line, "folder", TodoImportFidelity.Exact, group.Key.Folder, "# " + group.Key.Folder, "A TickTick folder is a heading, with its lists as headings under it.");
                }
            }

            lastFolder = group.Key.Folder;
            string listName = group.Key.List.Length > 0 ? group.Key.List : "Inbox";
            TaskAppsKit.Heading(lines, level, listName);
            notes.Add(group.First().Task.Line, "list", TodoImportFidelity.Exact, listName, new string('#', level) + " " + listName, "A TickTick list is a heading in Todomark.");
            foreach ((string _, string _, AppTask task) in group.Where(r => top.Contains(r.Task)).OrderBy(static r => r.Task.Order))
            {
                TaskAppsKit.Write(task, 0, lines);
            }
        }

        return new TodoImportResult(lines, notes.All);
    }

    private AppTask ReadRow(int line, Func<string, string> field, ImportNotes notes)
    {
        AppTask task = new() { Line = line, Key = Empty(field("taskId")), ParentKey = Empty(field("parentId")) };
        task.Order = double.TryParse(field("Order"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double order) ? order : 0;
        notes.AddOnce(line, "id", TodoImportFidelity.Lost, "taskId", "(removed)", "TickTick ids only tie the backup to TickTick's servers; Todomark adds an ^id only when a link needs one.");
        task.Title = TaskAppsKit.Title(field("Title"), line, App, notes);
        string status = field("Status");
        if (status is "1" or "2")
        {
            task.Box = 'x';
            notes.Add(line, "status-done", status == "2" ? TodoImportFidelity.Approximated : TodoImportFidelity.Exact, "Status " + status, "[x]", status == "2" ? "An archived TickTick task was completed and then archived; Todomark has no archive, so it is a done task." : "A completed TickTick task is a done task.");
        }
        else
        {
            notes.Add(line, "status-open", TodoImportFidelity.Exact, "Status " + status, "[ ]", "A TickTick task with status 0 is an open task.");
        }

        if (field("Kind").Equals("NOTE", StringComparison.OrdinalIgnoreCase))
        {
            TaskAppsKit.Keep(task, Ns, "kind", "note", "note-kind", "A TickTick note has no checkbox; Todomark has no such item, so it is a task with a tag that says it was a note.", notes);
        }

        foreach (string tag in field("Tags").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            TaskAppsKit.AddTag(task, tag, Ns, App, notes);
        }

        string priority = field("Priority");
        task.Priority = priority switch { "1" => 1, "3" => 2, "5" => 3, _ => 0 };
        if (task.Priority > 0)
        {
            notes.Add(line, "priority", TodoImportFidelity.Exact, "Priority " + priority, new string('!', task.Priority), "TickTick low, medium and high (1, 3, 5) are !, !! and !!!; 0 has no priority.");
        }

        string zone = field("Timezone");
        bool allDay = !field("Is All Day").Equals("false", StringComparison.OrdinalIgnoreCase);
        this.AddDate(task, field("Start Date"), "<- ", "start", zone, false, notes);
        this.AddDate(task, field("Due Date"), "-> ", "due", zone, !allDay, notes);
        if (TaskAppsKit.ParseDate(field("Completed Time")) is { } done && task.Box == 'x')
        {
            task.Rest.Add("@done=" + (TaskAppsKit.InZone(done, zone) ?? done).Iso);
            notes.Add(line, "completed-date", TodoImportFidelity.Exact, field("Completed Time"), "@done", "The day the task was completed is the reserved @done tag.");
        }

        if (TaskAppsKit.ParseDate(field("Created Time")) is { } created)
        {
            task.Rest.Add("@created=" + (TaskAppsKit.InZone(created, zone) ?? created).Iso);
            notes.Add(line, "created-date", TodoImportFidelity.Exact, field("Created Time"), "@created", "The creation day is the reserved @created tag.");
        }

        if (field("Repeat").Length > 0)
        {
            TaskAppsKit.AddRecurrence(task, field("Repeat"), Ns, App, notes);
        }

        if (field("Reminder").Length > 0)
        {
            TaskAppsKit.Keep(task, Ns, "reminder", field("Reminder"), "reminder", "A TickTick reminder is an offset from the due time (TRIGGER:-PT15M); @remind takes a clock time, so the offset is kept in a tag.", notes);
        }

        if (field("Column Name").Length > 0)
        {
            TaskAppsKit.Keep(task, Ns, "column", field("Column Name"), "board-column", "The kanban column of the task in TickTick is kept in a tag; Todomark boards group by status, category or tag.", notes);
        }

        if (field("Is Floating").Equals("true", StringComparison.OrdinalIgnoreCase))
        {
            TaskAppsKit.Keep(task, Ns, "floating", "true", "floating-time", "A floating TickTick time stays the same clock time in every zone; Todomark times have no zone at all, so the flag is kept.", notes);
        }

        notes.AddOnce(line, "view-settings", TodoImportFidelity.Lost, "View Mode, Column Order", "(removed)", "How TickTick displays a list (list, kanban, timeline) is a view choice, and Todomark keeps no presentation in the file.");
        this.ReadContent(task, field("Content"), field("Is Check list").Equals("Y", StringComparison.OrdinalIgnoreCase), notes);
        return task;
    }

    private void ReadContent(AppTask task, string content, bool checklist, ImportNotes notes)
    {
        if (!checklist)
        {
            TaskAppsKit.Describe(task, content, App, notes);
            return;
        }

        // A checklist task writes its items in Content, one per line, with ▫ for open and ▪ (or a ticked box) for done.
        List<string> description = [];
        foreach (string raw in PlanningFormatsKit.SplitLines(content))
        {
            string l = raw.Trim();
            bool done = l.StartsWith('▪') || l.StartsWith("[x]", StringComparison.OrdinalIgnoreCase) || l.StartsWith("- [x]", StringComparison.OrdinalIgnoreCase);
            bool open = l.StartsWith('▫') || l.StartsWith("[ ]", StringComparison.Ordinal) || l.StartsWith("- [ ]", StringComparison.Ordinal);
            if (!done && !open)
            {
                description.Add(raw);
                continue;
            }

            string itemText = l.TrimStart('▪', '▫', '-', ' ');
            if (itemText.StartsWith('['))
            {
                itemText = itemText.Length > 3 ? itemText[3..] : string.Empty;
            }

            AppTask sub = new() { Line = task.Line, Box = done ? 'x' : ' ', Order = task.Children.Count };
            sub.Title = TaskAppsKit.Title(itemText, task.Line, App, notes);
            task.Children.Add(sub);
            notes.Add(task.Line, "checklist-item", TodoImportFidelity.Exact, l, "[" + sub.Box + "] " + sub.Title, "A TickTick checklist item is a subtask.");
        }

        TaskAppsKit.Describe(task, string.Join("\n", description), App, notes);
    }

    private void AddDate(AppTask task, string raw, string arrow, string feature, string zone, bool timed, ImportNotes notes)
    {
        if (raw.Length == 0)
        {
            return;
        }

        if (TaskAppsKit.ParseDate(raw) is not { } parsed)
        {
            TaskAppsKit.Keep(task, Ns, feature, raw, feature, "Todomark could not read this TickTick date, so the text is kept in a tag.", notes);
            return;
        }

        AppDate? local = TaskAppsKit.InZone(parsed, zone);
        AppDate date = local ?? parsed;
        task.Rest.Add(arrow + date.Iso);
        if (!timed)
        {
            notes.Add(task.Line, feature, local != null || parsed.Time == null ? TodoImportFidelity.Exact : TodoImportFidelity.Approximated, raw, arrow + date.Iso, local != null || parsed.Time == null ? "The TickTick " + feature + " date is the " + feature + " date." : "The time zone " + zone + " is not known here, so the day is taken from the UTC time and may be one off.");
            return;
        }

        task.Rest.Add("@at=" + date.Clock);
        if (local != null)
        {
            notes.Add(task.Line, "due-time", TodoImportFidelity.Exact, raw, arrow + date.Iso + " @at=" + date.Clock, "TickTick writes the time in UTC with the task's zone beside it; the time is turned into that zone's clock time, which @at holds.");
        }
        else
        {
            task.Rest.Add("@ticktick.timezone=UTC");
            notes.Add(task.Line, "due-time", TodoImportFidelity.Approximated, raw, arrow + date.Iso + " @at=" + date.Clock + " @ticktick.timezone=UTC", "The task's time zone is missing or unknown here, so the time stays in UTC and a tag says so.");
        }
    }

    private static string? Empty(string value) => value.Length == 0 ? null : value;
}
