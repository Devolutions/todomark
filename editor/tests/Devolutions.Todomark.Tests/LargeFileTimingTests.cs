namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Xunit;

// Timings on a real, large sheet. Runs only when TODOMARK_PERF_FILE names a file, so CI never depends on it.
public sealed class LargeFileTimingTests(ITestOutputHelper output)
{
    private static readonly string? File = Environment.GetEnvironmentVariable("TODOMARK_PERF_FILE");

    [Fact]
    public void TimeTheCoreOperations()
    {
        if (File == null || !System.IO.File.Exists(File))
        {
            return;
        }

        string text = System.IO.File.ReadAllText(File);
        DateTime now = new(2026, 12, 14, 10, 0, 0);
        TodoDocument doc = TodoParser.Parse(text);
        int middle = doc.Lines.Count / 2;
        int taskLine = Enumerable.Range(middle, doc.Lines.Count - middle).First(i => doc.LineInfo[i].Kind == TodoLineKind.Task);
        string edited = text.Replace(doc.Lines[taskLine], doc.Lines[taskLine] + " x", StringComparison.Ordinal);

        this.Time("parse", () => TodoParser.Parse(text));
        string[] raw = text.Split('\n');
        this.Time("markers only", () => { foreach (string l in raw) { TodoParser.ParseMarkers(l); } });
        this.Time("parse x2 size", () => TodoParser.Parse(text + "\n" + text));
        this.Time("complete @@", () => TodoCompletion.Suggest(doc, "[ ] a @@", 8, now));
        this.Time("complete @", () => TodoCompletion.Suggest(doc, "[ ] a @", 7, now));
        this.Time("sort run", () => TodoSort.Sort(doc, taskLine, TodoSortKey.Status));
        this.Time("merge (one line)", () => TodoMerge.Merge(text, edited, text));
        this.Time("changed lines", () => TodoMerge.ChangedLineCount(text, edited));
        this.Time("all tasks walk", () => TodoEdits.AllTasks(doc).Count());
        this.Time("row titles", () => TodoEdits.AllTasks(doc).Select(TaskRowText.Title).Count());
        // A save as it was (write, move) next to one as it is (flushed, length checked, backup check), on a copy.
        string folder = Path.Combine(Path.GetTempPath(), "todomark-perf-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        string backups = TodoBackups.Root;
        try
        {
            TodoBackups.Root = Path.Combine(folder, "backups");
            string copy = Path.Combine(folder, "sheet.todomark");
            System.IO.File.WriteAllText(copy, text);
            bool flip = false;
            this.Time("save, before", () =>
            {
                System.IO.File.WriteAllText(copy + ".tmp", (flip = !flip) ? edited : text);
                System.IO.File.Move(copy + ".tmp", copy, true);
            });
            System.IO.File.WriteAllText(copy, text);
            using TodoFileStore store = new(copy);
            store.Load();
            this.Time("save, safe", () => store.Save((flip = !flip) ? edited : text));
        }
        finally
        {
            TodoBackups.Root = backups;
            Directory.Delete(folder, true);
        }

        this.Time("badges to tags", () => doc.Lines.Select(static l => TodoLabels.ConvertKind(l, TodoLabelKind.Badge, TodoLabelKind.Tag)).Count());        output.WriteLine($"{doc.Lines.Count} lines, {TodoEdits.AllTasks(doc).Count()} tasks, {doc.Sections.Count} sections");
    }

    private void Time(string name, Action action)
    {
        action();
        List<double> runs = [];
        for (int i = 0; i < 5; i++)
        {
            Stopwatch watch = Stopwatch.StartNew();
            action();
            runs.Add(watch.Elapsed.TotalMilliseconds);
        }

        runs.Sort();
        output.WriteLine($"{name,-18} median {runs[2],8:0.0} ms   max {runs[^1],8:0.0} ms");
    }
}
