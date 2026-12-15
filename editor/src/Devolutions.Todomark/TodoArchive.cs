namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public sealed record TodoArchiveResult(string SheetText, string ArchiveText, int Count);

// Closed tasks, step 3: blocks move to the archive file under a "# yyyy-mm-dd" heading for the day they were closed.
public static partial class TodoArchive
{
    private const int MaxAttempts = 3;

    [GeneratedRegex(@"^(\d+)(d|w|h)$", RegexOptions.IgnoreCase)]
    private static partial Regex DurationRegex();

    // "set archive-after = 7d" (d, w or h); null when off, missing or not a duration.
    public static TimeSpan? ArchiveAfter(TodoDocument doc)
    {
        Match m = DurationRegex().Match(TodoSettings.Get(doc, TodoSettings.ArchiveAfter).Trim());
        if (!m.Success)
        {
            return null;
        }

        int n = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        return char.ToLowerInvariant(m.Groups[2].Value[0]) switch
        {
            'd' => TimeSpan.FromDays(n),
            'w' => TimeSpan.FromDays(n * 7),
            _ => TimeSpan.FromHours(n),
        };
    }

    // Null when the setting points outside the sheet's folder: a file must not make a tool write elsewhere.
    public static string? ArchivePath(TodoDocument doc, string sheetPath)
    {
        string full = Path.GetFullPath(sheetPath);
        string folder = Path.GetDirectoryName(full) ?? string.Empty;
        string setting = TodoSettings.Get(doc, TodoSettings.Archive).Trim();
        string name = setting.Length > 0
            ? setting
            : Path.GetFileNameWithoutExtension(full) + ".archive" + Path.GetExtension(full);
        string path = Path.GetFullPath(Path.Combine(folder, name));
        string root = Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar;
        return path.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? path : null;
    }

    // From the @done tag (a date, or a date and time); null when it has none or it does not read.
    public static DateTime? ClosedAt(TodoTask task)
    {
        string? value = TodoPlanning.Tag(task, "done");
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (DateTime.TryParseExact(value, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime at))
        {
            return at;
        }

        return TodoPlanning.ParseIso(value) is { } day ? day.ToDateTime(TimeOnly.MinValue) : null;
    }

    // Closed top-level tasks closed for "archive-after" or longer; a task without @done is never due.
    public static List<TodoTask> Due(TodoDocument doc, DateTime now)
    {
        TimeSpan? after = ArchiveAfter(doc);
        if (after == null)
        {
            return [];
        }

        return doc.Tasks.Where(t => t.IsClosed && ClosedAt(t) is { } at && now - at >= after.Value).ToList();
    }

    // Tasks that are not closed top-level tasks are ignored; with no @done the day is the day of the move.
    public static TodoArchiveResult Move(TodoDocument sheet, string archiveText, IEnumerable<TodoTask> tasks, DateTime now)
    {
        List<TodoTask> moving = tasks.Where(static t => t.IsClosed && t.Parent == null).OrderBy(static t => t.Line).ToList();
        if (moving.Count == 0)
        {
            return new TodoArchiveResult(sheet.Text, archiveText, 0);
        }

        (List<string> archiveLines, string archiveEol) = TodoParser.Split(archiveText);
        if (archiveText.Length == 0)
        {
            archiveEol = sheet.Eol;
        }

        foreach (IGrouping<string, TodoTask> day in moving.GroupBy(t => ClosedAt(t) is { } at ? TodoPlanning.Iso(DateOnly.FromDateTime(at)) : TodoPlanning.Today(now)).OrderBy(static g => g.Key, StringComparer.Ordinal))
        {
            List<string> block = day.SelectMany(t => sheet.Lines.Skip(t.Line).Take(t.End - t.Line)).ToList();
            archiveLines = AppendUnder(archiveLines, archiveEol, day.Key, block);
        }

        List<string> sheetLines = [.. sheet.Lines];
        foreach (TodoTask task in moving.OrderByDescending(static t => t.Line))
        {
            sheetLines = TodoEdits.RemoveBlock(sheetLines, task.Line, task.End);
        }

        sheetLines = TodoActions.DropEmptyDoneSection(sheetLines);
        return new TodoArchiveResult(string.Join(sheet.Eol, sheetLines), string.Join(archiveEol, archiveLines), moving.Count);
    }

    // Every closed top-level task, whatever "archive-after" says: what an editor's offer to archive a big sheet moves.
    public static List<TodoTask> AllClosed(TodoDocument doc) => doc.Tasks.Where(static t => t.IsClosed && t.Parent == null).ToList();

    // Returns how many tasks moved; throws IOException when a file kept changing on disk. With allClosed, every closed
    // top-level task moves, not only those "archive-after" names.
    public static int Run(string sheetPath, DateTime now, bool allClosed = false)
    {
        using TodoFileStore sheetStore = new(sheetPath);
        for (int attempt = 0; attempt < MaxAttempts; attempt++)
        {
            TodoDocument sheet = TodoParser.Parse(sheetStore.Load());
            List<TodoTask> due = allClosed ? AllClosed(sheet) : Due(sheet, now);
            string? archivePath = ArchivePath(sheet, sheetStore.Path);
            if (due.Count == 0 || archivePath == null)
            {
                return 0;
            }

            using TodoFileStore archiveStore = new(archivePath);
            TodoArchiveResult result = Move(sheet, archiveStore.Load(), due, now);

            // Archive first: a crash between the writes leaves a task in both files, never in neither.
            if (archiveStore.Save(result.ArchiveText) && sheetStore.Save(result.SheetText))
            {
                return result.Count;
            }
        }

        throw new IOException("the sheet or its archive kept changing on disk; nothing more was written after " + MaxAttempts + " attempts");
    }

    private static List<string> AppendUnder(List<string> lines, string eol, string day, List<string> block)
    {
        TodoDocument doc = TodoParser.Parse(lines, eol);
        TodoHeading? heading = doc.Sections.FirstOrDefault(s => s.Name.Trim() == day);
        List<string> output = [.. lines];
        if (heading != null)
        {
            int point = TodoEdits.SectionInsertPoint(doc, heading);

            // A retry after a half-finished run finds its blocks already there.
            if (!ContainsSequence(lines, heading.Line + 1, point, block))
            {
                output.InsertRange(point, block);
            }

            return output;
        }

        while (output.Count > 0 && TodoParser.IsBlank(output[^1]))
        {
            output.RemoveAt(output.Count - 1);
        }

        if (output.Count > 0)
        {
            output.Add(string.Empty);
        }

        output.AddRange(["# " + day, .. block, string.Empty]);
        return output;
    }

    private static bool ContainsSequence(List<string> lines, int from, int to, List<string> block)
    {
        for (int i = from; i + block.Count <= to; i++)
        {
            if (lines.Skip(i).Take(block.Count).SequenceEqual(block))
            {
                return true;
            }
        }

        return false;
    }
}
