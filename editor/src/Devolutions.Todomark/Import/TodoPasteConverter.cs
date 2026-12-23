namespace Devolutions.Todomark.Import;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public sealed record TodoPasteResult(string Text, ITodoImporter Importer, int NotExact, string? Label = null)
{
    public string Source => this.Label ?? this.Importer.Name;
}

// Text takes the place of the task's line and the Replaced - 1 lines under it. Caret is where the pasted lines end in it. Added
// says whether a plain line became a task.
public sealed record TodoPasteOnTask(string Text, int Replaced, int Caret, bool Added);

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

    // Several lines pasted on an empty task ("[ ] "), where Enter leaves the caret in a list: each plain line becomes a task, as
    // if typed with Enter after each, the first in the box already there. What the sheet reads as a task, a heading or a detail
    // stays what it is, and so does a title over tasks after a blank line. A first line with its own box takes the place of the
    // empty one. Under a task nothing may end its block, so headings and titles become tasks there. The details the empty task
    // had stay with the first one. "line" is the task's line without the selection. Null when one plain line is pasted, which
    // goes in the box as it is.
    public static TodoPasteOnTask? OntoEmptyTask(TodoDocument sheet, int index, string line, string pasted)
    {
        (int own, int ownLength) = TodoParser.IndentOf(line);
        List<string> source = [.. TodoLineEndings.Lines(pasted).SkipWhile(string.IsNullOrWhiteSpace)];
        while (source.Count > 0 && string.IsNullOrWhiteSpace(source[^1]))
        {
            source.RemoveAt(source.Count - 1);
        }

        if (source.Count == 0 || source[0].Trim() == "---" || !TodoParser.IsTaskBody(line[ownLength..], sheet.Statuses)
            || TodoLabels.TextStart(line) is not (>= 0 and var words) || !string.IsNullOrWhiteSpace(line[Math.Min(words, line.Length)..]))
        {
            return null;
        }

        // The lines without their common indent, read as the sheet would read them, with its own statuses.
        int margin = source.Where(static l => !string.IsNullOrWhiteSpace(l)).Min(static l => TodoParser.IndentOf(l).Width);
        List<string> lines = [.. source.Select(l => TodoParser.IndentOf(l) is var (width, length) && margin > 0 ? new string(' ', Math.Max(0, width - margin)) + l[length..] : l)];
        List<string> header = [.. sheet.Lines.Where((_, i) => sheet.LineInfo[i].Kind == TodoLineKind.Header), string.Empty];
        IReadOnlyList<TodoLineInfo> info = TodoParser.Parse([.. header, .. lines], "\n").LineInfo;
        TodoLineKind KindOf(int i) => info[header.Count + i].Kind;
        if (lines.Count == 1 && KindOf(0) == TodoLineKind.Text)
        {
            return null;
        }

        string indent = line[..ownLength];
        List<string> output = [];
        bool added = false;
        for (int i = 0; i < lines.Count; i++)
        {
            string text = lines[i].Trim();
            TodoLineKind kind = KindOf(i);
            bool divides = own == 0 && (kind == TodoLineKind.Heading || (kind == TodoLineKind.Title && i > 0 && text.Length > 0 && lines[i - 1].Trim().Length == 0));
            if (kind == TodoLineKind.Blank)
            {
                output.Add(string.Empty);
            }
            else if (divides || kind is TodoLineKind.Task or TodoLineKind.Note or TodoLineKind.Property or TodoLineKind.Description)
            {
                output.Add(indent + lines[i].TrimEnd());
            }
            else
            {
                string body = kind == TodoLineKind.Heading ? text.TrimStart('#').TrimStart() : TodoSelection.BulletBody(text) ?? text;
                string box = TodoParser.IsTaskBody(body, sheet.Statuses) ? string.Empty : i == 0 ? line.Substring(ownLength, 3) + " " : "[ ] ";
                output.Add((i == 0 ? indent : indent + lines[i][..TodoParser.IndentOf(lines[i]).Length]) + box + body);
                added = true;
            }
        }

        // What was indented under the empty task goes back under the first task, after the details that came with it.
        List<string> details = [.. sheet.Lines.Skip(index + 1).TakeWhile(l => !string.IsNullOrWhiteSpace(l) && TodoParser.IndentOf(l).Width > own)];
        int first = Enumerable.Range(0, lines.Count).FirstOrDefault(i => KindOf(i) != TodoLineKind.Blank && !(own == 0 && KindOf(i) == TodoLineKind.Heading), lines.Count - 1);
        int after = first + 1;
        while (after < output.Count && output[after].Length > 0 && TodoParser.IndentOf(output[after]).Width > own)
        {
            after++;
        }

        int caret = string.Join("\n", output).Length + (after < output.Count ? details.Sum(static l => l.Length + 1) : 0);
        output.InsertRange(after, details);
        return new TodoPasteOnTask(string.Join("\n", output), details.Count + 1, caret, added);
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
