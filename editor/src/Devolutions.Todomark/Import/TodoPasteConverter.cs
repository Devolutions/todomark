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

    // A task with a box and no words yet: where Enter leaves the caret in a list.
    public static bool IsEmptyTask(string line) => TodoLabels.TextStart(line) is >= 0 and var at && string.IsNullOrWhiteSpace(line[Math.Min(at, line.Length)..]);

    // Several lines pasted on an empty task ("[ ] "): each plain line becomes a task, as if typed with Enter after each, the
    // first in the box already there. Lines that are tasks, headings, a title over tasks or the details of a task stay what
    // they are, and a first line with its own box takes the place of the empty one. Null when one plain line is pasted, which
    // goes in the box as it is. Added says whether a plain line became a task.
    public static (string Text, bool Added)? OntoEmptyTask(string line, string pasted)
    {
        List<string> source = [.. pasted.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim('\n').Split('\n')];
        List<string> filled = [.. source.Where(static l => l.Trim().Length > 0)];
        if (!IsEmptyTask(line) || filled.Count == 0 || (filled.Count == 1 && !IsTask(filled[0]) && !IsHeading(filled[0])))
        {
            return null;
        }

        string indent = line[..TodoParser.IndentOf(line).Length];
        string box = line.Substring(indent.Length, 3) + " ";
        int margin = filled.Min(static l => TodoParser.IndentOf(l).Width);
        List<string> output = [];
        bool added = false;
        bool underTask = false;
        for (int i = 0; i < source.Count; i++)
        {
            string text = source[i].Trim();
            if (text.Length == 0)
            {
                output.Add(string.Empty);
                underTask = false;
                continue;
            }

            (int width, int length) = TodoParser.IndentOf(source[i]);
            string lead = indent + (margin == 0 ? source[i][..length] : new string(' ', width - margin));
            bool task = IsTask(source[i]);
            bool title = width == margin && i > 0 && source[i - 1].Trim().Length == 0 && i + 1 < source.Count && IsTask(source[i + 1]);
            if (IsHeading(source[i]) || title)
            {
                output.Add(text);
                underTask = false;
            }
            else if (task || (underTask && width > margin))
            {
                output.Add(lead + source[i][length..].TrimEnd());
                underTask = true;
            }
            else
            {
                string body = TodoSelection.BulletBody(text) ?? text;
                bool boxed = TodoSelection.BoxStart(body);
                output.Add((output.Count == 0 ? indent : lead) + (boxed ? string.Empty : output.Count == 0 ? box : "[ ] ") + body);
                added = true;
                underTask = false;
            }
        }

        return (string.Join("\n", output), added);
    }

    private static bool IsTask(string line) => TodomarkTaskRegex().IsMatch(line);

    private static bool IsHeading(string line) => HeadingRegex().IsMatch(line);

    [GeneratedRegex(@"^#{1,6}[ \t]+\S")]
    private static partial Regex HeadingRegex();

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
