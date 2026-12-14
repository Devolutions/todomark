namespace Devolutions.Todomark.Import;

using System;
using System.Collections.Generic;
using System.Linq;

// An Asana project exported as CSV (project menu > Export/Print > CSV).
public sealed class AsanaCsvImporter : ITodoImporter
{
    private const string Ns = "asana";

    private const string App = "Asana";

    private static readonly string[] KnownColumns =
    [
        "Task ID", "Created At", "Completed At", "Last Modified", "Name", "Section/Column", "Assignee", "Assignee Email", "Start Date", "Due Date",
        "Tags", "Notes", "Projects", "Parent task", "Parent Task", "Blocked By (Dependencies)", "Blocking (Dependencies)",
    ];

    public string Id => "asana-csv";

    public string Name => "Asana CSV export";

    public IReadOnlyList<string> Extensions { get; } = [".csv"];

    public bool LooksLike(string text)
    {
        string first = PlanningFormatsKit.SplitLines(text.TrimStart('﻿')).FirstOrDefault() ?? string.Empty;
        return first.Contains("Task ID", StringComparison.Ordinal) && first.Contains("Section/Column", StringComparison.Ordinal);
    }

    public TodoImportResult Import(string text, DateTime now)
    {
        ImportNotes notes = new();
        List<string> lines = [];
        List<(int Line, List<string> Fields)> records = TodoistCsvImporter.ReadCsv(text);
        if (records.Count == 0)
        {
            return new TodoImportResult(lines, notes.All);
        }

        List<string> header = records[0].Fields.Select(static f => f.Trim()).ToList();
        Dictionary<string, int> columns = new(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < header.Count; i++)
        {
            columns.TryAdd(header[i], i);
        }

        List<(string Section, string Project, AppTask Task, string Parent)> rows = [];
        foreach ((int line, List<string> fields) in records.Skip(1))
        {
            string Field(string name) => columns.TryGetValue(name, out int index) && index < fields.Count ? fields[index].Trim() : string.Empty;
            AppTask task = this.ReadRow(line, Field, header, fields, notes);
            string parent = Field("Parent task").Length > 0 ? Field("Parent task") : Field("Parent Task");
            task.ParentKey = parent.Length > 0 ? parent : null;
            rows.Add((Field("Section/Column"), Field("Projects"), task, parent));
        }

        List<AppTask> roots = this.NestByName(rows.Select(static r => r.Task).ToList(), notes);
        HashSet<AppTask> top = roots.ToHashSet();
        List<string> projects = rows.Select(static r => r.Project).Where(static p => p.Length > 0).Distinct().ToList();
        int sectionLevel = 1;
        if (projects.Count == 1 && rows.All(r => r.Project == projects[0] || r.Parent.Length > 0))
        {
            TaskAppsKit.Heading(lines, 1, projects[0]);
            notes.Add(rows[0].Task.Line, "project", TodoImportFidelity.Exact, projects[0], "# " + projects[0], "The Asana project is the top heading; its sections are headings under it.");
            sectionLevel = 2;
        }
        else
        {
            foreach ((string _, string project, AppTask task, string _) in rows.Where(static r => r.Project.Length > 0))
            {
                TaskAppsKit.Keep(task, Ns, "project", project, "project", "The export mixes several Asana projects, so each task keeps its project in a tag.", notes);
            }
        }

        foreach (IGrouping<string, (string Section, string Project, AppTask Task, string Parent)> group in rows.Where(r => top.Contains(r.Task)).GroupBy(static r => r.Section))
        {
            if (lines.Count > 0)
            {
                lines.Add(string.Empty);
            }

            if (group.Key.Length > 0)
            {
                TaskAppsKit.Heading(lines, sectionLevel, group.Key);
                notes.Add(group.First().Task.Line, "section", TodoImportFidelity.Exact, group.Key, new string('#', sectionLevel) + " " + group.Key, "An Asana section or board column is a heading in Todomark.");
            }

            foreach ((string _, string _, AppTask task, string _) in group)
            {
                TaskAppsKit.Write(task, 0, lines);
            }
        }

        return new TodoImportResult(lines, notes.All);
    }

    // The export names the parent, not its id: the parent is the nearest earlier task with that name, else a later one.
    private List<AppTask> NestByName(List<AppTask> tasks, ImportNotes notes)
    {
        List<AppTask> roots = [];
        for (int i = 0; i < tasks.Count; i++)
        {
            AppTask t = tasks[i];
            if (t.ParentKey == null)
            {
                roots.Add(t);
                continue;
            }

            AppTask? parent = tasks.Take(i).LastOrDefault(p => p.Key == t.ParentKey) ?? tasks.Skip(i + 1).FirstOrDefault(p => p.Key == t.ParentKey && !this.IsUnder(p, t, tasks));
            if (parent != null && !ReferenceEquals(parent, t))
            {
                parent.Children.Add(t);
                notes.Add(t.Line, "nesting", TodoImportFidelity.Exact, "Parent task " + t.ParentKey, "subtask of its parent", "An Asana subtask is an indented subtask.");
            }
            else
            {
                roots.Add(t);
                notes.Add(t.Line, "nesting", TodoImportFidelity.Approximated, "Parent task " + t.ParentKey, "(top level)", "The parent task is not in the export, so the subtask stays at the top level.");
            }
        }

        return roots;
    }

    // True when candidate sits below child already, which would make a loop.
    private bool IsUnder(AppTask candidate, AppTask child, List<AppTask> tasks)
    {
        string? key = candidate.ParentKey;
        for (int guard = 0; key != null && guard < 1000; guard++)
        {
            if (key == child.Key)
            {
                return true;
            }

            key = tasks.FirstOrDefault(p => p.Key == key)?.ParentKey;
        }

        return false;
    }

    private AppTask ReadRow(int line, Func<string, string> field, List<string> header, List<string> fields, ImportNotes notes)
    {
        AppTask task = new() { Line = line, Key = field("Name") };
        notes.AddOnce(line, "id", TodoImportFidelity.Lost, "Task ID", "(removed)", "Asana task ids only tie the export to Asana's servers; Todomark adds an ^id only when a link needs one.");
        notes.AddOnce(line, "sync-stamp", TodoImportFidelity.Lost, "Last Modified", "(removed)", "The time Asana last changed a task is sync data; Todomark keeps no such stamp.");
        task.Title = TaskAppsKit.Title(field("Name"), line, App, notes);
        if (TaskAppsKit.ParseDate(field("Completed At")) is { } done)
        {
            task.Box = 'x';
            task.Rest.Add("@done=" + done.Iso);
            notes.Add(line, "status-done", TodoImportFidelity.Exact, "Completed At", "[x]", "An Asana task with a completion date is a done task.");
            notes.Add(line, "completed-date", TodoImportFidelity.Exact, field("Completed At"), "@done=" + done.Iso, "The day the task was completed is the reserved @done tag.");
        }
        else
        {
            notes.Add(line, "status-open", TodoImportFidelity.Exact, "(no Completed At)", "[ ]", "An Asana task with no completion date is an open task.");
        }

        if (field("Assignee").Length > 0)
        {
            TaskAppsKit.AddPerson(task, field("Assignee"), App, notes);
        }

        if (field("Assignee Email").Length > 0)
        {
            TaskAppsKit.KeepProperty(task, Ns, "assignee-email", field("Assignee Email"), "assignee-email", "Todomark people are names only; the assignee's email is kept in a property line.", notes);
        }

        foreach (string tag in field("Tags").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            TaskAppsKit.AddTag(task, tag, Ns, App, notes);
        }

        this.AddDate(task, field("Start Date"), "<- ", "start", notes);
        this.AddDate(task, field("Due Date"), "-> ", "due", notes);
        if (TaskAppsKit.ParseDate(field("Created At")) is { } created)
        {
            task.Rest.Add("@created=" + created.Iso);
            notes.Add(line, "created-date", TodoImportFidelity.Exact, field("Created At"), "@created=" + created.Iso, "The creation day is the reserved @created tag.");
        }

        TaskAppsKit.Describe(task, field("Notes"), App, notes);
        foreach (string dependency in new[] { "Blocked By (Dependencies)", "Blocking (Dependencies)" })
        {
            if (field(dependency).Length > 0)
            {
                TaskAppsKit.KeepProperty(task, Ns, dependency.StartsWith("Blocked", StringComparison.Ordinal) ? "blocked-by" : "blocking", field(dependency), "dependency", "Asana names the other task; a Todomark dependency needs an ^id on it, so the names are kept in a property line.", notes);
            }
        }

        // Custom fields are extra columns; each non-empty one is kept on its task.
        for (int i = 0; i < header.Count && i < fields.Count; i++)
        {
            if (header[i].Length > 0 && fields[i].Trim().Length > 0 && !KnownColumns.Contains(header[i], StringComparer.OrdinalIgnoreCase))
            {
                TaskAppsKit.KeepProperty(task, Ns, header[i], fields[i].Trim(), "custom-field", "An Asana custom field has no Todomark counterpart, so it is kept in a property line.", notes);
            }
        }

        return task;
    }

    private void AddDate(AppTask task, string raw, string arrow, string feature, ImportNotes notes)
    {
        if (raw.Length == 0)
        {
            return;
        }

        if (TaskAppsKit.ParseDate(raw) is { } date)
        {
            task.Rest.Add(arrow + date.Iso);
            notes.Add(task.Line, feature, TodoImportFidelity.Exact, raw, arrow + date.Iso, feature == "due" ? "An Asana due date is the due date." : "An Asana start date is the start date: the task stays out of Today until then.");
        }
        else
        {
            TaskAppsKit.Keep(task, Ns, feature, raw, feature, "Todomark could not read this Asana date, so the text is kept in a tag.", notes);
        }
    }
}
