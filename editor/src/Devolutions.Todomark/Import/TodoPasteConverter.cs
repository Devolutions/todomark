namespace Devolutions.Todomark.Import;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public sealed record TodoPasteResult(string Text, ITodoImporter? Importer, int NotExact, string? From = null)
{
    public string Source => this.From ?? this.Importer?.Name ?? string.Empty;
}

public static partial class TodoPasteConverter
{
    // [x]it! lines are already Todomark lines for the most part; converting them on paste would surprise more than help.
    private static readonly string[] PasteFormats = ["todoist-csv", "org", "logseq", "markdown", "taskpaper", "todotxt"];

    [GeneratedRegex(@"^[ \t]*\[.\]( |$)", RegexOptions.Multiline)]
    private static partial Regex TodomarkTaskRegex();

    // Null when the text is already Todomark or plain text: it is then pasted as is.
    public static TodoPasteResult? Convert(string text, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (TodomarkTaskRegex().IsMatch(text))
        {
            // Already Todomark: only "{Group}" prefixes are turned into categories.
            string[] pasted = text.Split('\n');
            return TodoBracePrefixes.HasAny(pasted)
                ? new TodoPasteResult(string.Join("\n", pasted.Select(static l => TodoBracePrefixes.Convert(l.TrimEnd('\r')))).TrimEnd('\n'), null, 0, "{Group} prefixes, now categories")
                : null;
        }

        ITodoImporter? importer = PasteFormats.Select(TodoImporters.Find).OfType<ITodoImporter>().FirstOrDefault(i => i.LooksLike(text));
        if (importer == null)
        {
            return null;
        }

        TodoImportResult result = importer.Import(text, now);
        List<string> lines = [.. result.Lines];

        // A pasted block lands inside a sheet, which keeps its own header.
        if (lines.Count > 0 && lines[0] == "---")
        {
            int end = lines.IndexOf("---", 1);
            if (end > 0)
            {
                lines.RemoveRange(0, end + 1);
            }
        }

        while (lines.Count > 0 && lines[^1].Trim().Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        while (lines.Count > 0 && lines[0].Trim().Length == 0)
        {
            lines.RemoveAt(0);
        }

        int notExact = result.Notes.Count(static n => n.Fidelity != TodoImportFidelity.Exact);
        return lines.Count == 0 ? null : new TodoPasteResult(string.Join("\n", lines), importer, notExact);
    }
}
