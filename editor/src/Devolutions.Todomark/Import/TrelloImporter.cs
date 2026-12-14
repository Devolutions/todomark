namespace Devolutions.Todomark.Import;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

// A Trello board exported as JSON (Menu > Print, export and share > Export as JSON).
public sealed class TrelloImporter : ITodoImporter
{
    private const string Ns = "trello";

    private const string App = "Trello";

    public string Id => "trello";

    public string Name => "Trello board (JSON export)";

    public IReadOnlyList<string> Extensions { get; } = [".json"];

    public bool LooksLike(string text)
    {
        return text.TrimStart().StartsWith('{') && text.Contains("\"cards\"", StringComparison.Ordinal) && text.Contains("\"lists\"", StringComparison.Ordinal);
    }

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
            notes.Add(1, "file", TodoImportFidelity.Lost, "board.json", "(nothing)", "The file is not valid JSON: " + ex.Message);
            return new TodoImportResult(lines, notes.All);
        }

        using (doc)
        {
            JsonElement board = doc.RootElement;
            Dictionary<string, string> members = Objects(board, "members").Where(static m => Str(m, "id") != null)
                .GroupBy(static m => Str(m, "id")!).ToDictionary(static g => g.Key, static g => Str(g.First(), "fullName") ?? Str(g.First(), "username") ?? g.Key);
            Dictionary<string, List<JsonElement>> checklists = Objects(board, "checklists").Where(static c => Str(c, "idCard") != null)
                .GroupBy(static c => Str(c, "idCard")!).ToDictionary(static g => g.Key, static g => g.OrderBy(static c => Num(c, "pos")).ToList());
            Dictionary<string, List<JsonElement>> comments = Objects(board, "actions").Where(static a => Str(a, "type") == "commentCard")
                .Select(static a => (Action: a, Card: a.TryGetProperty("data", out JsonElement d) && d.TryGetProperty("card", out JsonElement c) ? Str(c, "id") : null))
                .Where(static x => x.Card != null).GroupBy(static x => x.Card!).ToDictionary(static g => g.Key, static g => g.Select(static x => x.Action).Reverse().ToList());

            string boardName = Str(board, "name") ?? "Trello board";
            TaskAppsKit.Heading(lines, 1, boardName);
            notes.Add(1, "board", TodoImportFidelity.Exact, boardName, "# " + boardName, "The board is the top heading; its lists are headings under it.");
            notes.AddOnce(1, "id", TodoImportFidelity.Lost, "id", "(removed)", "Trello ids only tie the export to Trello's servers; Todomark adds an ^id only when a link needs one.");
            notes.AddOnce(1, "order", TodoImportFidelity.Exact, "pos", "line order", "The position of a list or card is the order of its lines.");
            List<JsonElement> cards = Objects(board, "cards").ToList();
            foreach (JsonElement list in Objects(board, "lists").OrderBy(static l => Num(l, "pos")))
            {
                string listId = Str(list, "id") ?? string.Empty;
                string listName = Str(list, "name") ?? "List";
                int listLine = TaskAppsKit.LineOf(text, listId);
                lines.Add(string.Empty);
                TaskAppsKit.Heading(lines, 2, listName);
                notes.Add(listLine, "list", TodoImportFidelity.Exact, listName, "## " + listName, "A Trello list is a heading in Todomark.");
                bool listClosed = Bool(list, "closed");
                if (listClosed)
                {
                    notes.Add(listLine, "archived-list", TodoImportFidelity.KeptAsText, listName, "@trello.archived on its cards", "The list is archived in Trello; Todomark has no archived heading, so each of its cards carries the tag.");
                }

                foreach (JsonElement card in cards.Where(c => Str(c, "idList") == listId).OrderBy(static c => Num(c, "pos")))
                {
                    AppTask task = this.ReadCard(card, text, listClosed, members, checklists, comments, notes);
                    TaskAppsKit.Write(task, 0, lines);
                }
            }

            HashSet<string> listIds = Objects(board, "lists").Select(static l => Str(l, "id") ?? string.Empty).ToHashSet(StringComparer.Ordinal);
            List<JsonElement> orphans = cards.Where(c => !listIds.Contains(Str(c, "idList") ?? string.Empty)).ToList();
            if (orphans.Count > 0)
            {
                lines.Add(string.Empty);
                TaskAppsKit.Heading(lines, 2, "Other cards");
                notes.Add(1, "list", TodoImportFidelity.Approximated, "(list not in the export)", "## Other cards", "These cards belong to a list the export does not hold, so they are put under a heading of their own.");
                foreach (JsonElement card in orphans)
                {
                    TaskAppsKit.Write(this.ReadCard(card, text, false, members, checklists, comments, notes), 0, lines);
                }
            }
        }

        return new TodoImportResult(lines, notes.All);
    }

    private AppTask ReadCard(JsonElement card, string text, bool listClosed, Dictionary<string, string> members, Dictionary<string, List<JsonElement>> checklists, Dictionary<string, List<JsonElement>> comments, ImportNotes notes)
    {
        string? id = Str(card, "id");
        AppTask task = new() { Line = TaskAppsKit.LineOf(text, id) };
        task.Title = TaskAppsKit.Title(Str(card, "name") ?? string.Empty, task.Line, App, notes);
        if (Bool(card, "dueComplete"))
        {
            task.Box = 'x';
            notes.Add(task.Line, "status-done", TodoImportFidelity.Exact, "dueComplete", "[x]", "A Trello card marked complete is a done task.");
        }
        else
        {
            notes.Add(task.Line, "status-open", TodoImportFidelity.Exact, "card", "[ ]", "A Trello card that is not marked complete is an open task.");
        }

        if (card.TryGetProperty("labels", out JsonElement labels) && labels.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement label in labels.EnumerateArray())
            {
                string? name = Str(label, "name");
                if (!string.IsNullOrWhiteSpace(name))
                {
                    TaskAppsKit.AddTag(task, name, Ns, App, notes);
                }
                else if (Str(label, "color") is { } color)
                {
                    TaskAppsKit.Keep(task, Ns, "label", color, "label-color", "A Trello label with a colour and no name has no tag name to use, so the colour is kept in a tag.", notes);
                }
            }
        }

        if (card.TryGetProperty("idMembers", out JsonElement ids) && ids.ValueKind == JsonValueKind.Array)
        {
            foreach (string member in ids.EnumerateArray().Where(static m => m.ValueKind == JsonValueKind.String).Select(static m => m.GetString()!))
            {
                TaskAppsKit.AddPerson(task, members.GetValueOrDefault(member, member), App, notes);
            }
        }

        this.AddDate(task, Str(card, "start"), "<- ", "start", notes);
        this.AddDate(task, Str(card, "due"), "-> ", "due", notes);
        TaskAppsKit.Describe(task, Str(card, "desc"), App, notes);
        string? url = Str(card, "shortUrl") ?? Str(card, "url");
        if (url != null)
        {
            task.Description.Add(url);
            notes.Add(task.Line, "link", TodoImportFidelity.Exact, url, url, "The address of the card is kept as a link in its description, so it opens the card in Trello.");
        }

        if (Bool(card, "closed") || listClosed)
        {
            TaskAppsKit.Keep(task, Ns, "archived", "true", "archived", "The card is archived in Trello; Todomark has no archive flag, so it stays in its list with a tag.", notes);
        }

        foreach (JsonElement comment in comments.GetValueOrDefault(id ?? string.Empty, []))
        {
            JsonElement data = comment.GetProperty("data");
            string body = PlanningFormatsKit.Collapse((Str(data, "text") ?? string.Empty).Replace('\n', ' ').Replace('\r', ' '));
            string? who = comment.TryGetProperty("memberCreator", out JsonElement mc) ? PlanningFormatsKit.Slug(Str(mc, "fullName") ?? Str(mc, "username") ?? string.Empty) : null;
            string? day = TaskAppsKit.ParseDate(Str(comment, "date"))?.Iso;
            string note = (day != null ? day + " " : string.Empty) + (who != null ? who + ": " : string.Empty) + body;
            task.Notes.Add(note);
            notes.Add(task.Line, "comment", TodoImportFidelity.Exact, body, "> " + note, "A Trello comment is a dated note by its author.");
        }

        foreach (JsonElement checklist in checklists.GetValueOrDefault(id ?? string.Empty, []))
        {
            task.Children.Add(this.ReadChecklist(checklist, task.Line, notes));
        }

        return task;
    }

    private AppTask ReadChecklist(JsonElement checklist, int line, ImportNotes notes)
    {
        string name = Str(checklist, "name") ?? "Checklist";
        AppTask group = new() { Line = line, Order = Num(checklist, "pos") };
        group.Title = TaskAppsKit.Title(name, line, App, notes);
        notes.Add(line, "checklist", TodoImportFidelity.Approximated, name, "[ ] " + name, "A Trello checklist becomes a subtask with its name, and its items are subtasks under it.");
        foreach (JsonElement item in Objects(checklist, "checkItems").OrderBy(static i => Num(i, "pos")))
        {
            AppTask sub = new() { Line = line, Order = Num(item, "pos") };
            sub.Title = TaskAppsKit.Title(Str(item, "name") ?? string.Empty, line, App, notes);
            sub.Box = Str(item, "state") == "complete" ? 'x' : ' ';
            notes.Add(line, "checklist-item", TodoImportFidelity.Exact, Str(item, "state") ?? "incomplete", "[" + sub.Box + "]", "A checklist item is a subtask; complete is done.");
            this.AddDate(sub, Str(item, "due"), "-> ", "due", notes);
            if (Str(item, "idMember") is { } member)
            {
                TaskAppsKit.Keep(sub, Ns, "member", member, "checklist-member", "The export gives the member of a checklist item by id only, so the id is kept in a tag.", notes);
            }

            group.Children.Add(sub);
        }

        if (group.Children.Count > 0 && group.Children.All(static c => c.Box == 'x'))
        {
            group.Box = 'x';
        }

        return group;
    }

    private void AddDate(AppTask task, string? raw, string arrow, string feature, ImportNotes notes)
    {
        if (TaskAppsKit.ParseDate(raw) is not { } date)
        {
            return;
        }

        task.Rest.Add(arrow + date.Iso);
        if (feature == "due" && date.Clock is { } clock && clock != "00:00")
        {
            // Trello stores the instant in UTC; the zone of the person who set it is not in the export.
            task.Rest.Add("@at=" + clock);
            task.Rest.Add("@trello.timezone=UTC");
            notes.Add(task.Line, "due-time", TodoImportFidelity.Approximated, raw!, "-> " + date.Iso + " @at=" + clock + " @trello.timezone=UTC", "Trello writes the due time in UTC and not the user's zone, so the day and time are UTC and a tag says so.");
        }
        else
        {
            notes.Add(task.Line, feature, TodoImportFidelity.Exact, raw!, arrow + date.Iso, feature == "due" ? "A Trello due date is the due date." : "A Trello start date is the start date: the task stays out of Today until then.");
        }
    }

    private static IEnumerable<JsonElement> Objects(JsonElement e, string name)
    {
        return e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(static x => x.ValueKind == JsonValueKind.Object)
            : [];
    }

    private static string? Str(JsonElement e, string name)
    {
        return e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    }

    private static double Num(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out JsonElement v))
        {
            return 0;
        }

        return v.ValueKind == JsonValueKind.Number ? v.GetDouble() : v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : 0;
    }

    private static bool Bool(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.True;
}
