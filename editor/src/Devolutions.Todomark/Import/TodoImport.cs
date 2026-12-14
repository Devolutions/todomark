namespace Devolutions.Todomark.Import;

using System;
using System.Collections.Generic;
using System.Linq;

// How faithfully one piece of the source survived: the gap report is built from these.
public enum TodoImportFidelity
{
    // Same meaning in Todomark (todo.txt "x " becomes [x]).
    Exact,

    // Kept, but in another form that a reader still understands (a priority letter D becomes @priority.letter=D).
    Approximated,

    // Kept as plain text or a dotted tag only; no Todomark tool will act on it.
    KeptAsText,

    // Dropped: the source had it and the result does not.
    Lost,
}

// Feature is a short stable name (due, priority, recurrence, time-of-day...) so gaps can be counted across formats.
public sealed record TodoImportNote(int SourceLine, string Feature, TodoImportFidelity Fidelity, string Source, string Result, string Why);

public sealed record TodoImportResult(IReadOnlyList<string> Lines, IReadOnlyList<TodoImportNote> Notes)
{
    public string Text => string.Join("\n", this.Lines) + "\n";
}

public interface ITodoImporter
{
    // Short id used on the command line: todotxt, markdown, xit, taskpaper, org, logseq, todoist-csv, trello, ical...
    string Id { get; }

    string Name { get; }

    // File extensions this importer claims, with the dot, lowercase.
    IReadOnlyList<string> Extensions { get; }

    // A cheap guess from the content, used when the extension says nothing.
    bool LooksLike(string text);

    TodoImportResult Import(string text, DateTime now);
}

public static class TodoImporters
{
    private static readonly List<ITodoImporter> Registered =
    [
        new TodoTxtImporter(), new TaskPaperImporter(), new MarkdownImporter(), new LogseqImporter(),
        new XitImporter(), new OrgImporter(), new TodoistCsvImporter(), new TickTickCsvImporter(), new AsanaCsvImporter(),
        new GoogleTasksImporter(), new TrelloImporter(), new ICalendarImporter(), new PlainListImporter(),
    ];

    public static IReadOnlyList<ITodoImporter> All => Registered;

    public static void Register(ITodoImporter importer)
    {
        if (Registered.All(i => i.Id != importer.Id))
        {
            Registered.Add(importer);
        }
    }

    public static ITodoImporter? Find(string id) => Registered.FirstOrDefault(i => string.Equals(i.Id, id, StringComparison.OrdinalIgnoreCase));

    // Several importers share an extension (.csv, .json), so among those the content decides, then the first one wins.
    // The plain list reads any text, so it is tried last and only when nothing else claims the file.
    public static ITodoImporter? Guess(string path, string text)
    {
        string name = path.ToLowerInvariant();
        List<ITodoImporter> byExtension = Registered.Where(i => i.Extensions.Any(name.EndsWith)).ToList();
        return byExtension.FirstOrDefault(i => i.LooksLike(text))
            ?? byExtension.FirstOrDefault()
            ?? Registered.Where(static i => i is not PlainListImporter).FirstOrDefault(i => i.LooksLike(text))
            ?? Registered.OfType<PlainListImporter>().FirstOrDefault(i => i.LooksLike(text));
    }
}
