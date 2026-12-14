namespace Devolutions.Todomark.Cli;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

// Todomark <command> ...: reads and edits one sheet through TodoFileStore, so an open editor's changes are never lost.
public static class TodoCli
{
    public const int Ok = 0;

    public const int NotFound = 1;

    public const int UsageError = 2;

    public const int WriteConflict = 3;

    private const int MaxAttempts = 3;

    private static readonly HashSet<string> ValueOptions = ["file", "view", "section", "match", "under", "due", "who", "by", "title", "priority", "category", "tag", "untag", "person", "unperson", "status", "from"];

    private static readonly HashSet<string> FlagOptions = ["json", "open", "today", "help", "version", "notes"];

    private const string Name = "Todomark";

    private const string UsageText = """
        usage: Todomark <command> [arguments] [--file <path>] [--json]

          list [--view Today|Planned|Important|<saved>] [--open] [--section <name>] [--match <text>]
          parse
          show <selector>
          add "<task text>" [--section <name>] [--under <selector>] [--due <date or phrase>] [--today]
          done <selector> [--who <name>]
          reopen <selector>
          status <selector> <char> [--who <name>]
          note <selector> "<text>" [--who <name>]
          edit <selector> "<new text>"
          remove <selector>
          update <selector> [--title <words>] [--due <date>|none] [--priority 1-3|none] [--category <name>|none]
                 [--tag <name[=value]>]... [--untag <name>]... [--person <name>]... [--unperson <name>]...
                 [--status <char>] [--section <name>]
          move <selector> --section <name>
          sort <selector> [--by status|priority|due|category|name]
          open <selector>
          import --file <other format> [--from <format>] [--notes]
          help [<command>]
          --version

        open brings the app forward with the caret on the task.
        parse prints the whole file as the spec's data model (JSON).
        update changes only the fields given, on the task's own line; markers it is not told about stay as written.
        --section on add, update or move names a heading; a missing one is created at the end of the file.
        sort reorders the selected task and the sibling tasks right next to it (whole blocks, never across a heading or a blank line).
        add appends to the heading named by the inbox setting (default Inbox) unless --section is given.
        import prints another to-do format (todo.txt, Markdown, TaskPaper...) as Todomark; --notes lists what did not map exactly.
        The file comes from --file, the TODOMARK_FILE environment variable, or the sheet last active in the app.
        Selector: ^id, line:<n> (1-based), or part of the title matching exactly one open task
        (one closed task for reopen).
        Exit codes: 0 ok, 1 not found or ambiguous, 2 usage error, 3 write conflict.

        examples:
          Todomark add "Call the ISP friday @@ops ~30m"
          Todomark list --view Today --json
          Todomark done "call the isp"
          Todomark update ^a1 --due tomorrow --priority 1

        Todomark help <command> shows one command with examples.
        """;

    private const string ShortUsage = """
        usage: Todomark <command> [arguments] [--file <path>] [--json]

        commands: list, show, add, done, reopen, status, note, edit, remove, update, move, sort, open, parse, import
          Todomark help            all commands and options
          Todomark help <command>  one command, with examples
          Todomark --version       the version
        """;

    private static readonly Dictionary<string, string> CommandHelp = new(StringComparer.OrdinalIgnoreCase)
    {
        ["list"] = """
            Todomark list [--view Today|Planned|Important|<saved>] [--open] [--section <name>] [--match <text>]
            Prints one task per line: its line number, box and text. --open leaves out closed tasks.
              Todomark list --view Today
              Todomark list --section Inbox --open --json
            """,
        ["show"] = """
            Todomark show <selector>
            Prints one task with its notes and subtasks.
              Todomark show "call the isp"
              Todomark show line:12 --json
            """,
        ["add"] = """
            Todomark add "<task text>" [--section <name>] [--under <selector>] [--due <date or phrase>] [--today]
            Adds a task under the inbox heading, under --section (created at the end when missing), or as a subtask of --under.
              Todomark add "Call the ISP friday @@ops ~30m"
              Todomark add "Renew the cert" --section Ops --due "next monday"
            """,
        ["done"] = """
            Todomark done <selector> [--who <name>]
            Checks the task off.
              Todomark done "call the isp"
              Todomark done ^a1 --who ana
            """,
        ["reopen"] = """
            Todomark reopen <selector>
            Opens a closed task again; the selector matches closed tasks.
              Todomark reopen "call the isp"
            """,
        ["status"] = """
            Todomark status <selector> <char> [--who <name>]
            Sets the box character: x, /, - or another one the sheet defines.
              Todomark status "deploy" /
            """,
        ["note"] = """
            Todomark note <selector> "<text>" [--who <name>]
            Adds a note line under the task.
              Todomark note "deploy" "waiting on QA"
            """,
        ["edit"] = """
            Todomark edit <selector> "<new text>"
            Replaces the text of the task, markers included; the box and the indent stay.
              Todomark edit line:8 "Call the ISP monday @@ops"
            """,
        ["remove"] = """
            Todomark remove <selector>
            Deletes the task and its subtasks.
              Todomark remove "old idea"
            """,
        ["update"] = """
            Todomark update <selector> [--title <words>] [--due <date>|none] [--priority 1-3|none] [--category <name>|none]
                   [--tag <name[=value]>]... [--untag <name>]... [--person <name>]... [--unperson <name>]...
                   [--status <char>] [--section <name>]
            Changes only the fields given; markers it is not told about stay as written.
              Todomark update ^a1 --due tomorrow --priority 1
              Todomark update "deploy" --tag release=2027.1 --person ana
            """,
        ["move"] = """
            Todomark move <selector> --section <name>
            Moves the task and its subtasks under another heading, created at the end when missing.
              Todomark move "deploy" --section Done
            """,
        ["sort"] = """
            Todomark sort <selector> [--by status|priority|due|category|name]
            Reorders the task and the sibling tasks next to it, never across a heading or a blank line.
              Todomark sort line:5 --by due
            """,
        ["open"] = """
            Todomark open <selector>
            Opens the sheet in the app with the caret on the task.
              Todomark open "deploy"
            """,
        ["parse"] = """
            Todomark parse
            Prints the whole file as the data model of the spec (JSON).
              Todomark parse --file work.todomark > work.json
            """,
        ["import"] = """
            Todomark import --file <other format> [--from <format>] [--notes]
            Prints another to-do format as Todomark; the format is guessed when --from is missing.
            --notes prints what did not map exactly instead.
              Todomark import --file tasks.taskpaper > tasks.todomark
              Todomark import --file todo.txt --from todotxt --notes
            """,
    };

    private enum Scope
    {
        Open,
        Closed,
    }

    // The app hands its arguments here when the first one is a command rather than a file to open.
    public static bool IsCommand(string arg) => CommandHelp.ContainsKey(arg) || arg.ToLowerInvariant() is "help" or "--help" or "version" or "--version";

    public static int Run(string[] args, TextWriter output, TextWriter error, DateTime now, Action<string, int>? open = null)
    {
        bool json = args.Contains("--json");
        try
        {
            Arguments a = Arguments.Parse(args);
            string? first = a.Positionals.Count > 0 ? a.Positionals[0].ToLowerInvariant() : null;
            if (a.Has("version") || first == "version")
            {
                output.WriteLine(Name + " " + Version());
                return Ok;
            }

            if (a.Has("help") || first == "help")
            {
                string? topic = first == "help" ? a.Positionals.ElementAtOrDefault(1) : first;
                output.WriteLine(topic != null && CommandHelp.TryGetValue(topic, out string? one) ? one : UsageText);
                return Ok;
            }

            if (first == null)
            {
                error.WriteLine(ShortUsage);
                return UsageError;
            }

            string command = first;
            if (!CommandHelp.ContainsKey(command))
            {
                throw new CliException(UsageError, "unknown command '" + command + "'" + Suggest(command));
            }

            // import reads another format, so it never falls back to the sheet the app has open.
            string path = a.Value("file") ?? (command == "import" ? null : Environment.GetEnvironmentVariable("TODOMARK_FILE") ?? AppSheet())
                ?? throw new CliException(UsageError, command == "import" ? "import needs --file <path>" : "no file: pass --file <path>, set TODOMARK_FILE, or open a sheet in the app once");
            return command switch
            {
                "open" => Open(a, path, output, open),
                "list" => List(a, path, output, error, json, now),
                "parse" => Parse(a, path, output),
                "import" => Import(a, path, output, error, now),
                "show" => Show(a, path, output, json),
                "add" or "done" or "reopen" or "status" or "note" or "edit" or "remove" or "sort" or "update" or "move" => Write(command, a, path, output, json, now),
                _ => throw new CliException(UsageError, "unknown command '" + command + "'"),
            };
        }
        catch (CliException e)
        {
            ReportError(e, output, error, json);
            return e.Code;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ReportError(new CliException(NotFound, e.Message), output, error, json);
            return NotFound;
        }
    }

    private static int List(Arguments a, string path, TextWriter output, TextWriter error, bool json, DateTime now)
    {
        a.ExpectPositionals(1);
        TodoDocument doc = Load(path);
        IEnumerable<TodoTask> tasks = doc.AllTasks();
        string? view = a.Value("view");
        if (view != null)
        {
            string name = ViewName(doc, view);
            tasks = TodoViews.Build(doc, name, now).Where(static g => !g.IsSuggestion).SelectMany(static g => g.Tasks).Distinct();

            // A filter this tool does not know is not applied; say so on stderr, so the list on stdout stays data.
            foreach (string term in TodoViews.UnsupportedTerms(doc, name, now))
            {
                error.WriteLine("Todomark: filter '" + term + "' is not supported and was not applied");
            }
        }

        if (a.Has("open"))
        {
            tasks = tasks.Where(static t => !t.IsClosed);
        }

        string? section = a.Value("section");
        if (section != null)
        {
            tasks = tasks.Where(t => InSection(t, section));
        }

        string? match = a.Value("match");
        if (match != null)
        {
            tasks = tasks.Where(t => t.Text.Contains(match, StringComparison.OrdinalIgnoreCase));
        }

        List<TodoTask> list = tasks.ToList();
        if (json)
        {
            output.WriteLine(Json(w =>
            {
                w.WriteStartArray();
                foreach (TodoTask task in list)
                {
                    WriteTask(w, task);
                }

                w.WriteEndArray();
            }));
        }
        else
        {
            foreach (TodoTask task in list)
            {
                output.WriteLine(Describe(task));
            }
        }

        return Ok;
    }

    // Converts another to-do format to Todomark on stdout; --notes prints what did not survive instead.
    private static int Open(Arguments a, string path, TextWriter output, Action<string, int>? open)
    {
        a.ExpectPositionals(2);
        TodoTask task = Resolve(Load(path), a.Positionals[1], Scope.Open);
        if (open == null)
        {
            throw new CliException(UsageError, "open needs the Todomark app next to the command line");
        }

        open(Path.GetFullPath(path), task.Line);
        output.WriteLine("opened " + Describe(task));
        return Ok;
    }

    private static string Version() => typeof(TodoCli).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    // The sheet the app showed last, from its settings, so a plain "Todomark add" lands where the user works.
    private static string? AppSheet()
    {
        string settings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Devolutions", "Todomark", "settings.json");
        try
        {
            using JsonDocument json = JsonDocument.Parse(File.ReadAllText(settings));
            foreach (string key in new[] { "ActiveFile", "FilePath" })
            {
                if (json.RootElement.TryGetProperty(key, out JsonElement value) && value.GetString() is { } file && File.Exists(file))
                {
                    return file;
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
        }

        return null;
    }

    private static string Suggest(string typed)
    {
        string best = CommandHelp.Keys.MinBy(c => Distance(typed, c))!;
        return Distance(typed, best) <= 2 ? "; did you mean '" + best + "'?" : string.Empty;
    }

    private static int Distance(string a, string b)
    {
        int[] row = [.. Enumerable.Range(0, b.Length + 1)];
        for (int i = 1; i <= a.Length; i++)
        {
            int diagonal = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int above = row[j];
                row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                diagonal = above;
            }
        }

        return row[b.Length];
    }

    private static int Import(Arguments a, string path, TextWriter output, TextWriter error, DateTime now)
    {
        a.ExpectPositionals(1);
        string text = File.ReadAllText(path);
        string? from = a.Value("from");
        Devolutions.Todomark.Import.ITodoImporter importer = (from != null ? Devolutions.Todomark.Import.TodoImporters.Find(from) : Devolutions.Todomark.Import.TodoImporters.Guess(path, text))
            ?? throw new CliException(UsageError, "unknown format: pass --from " + string.Join("|", Devolutions.Todomark.Import.TodoImporters.All.Select(static i => i.Id)));
        Devolutions.Todomark.Import.TodoImportResult result = importer.Import(text, now);
        if (a.Has("notes"))
        {
            foreach (Devolutions.Todomark.Import.TodoImportNote n in result.Notes)
            {
                output.WriteLine(n.SourceLine + "\t" + n.Feature + "\t" + n.Fidelity + "\t" + n.Why);
            }
        }
        else
        {
            output.Write(result.Text);
        }

        error.WriteLine(importer.Name + ": " + result.Notes.Count(static n => n.Fidelity != Devolutions.Todomark.Import.TodoImportFidelity.Exact) + " feature(s) not mapped exactly");
        return Ok;
    }

    private static int Parse(Arguments a, string path, TextWriter output)
    {
        a.ExpectPositionals(1);
        output.WriteLine(TodoDataModel.ToJson(Load(path), indented: true));
        return Ok;
    }

    private static int Show(Arguments a, string path, TextWriter output, bool json)
    {
        a.ExpectPositionals(2);
        TodoDocument doc = Load(path);
        TodoTask task = Resolve(doc, a.Positionals[1], Scope.Open);
        if (json)
        {
            output.WriteLine(Json(w =>
            {
                w.WriteStartObject();
                WriteTaskFields(w, task);
                w.WriteStartArray("children");
                foreach (TodoTask child in task.Children)
                {
                    WriteTask(w, child);
                }

                w.WriteEndArray();
                w.WriteStartArray("notes");
                foreach (TodoNote note in task.Notes)
                {
                    w.WriteStartObject();
                    w.WriteNumber("line", note.Line + 1);
                    w.WriteString("date", note.Date);
                    w.WriteString("who", note.Who);
                    w.WriteString("text", note.Body);
                    w.WriteEndObject();
                }

                w.WriteEndArray();
                w.WriteStartObject("properties");
                foreach (IGrouping<string, TodoProperty> property in task.Properties.GroupBy(static p => p.Name))
                {
                    w.WriteString(property.Key, string.Join("\n", property.Select(static p => p.Value)));
                }

                w.WriteEndObject();
                w.WriteStartArray("lines");
                for (int i = task.Line; i < task.End; i++)
                {
                    w.WriteStringValue(doc.Lines[i]);
                }

                w.WriteEndArray();
                w.WriteEndObject();
            }));
        }
        else
        {
            for (int i = task.Line; i < task.End; i++)
            {
                output.WriteLine((i + 1).ToString(CultureInfo.InvariantCulture).PadLeft(5) + "  " + doc.Lines[i]);
            }
        }

        return Ok;
    }

    private static int Write(string command, Arguments a, string path, TextWriter output, bool json, DateTime now)
    {
        using TodoFileStore store = new(path);
        for (int attempt = 0; attempt < MaxAttempts; attempt++)
        {
            TodoDocument doc = TodoParser.Parse(store.Load());
            (List<string> lines, int line, TodoTask? removed) = Apply(command, a, doc, now);
            string text = string.Join(doc.Eol, lines);
            if (!store.Save(text))
            {
                // An editor or sync client wrote the file since it was read: reload and apply the edit again.
                continue;
            }

            TodoTask? task = removed ?? TodoParser.Parse(text).LineInfo[line].Task;
            if (json)
            {
                output.WriteLine(Json(w =>
                {
                    w.WriteStartObject();
                    w.WriteBoolean("ok", true);
                    w.WriteString("command", command);
                    if (task != null)
                    {
                        w.WritePropertyName("task");
                        WriteTask(w, task);
                    }

                    w.WriteEndObject();
                }));
            }
            else if (task != null)
            {
                output.WriteLine((removed != null ? "removed " : string.Empty) + Describe(task));
            }

            return Ok;
        }

        throw new CliException(WriteConflict, "the file kept changing on disk; nothing was written after " + MaxAttempts + " attempts");
    }

    private static (List<string> Lines, int Line, TodoTask? Removed) Apply(string command, Arguments a, TodoDocument doc, DateTime now)
    {
        string who = a.Value("who") ?? "agent";
        switch (command)
        {
            case "add":
            {
                a.ExpectPositionals(2);
                return Add(a, doc, now);
            }

            case "done":
            {
                a.ExpectPositionals(2);
                TodoTask task = Resolve(doc, a.Positionals[1], Scope.Open);
                List<string> lines = task.IsClosed ? [.. doc.Lines] : TodoActions.SetStatus(doc, task, TodoActions.DoneChar(doc), who, now);
                return (lines, task.Line, null);
            }

            case "reopen":
            {
                a.ExpectPositionals(2);
                TodoTask task = Resolve(doc, a.Positionals[1], Scope.Closed);
                return (TodoActions.SetStatus(doc, task, ' ', who, now), task.Line, null);
            }

            case "status":
            {
                a.ExpectPositionals(3);
                string box = a.Positionals[2];
                if (box.Length == 3 && box[0] == '[' && box[2] == ']')
                {
                    box = box[1..2];
                }

                if (box.Length != 1)
                {
                    throw new CliException(UsageError, "the status must be one character, for example x, -, ? or ' '");
                }

                TodoTask task = Resolve(doc, a.Positionals[1], Scope.Open);
                return (TodoActions.SetStatus(doc, task, box[0], who, now), task.Line, null);
            }

            case "note":
            {
                a.ExpectPositionals(3);
                string text = RequireText(a.Positionals[2]);
                TodoTask task = Resolve(doc, a.Positionals[1], Scope.Open);
                return (TodoEdits.AddNote(doc.Lines, task, who, text, TodoPlanning.Today(now)), task.Line, null);
            }

            case "update":
            {
                // Each option changes one field on the task's own line; --section also moves its block there.
                a.ExpectPositionals(2);
                TodoTask task = Resolve(doc, a.Positionals[1], Scope.Open);
                string? due = a.Value("due");
                if (due != null && !string.Equals(due, TodoUpdate.None, StringComparison.OrdinalIgnoreCase))
                {
                    due = TodoPlanning.ParseIso(due) != null ? due : TodoPlanning.TypedDate("x " + due.Trim(), now)?.Due
                        ?? throw new CliException(UsageError, "unknown date '" + due + "': use yyyy-mm-dd, today, friday, next week, in 3 days, dec 20, or none");
                }

                int? priority = a.Value("priority") switch
                {
                    null => null,
                    "none" or "0" => 0,
                    "1" or "!" => 1,
                    "2" or "!!" => 2,
                    "3" or "!!!" => 3,
                    string p => throw new CliException(UsageError, "unknown priority '" + p + "': use 1, 2, 3 or none"),
                };

                TodoUpdateRequest request = new()
                {
                    Title = a.Value("title") is { } title ? RequireText(title) : null,
                    Due = due,
                    Priority = priority,
                    Category = a.Value("category"),
                    AddTags = a.All("tag"),
                    RemoveTags = a.All("untag"),
                    AddPeople = a.All("person"),
                    RemovePeople = a.All("unperson"),
                    Section = a.Value("section"),
                };

                (List<string> lines, int line) = TodoUpdate.Apply(doc, task, request);
                string? status = a.Value("status");
                if (status != null)
                {
                    string box = status.Length == 3 && status[0] == '[' ? status[1..2] : status;
                    if (box.Length != 1)
                    {
                        throw new CliException(UsageError, "the status must be one character, for example x, -, ? or ' '");
                    }

                    TodoDocument updated = TodoParser.Parse(string.Join(doc.Eol, lines));
                    lines = TodoActions.SetStatus(updated, updated.LineInfo[line].Task!, box[0], who, now);
                }

                return (lines, line, null);
            }

            case "move":
            {
                a.ExpectPositionals(2);
                string section = a.Value("section") ?? throw new CliException(UsageError, "move needs --section <name>");
                TodoTask task = Resolve(doc, a.Positionals[1], Scope.Open);
                (List<string> lines, int line) = TodoUpdate.MoveToSection(doc.Lines, task, section);
                return (lines, line, null);
            }

            case "sort":
            {
                // The task names the run to sort: it and the sibling tasks next to it, never across a heading or blank line.
                a.ExpectPositionals(2);
                TodoTask task = Resolve(doc, a.Positionals[1], Scope.Open);
                TodoSortKey key = (a.Value("by") ?? "status").ToLowerInvariant() switch
                {
                    "status" => TodoSortKey.Status,
                    "priority" => TodoSortKey.Priority,
                    "due" => TodoSortKey.Due,
                    "category" => TodoSortKey.Category,
                    "name" or "title" => TodoSortKey.Title,
                    string other => throw new CliException(UsageError, "unknown sort '" + other + "'; use status, priority, due, category or name"),
                };
                int start = TodoSort.RunAt(doc, task.Line)?.Start ?? task.Line;
                return (TodoSort.Sort(doc, task.Line, key), start, null);
            }

            case "edit":
            {
                a.ExpectPositionals(3);
                string text = RequireText(a.Positionals[2]);
                TodoTask task = Resolve(doc, a.Positionals[1], Scope.Open);
                return (TodoEdits.SetText(doc.Lines, task.Line, text), task.Line, null);
            }

            default:
            {
                a.ExpectPositionals(2);
                TodoTask task = Resolve(doc, a.Positionals[1], Scope.Open);
                return (TodoEdits.RemoveBlock(doc.Lines, task.Line, task.End), task.Line, task);
            }
        }
    }

    private static (List<string> Lines, int Line, TodoTask? Removed) Add(Arguments a, TodoDocument doc, DateTime now)
    {
        string body = RequireText(a.Positionals[1]);
        string? due = a.Value("due");
        if (due != null)
        {
            string date = TodoPlanning.ParseIso(due) != null ? due : TodoPlanning.TypedDate("x " + due.Trim(), now)?.Due
                ?? throw new CliException(UsageError, "unknown date '" + due + "': use yyyy-mm-dd, today, friday, next week, in 3 days, dec 20...");
            body = TodoEdits.SetDue(body, date);
        }
        else
        {
            body = TodoPlanning.WithTypedDate(body, now) ?? body;
        }

        if (a.Has("today"))
        {
            body = TodoEdits.SetTag(body, "day", TodoPlanning.Today(now));
        }

        string? under = a.Value("under");
        if (under != null)
        {
            TodoTask parent = Resolve(doc, under, Scope.Open);
            return (TodoEdits.Insert(doc.Lines, parent.End, new string(' ', parent.Indent + 4) + "[ ] " + body), parent.End, null);
        }

        (List<string> lines, int line) = TodoActions.AddToSection(doc, a.Value("section"), body);
        return (lines, line, null);
    }

    private static TodoDocument Load(string path)
    {
        using TodoFileStore store = new(path);
        return TodoParser.Parse(store.Load());
    }

    private static string RequireText(string text)
    {
        string trimmed = text.Trim();
        return trimmed.Length > 0 && !trimmed.Contains('\n') ? trimmed : throw new CliException(UsageError, "the text must be one non-empty line");
    }

    private static string ViewName(TodoDocument doc, string view)
    {
        foreach (string name in new[] { TodoViews.Today, TodoViews.Planned, TodoViews.Important }.Concat(TodoViews.SavedViews(doc.Header).Select(static v => v.Name)))
        {
            if (string.Equals(name, view, StringComparison.OrdinalIgnoreCase))
            {
                return name;
            }
        }

        throw new CliException(UsageError, "unknown view '" + view + "'");
    }

    private static bool InSection(TodoTask task, string name)
    {
        for (TodoHeading? s = task.Section; s != null; s = s.Parent)
        {
            if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return task.TitleGroup != null && string.Equals(task.TitleGroup.Name, name, StringComparison.OrdinalIgnoreCase);
    }

    private static TodoTask Resolve(TodoDocument doc, string selector, Scope scope)
    {
        string s = selector.Trim();
        if (s.StartsWith('^'))
        {
            return doc.AllTasks().FirstOrDefault(t => string.Equals(t.Id, s[1..], StringComparison.OrdinalIgnoreCase))
                ?? throw new CliException(NotFound, "no task has the id " + s);
        }

        if (s.StartsWith("line:", StringComparison.OrdinalIgnoreCase))
        {
            if (!int.TryParse(s[5..], NumberStyles.None, CultureInfo.InvariantCulture, out int n))
            {
                throw new CliException(UsageError, "bad line selector '" + s + "'");
            }

            TodoLineInfo? info = n >= 1 && n <= doc.LineInfo.Count ? doc.LineInfo[n - 1] : null;
            return info is { Kind: TodoLineKind.Task, Task: not null } ? info.Task : throw new CliException(NotFound, "line " + n + " is not a task");
        }

        List<TodoTask> candidates = doc.AllTasks()
            .Where(t => t.IsClosed == (scope == Scope.Closed) && t.Title.Contains(s, StringComparison.OrdinalIgnoreCase)).ToList();
        if (candidates.Count > 1)
        {
            List<TodoTask> exact = candidates.Where(t => string.Equals(t.Title.Trim(), s, StringComparison.OrdinalIgnoreCase)).ToList();
            if (exact.Count == 1)
            {
                return exact[0];
            }
        }

        return candidates.Count switch
        {
            1 => candidates[0],
            0 => throw new CliException(NotFound, "no " + (scope == Scope.Closed ? "closed" : "open") + " task matches '" + s + "'"),
            _ => throw new CliException(NotFound, candidates.Count + " tasks match '" + s + "': use ^id or line:<n>", candidates),
        };
    }

    private static string Describe(TodoTask task)
    {
        return (task.Line + 1).ToString(CultureInfo.InvariantCulture) + " [" + task.Char + "] " + task.Text;
    }

    private static void ReportError(CliException e, TextWriter output, TextWriter error, bool json)
    {
        if (json)
        {
            output.WriteLine(Json(w =>
            {
                w.WriteStartObject();
                w.WriteString("error", e.Code switch { NotFound => "not_found", WriteConflict => "conflict", _ => "usage" });
                w.WriteString("message", e.Message);
                if (e.Candidates != null)
                {
                    w.WriteStartArray("candidates");
                    foreach (TodoTask task in e.Candidates)
                    {
                        WriteTask(w, task);
                    }

                    w.WriteEndArray();
                }

                w.WriteEndObject();
            }));
            return;
        }

        error.WriteLine("Todomark: " + e.Message);
        foreach (TodoTask task in e.Candidates ?? [])
        {
            error.WriteLine("  " + Describe(task));
        }

        if (e.Code == UsageError)
        {
            error.WriteLine("run 'Todomark help' for usage");
        }
    }

    private static string Json(Action<Utf8JsonWriter> write)
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter w = new(stream, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            write(w);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteTask(Utf8JsonWriter w, TodoTask task)
    {
        w.WriteStartObject();
        WriteTaskFields(w, task);
        w.WriteEndObject();
    }

    private static void WriteTaskFields(Utf8JsonWriter w, TodoTask task)
    {
        w.WriteNumber("line", task.Line + 1);
        w.WriteString("id", task.Id);
        w.WriteString("status", task.Char.ToString());
        w.WriteString("statusName", task.Status.Name);
        w.WriteString("statusKind", task.Status.Kind.ToString().ToLowerInvariant());
        w.WriteString("text", task.Text);
        w.WriteString("title", task.Title);
        w.WriteString("due", task.Due);
        w.WriteString("start", task.Start ?? TodoPlanning.Tag(task, "start"));
        w.WriteNumber("priority", task.Priority);
        w.WriteNumber("estimateMinutes", task.Estimate);
        w.WriteString("category", task.Category);
        w.WriteStartArray("tags");
        foreach (TodoMarker tag in task.Tags)
        {
            w.WriteStartObject();
            w.WriteString("name", tag.Name);
            w.WriteString("value", tag.Value);
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteStartArray("people");
        foreach (TodoMarker person in task.People)
        {
            w.WriteStringValue(person.Name);
        }

        w.WriteEndArray();
        w.WriteString("section", task.Section?.Name ?? task.TitleGroup?.Name);
        if (task.Parent != null)
        {
            w.WriteNumber("parent", task.Parent.Line + 1);
        }
        else
        {
            w.WriteNull("parent");
        }
    }

    private sealed class CliException(int code, string message, IReadOnlyList<TodoTask>? candidates = null) : Exception(message)
    {
        public int Code { get; } = code;

        public IReadOnlyList<TodoTask>? Candidates { get; } = candidates;
    }

    private sealed class Arguments
    {
        public List<string> Positionals { get; } = [];

        private Dictionary<string, string> Values { get; } = [];

        // Options given several times (--tag, --person) keep every value; Value returns the last one.
        private Dictionary<string, List<string>> AllValues { get; } = [];

        private HashSet<string> Flags { get; } = [];

        public static Arguments Parse(string[] args)
        {
            Arguments a = new();
            bool literal = false;
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (literal || !arg.StartsWith("--", StringComparison.Ordinal))
                {
                    a.Positionals.Add(arg);
                    continue;
                }

                if (arg == "--")
                {
                    literal = true;
                    continue;
                }

                string name = arg[2..].ToLowerInvariant();
                int eq = name.IndexOf('=');
                if (eq > 0 && ValueOptions.Contains(name[..eq]))
                {
                    a.Set(name[..eq], arg[(eq + 3)..]);
                }
                else if (ValueOptions.Contains(name))
                {
                    if (i + 1 >= args.Length)
                    {
                        throw new CliException(UsageError, arg + " needs a value");
                    }

                    a.Set(name, args[++i]);
                }
                else if (FlagOptions.Contains(name))
                {
                    a.Flags.Add(name);
                }
                else
                {
                    throw new CliException(UsageError, "unknown option " + arg);
                }
            }

            return a;
        }

        public string? Value(string name) => this.Values.GetValueOrDefault(name);

        public IReadOnlyList<string> All(string name) => this.AllValues.TryGetValue(name, out List<string>? list) ? list : [];

        private void Set(string name, string value)
        {
            this.Values[name] = value;
            if (!this.AllValues.TryGetValue(name, out List<string>? list))
            {
                list = [];
                this.AllValues[name] = list;
            }

            list.Add(value);
        }

        public bool Has(string name) => this.Flags.Contains(name);

        public void ExpectPositionals(int count)
        {
            if (this.Positionals.Count != count)
            {
                throw new CliException(UsageError, "'" + this.Positionals[0] + "' takes " + (count - 1) + " argument(s), got " + (this.Positionals.Count - 1)
                    + " (quote text that contains spaces)");
            }
        }
    }
}
