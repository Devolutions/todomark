namespace Devolutions.Todomark.Tests;

using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Xunit;

// A sheet the size of a real one (RDMW.todomark: ~6,300 done tasks, many links and URLs) froze the window while scrolling.
public sealed class TodoBigSheetTests(ITestOutputHelper output)
{
    private const int MinimumLines = 6000;

    [Fact]
    public void ASixThousandLineSheetWithLinksParsesWholeAndQuickly()
    {
        BigSheet sheet = BigSheet.Build(MinimumLines);
        string text = string.Join("\n", sheet.Lines);

        // The first parse pays for JIT and regex warm-up; the bound is on a second one, as when a sheet reopens.
        TodoParser.Parse(text);
        Stopwatch watch = Stopwatch.StartNew();
        TodoDocument doc = TodoParser.Parse(text);
        double parseMs = watch.Elapsed.TotalMilliseconds;

        // What the editor does while scrolling to the end: markers for every line it draws, a row title for every task.
        watch.Restart();
        int markers = doc.Lines.Sum(static l => TodoParser.ParseMarkers(l).Count);
        int titles = doc.AllTasks().Select(TaskRowText.Title).Count();
        double walkMs = watch.Elapsed.TotalMilliseconds;
        output.WriteLine($"{doc.Lines.Count} lines, {titles} tasks, {markers} markers: parse {parseMs:0.0} ms, walk {walkMs:0.0} ms");

        Assert.True(doc.Lines.Count >= MinimumLines);
        Assert.Equal(sheet.Lines.Count, doc.Lines.Count);
        Assert.Equal(sheet.Headings, doc.Sections.Count);

        List<TodoTask> tasks = doc.AllTasks().ToList();
        Assert.Equal(sheet.Tasks, tasks.Count);
        Assert.Equal(sheet.Closed, tasks.Count(static t => t.IsClosed));
        Assert.Equal(sheet.Subtasks, tasks.Count(static t => t.Parent != null));
        Assert.Equal(sheet.Notes, tasks.Sum(static t => t.Notes.Count));
        Assert.Equal(sheet.Properties, tasks.Sum(static t => t.Properties.Count));
        Assert.Equal(sheet.Badges, tasks.Count(static t => t.Text.StartsWith('{')));
        Assert.Equal(sheet.Urls, tasks.Sum(static t => t.Markers.Count(static m => m.Type == TodoMarkerType.Link)));
        Assert.Equal(sheet.Tasks, tasks.Count(static t => t.Due != null && t.Category != null && t.People.Count > 0 && t.Id != null));

        // Every same-sheet link lands on a task, and every heading link names a heading the sheet has.
        List<TodoMarker> links = tasks.SelectMany(static t => t.Markers).Where(static m => m.Type == TodoMarkerType.SheetLink).ToList();
        Assert.Equal(sheet.SheetLinks, links.Count);
        foreach (TodoMarker link in links)
        {
            TodoSheetLink target = TodoLinks.Parse(link.Value!);
            if (target.File == null)
            {
                int line = TodoLinks.FindLine(doc, target);
                Assert.True(line >= 0, link.Raw);
                Assert.Equal(TodoLineKind.Task, doc.LineInfo[line].Kind);
            }
            else
            {
                Assert.Contains(doc.Sections, h => h.Name == target.Heading);
            }
        }

        // Jumping to the end: the last lines are the Done section's last task and its children.
        TodoTask last = tasks[^1];
        Assert.True(last.IsClosed);
        Assert.Equal("Done", (last.Parent ?? last).Section?.Name);
        Assert.Equal(doc.Lines.Count, last.Parent?.End ?? last.End);

        Assert.True(parseMs < 2000, $"parse took {parseMs:0} ms");
        Assert.True(walkMs < 2000, $"walk took {walkMs:0} ms");
    }

    private sealed class BigSheet
    {
        private static readonly string[] BadgeNames = ["Forum", "Release notes", "RDM", "Hub"];

        public List<string> Lines { get; } = [];

        public int Headings { get; private set; }

        public int Tasks { get; private set; }

        public int Closed { get; private set; }

        public int Subtasks { get; private set; }

        public int Notes { get; private set; }

        public int Properties { get; private set; }

        public int Badges { get; private set; }

        public int Urls { get; private set; }

        public int SheetLinks { get; private set; }

        public static BigSheet Build(int minimumLines)
        {
            BigSheet sheet = new();
            int n = 0;
            for (int area = 0; area < 20; area++)
            {
                sheet.Heading($"## Area {area} ^area{area}");
                for (int i = 0; i < 25; i++, n++)
                {
                    sheet.Task(n, n % 6 == 0 ? '-' : ' ', area);
                }

                sheet.Lines.Add(string.Empty);
            }

            int openTasks = n;
            sheet.Heading("# Done");
            while (sheet.Lines.Count < minimumLines)
            {
                sheet.Task(n, n % 9 == 0 ? '~' : 'x', n % openTasks % 20);
                n++;
            }

            return sheet;
        }

        private void Heading(string line)
        {
            this.Lines.Add(line);
            this.Headings++;
        }

        // Every task has a category, a tag, a person, a due date, an id, a heading link and a URL; some add a badge, a link to another task and a subtask.
        private void Task(int n, char box, int area)
        {
            string badge = string.Empty;
            if (n % 3 == 0)
            {
                badge = "{" + BadgeNames[n % BadgeNames.Length] + "} ";
                this.Badges++;
            }

            string taskLink = string.Empty;
            if (n > 0 && n % 2 == 0)
            {
                taskLink = $" after [[#^t{n / 2}]]";
                this.SheetLinks++;
            }

            string due = $"2027-{1 + (n % 12):00}-{1 + (n % 28):00}";
            this.Lines.Add($"[{box}] {badge}Task {n} for RDMW-{1000 + n} @tag{n % 7} @@cat{n % 5} #person{n % 4} -> {due} see [[other#Area {area}]]{taskLink} https://example.com/item/{n} ^t{n}");
            this.Tasks++;
            this.SheetLinks++;
            this.Urls++;
            if (box is 'x' or '~')
            {
                this.Closed++;
            }

            this.Lines.Add($"    ticket:: RDMW-{1000 + n}");
            this.Properties++;
            this.Lines.Add($"    > 2026-12-{1 + (n % 28):00} me: looked at https://example.com/log/{n}");
            this.Notes++;

            if (n % 4 == 1)
            {
                this.Lines.Add($"    [{box}] Subtask of {n} #person{(n + 1) % 4} -> {due} @@cat{n % 5} https://example.com/sub/{n} ^s{n}");
                this.Tasks++;
                this.Subtasks++;
                this.Urls++;
                if (box is 'x' or '~')
                {
                    this.Closed++;
                }
            }
        }
    }
}
