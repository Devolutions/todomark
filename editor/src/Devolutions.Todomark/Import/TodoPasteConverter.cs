namespace Devolutions.Todomark.Import;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public sealed record TodoPasteResult(string Text, ITodoImporter Importer, int NotExact, string? Label = null)
{
    public string Source => this.Label ?? this.Importer.Name;
}

public static partial class TodoPasteConverter
{
    // [x]it! lines are already Todomark lines for the most part; converting them on paste would surprise more than help.
    private static readonly string[] PasteFormats = ["todoist-csv", "org", "logseq", "markdown", "taskpaper", "todotxt"];

    [GeneratedRegex(@"^[ \t]*\[.\]( |$)", RegexOptions.Multiline)]
    private static partial Regex TodomarkTaskRegex();

    // A bullet copied from a chat, a mail or a document: "- ", "* ", "• "...
    [GeneratedRegex(@"^[ \t]*(?:[-*+•◦▪‣–—]|☐|□)[ \t]+\S")]
    private static partial Regex BulletRegex();

    // Every line a bullet: a list of things to do, even with no box anywhere. Two lines at least: one line starting with
    // a dash is as often a sentence ("— Yes, we agreed") as an item, and stays as typed.
    private static bool IsBulletList(string text)
    {
        List<string> lines = text.Replace("\r", string.Empty).Split('\n').Where(static l => l.Trim().Length > 0).ToList();
        return lines.Count > 1 && lines.All(static l => BulletRegex().IsMatch(l));
    }

    // Null when the text is already Todomark or plain text: it is then pasted as is.
    public static TodoPasteResult? Convert(string text, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        // Already Todomark, "{Group}" badges included: pasted as is.
        if (TodomarkTaskRegex().IsMatch(text))
        {
            return null;
        }

        ITodoImporter? importer = PasteFormats.Select(TodoImporters.Find).OfType<ITodoImporter>().FirstOrDefault(i => i.LooksLike(text));
        string? label = null;
        if (importer == null && IsBulletList(text))
        {
            importer = TodoImporters.Find("plain");
            label = "a bulleted list";
        }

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
        return lines.Count == 0 ? null : new TodoPasteResult(string.Join("\n", lines), importer, notExact, label);
    }
}
