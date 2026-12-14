namespace Devolutions.Todomark.Import;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

// Google Takeout "Tasks.json": { "kind": "tasks#taskLists", "items": [ { "title", "items": [ task... ] } ] }.
public sealed class GoogleTasksImporter : ITodoImporter
{
    private const string Ns = "gtasks";

    private const string App = "Google Tasks";

    public string Id => "google-tasks";

    public string Name => "Google Tasks (Takeout JSON)";

    public IReadOnlyList<string> Extensions { get; } = [".json"];

    public bool LooksLike(string text) => text.TrimStart().StartsWith('{') && text.Contains("tasks#taskList", StringComparison.Ordinal);

    public TodoImportResult Import(string text, DateTime now)
    {
        ImportNotes notes = new();
        List<string> lines = [];
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(text.TrimStart('﻿'), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        }
        catch (JsonException ex)
        {
            notes.Add(1, "file", TodoImportFidelity.Lost, "Tasks.json", "(nothing)", "The file is not valid JSON: " + ex.Message);
            return new TodoImportResult(lines, notes.All);
        }

        using (doc)
        {
            JsonElement root = doc.RootElement;
            List<JsonElement> lists = [];
            if (Str(root, "kind") == "tasks#taskList")
            {
                lists.Add(root);
            }
            else if (root.TryGetProperty("items", out JsonElement items) && items.ValueKind == JsonValueKind.Array)
            {
                lists.AddRange(items.EnumerateArray().Where(static e => e.ValueKind == JsonValueKind.Object));
            }

            foreach (JsonElement list in lists)
            {
                if (lines.Count > 0)
                {
                    lines.Add(string.Empty);
                }

                string title = Str(list, "title") ?? "Tasks";
                int listLine = TaskAppsKit.LineOf(text, Str(list, "id"));
                TaskAppsKit.Heading(lines, 1, title);
                notes.Add(listLine, "list", TodoImportFidelity.Exact, title, "# " + title, "A Google Tasks list is a heading in Todomark.");
                if (list.TryGetProperty("updated", out _))
                {
                    notes.AddOnce(listLine, "sync-stamp", TodoImportFidelity.Lost, "updated", "(removed)", "The time Google last changed a list or task is sync data; Todomark keeps no such stamp.");
                }

                List<AppTask> tasks = [];
                if (list.TryGetProperty("items", out JsonElement taskItems) && taskItems.ValueKind == JsonValueKind.Array)
                {
                    int index = 0;
                    foreach (JsonElement t in taskItems.EnumerateArray().Where(static e => e.ValueKind == JsonValueKind.Object))
                    {
                        tasks.Add(this.ReadTask(t, text, index++, notes));
                    }
                }

                foreach (AppTask task in TaskAppsKit.Nest(tasks, App, notes).OrderBy(static t => t.Order))
                {
                    TaskAppsKit.Write(task, 0, lines);
                }
            }
        }

        return new TodoImportResult(lines, notes.All);
    }

    private AppTask ReadTask(JsonElement t, string text, int index, ImportNotes notes)
    {
        string? id = Str(t, "id");
        AppTask task = new() { Line = TaskAppsKit.LineOf(text, id), Key = id, ParentKey = Str(t, "parent") };

        // Google sorts siblings by "position", a zero-padded number; without it the file order stands.
        task.Order = double.TryParse(Str(t, "position"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double pos) ? pos : index;
        if (id != null)
        {
            notes.AddOnce(task.Line, "id", TodoImportFidelity.Lost, "id", "(removed)", "Google task ids only tie the export to Google's servers; Todomark adds an ^id only when a link needs one.");
        }

        if (t.TryGetProperty("position", out _))
        {
            notes.AddOnce(task.Line, "order", TodoImportFidelity.Exact, "position", "line order", "The position of a task is the order of its line.");
        }

        task.Title = TaskAppsKit.Title(Str(t, "title") ?? string.Empty, task.Line, App, notes);
        string status = Str(t, "status") ?? "needsAction";
        if (status == "completed")
        {
            task.Box = 'x';
            notes.Add(task.Line, "status-done", TodoImportFidelity.Exact, "completed", "[x]", "A completed Google task is a done task.");
            if (TaskAppsKit.ParseDate(Str(t, "completed")) is { } done)
            {
                task.Rest.Add("@done=" + done.Iso);
                notes.Add(task.Line, "completed-date", TodoImportFidelity.Exact, Str(t, "completed")!, "@done=" + done.Iso, "The day the task was completed is the reserved @done tag.");
            }
        }
        else
        {
            notes.Add(task.Line, "status-open", TodoImportFidelity.Exact, status, "[ ]", "A Google task that needs action is an open task.");
        }

        if (TaskAppsKit.ParseDate(Str(t, "due")) is { } due)
        {
            task.Rest.Insert(0, "-> " + due.Iso);
            notes.Add(task.Line, "due", TodoImportFidelity.Exact, Str(t, "due")!, "-> " + due.Iso, "Google Tasks due dates are days (the time in the export is always midnight), the same as a Todomark due date.");
        }

        TaskAppsKit.Describe(task, Str(t, "notes"), App, notes);
        if (t.TryGetProperty("links", out JsonElement links) && links.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement link in links.EnumerateArray())
            {
                string? url = Str(link, "link");
                if (url == null)
                {
                    continue;
                }

                string shown = PlanningFormatsKit.Collapse(((Str(link, "description") ?? string.Empty) + " " + url).Trim());
                task.Description.Add(PlanningFormatsKit.SafeBody(shown, false, out _));
                notes.Add(task.Line, "link", TodoImportFidelity.Approximated, url, shown, "A link attached to a Google task (an email, a document) becomes a description line with its text and address.");
            }
        }

        if (Str(t, "webViewLink") is { } web)
        {
            task.Props.Add("gtasks.url:: " + web);
            notes.AddOnce(task.Line, "web-link", TodoImportFidelity.KeptAsText, web, "gtasks.url:: " + web, "The address of the task in Google Tasks is kept in a property line.");
        }

        if (Bool(t, "deleted"))
        {
            task.Box = '~';
            TaskAppsKit.Keep(task, Ns, "deleted", "true", "deleted", "The task was deleted in Google Tasks but is still in the export, so it is a dropped task with a tag that says why.", notes);
        }

        if (Bool(t, "hidden"))
        {
            TaskAppsKit.Keep(task, Ns, "hidden", "true", "hidden", "Google hides a completed task once the list is cleared; Todomark shows every task, so the flag is kept in a tag.", notes);
        }

        return task;
    }

    private static string? Str(JsonElement e, string name)
    {
        return e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out JsonElement v) && v.ValueKind is JsonValueKind.String or JsonValueKind.Number
            ? (v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText())
            : null;
    }

    private static bool Bool(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.True;
}
