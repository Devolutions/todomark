namespace Devolutions.Todomark.Tests.Import;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Devolutions.Todomark.Import;

public class TaskPaperImporterTests
{
    // A Sunday, so "tomorrow" is Monday 2026-12-14.
    private static readonly DateTime Now = new(2026, 12, 13, 9, 0, 0);

    private static readonly TaskPaperImporter Importer = new();

    private static TodoImportResult Run(string text) => Importer.Import(text, Now);

    private static TodoTask One(string taskLine)
    {
        TodoImportResult result = Run("- " + taskLine);
        return TodoParser.Parse(result.Text).Tasks.Single();
    }

    private static string Tag(TodoTask task, string name) => task.Tags.Single(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)).Value ?? string.Empty;

    [Fact]
    public void ProjectsBecomeHeadingsAndTheirTasksStayUnderThem()
    {
        TodoImportResult result = Run("Inbox:\n\t- Call the ISP @due(2026-12-15)\nWork:\n\t- Write the report\n");
        TodoDocument doc = TodoParser.Parse(result.Text);

        Assert.Equal(["# Inbox", "[ ] Call the ISP -> 2026-12-15", string.Empty, "# Work", "[ ] Write the report"], result.Lines);
        Assert.Equal(["Inbox", "Work"], doc.Sections.Select(static s => s.Name));
        Assert.Equal("Inbox", doc.Tasks[0].Section!.Name);
        Assert.Equal("2026-12-15", doc.Tasks[0].Due);
        Assert.Equal("Work", doc.Tasks[1].Section!.Name);
        Assert.Contains(result.Notes, static n => n.Feature == "project" && n.Fidelity == TodoImportFidelity.Exact);
    }

    [Fact]
    public void NestedProjectsGetDeeperHeadings()
    {
        TodoImportResult result = Run("A:\n\tB:\n\t\tC:\n\t\t\t- deep task\n\t- sibling after B\n");
        TodoDocument doc = TodoParser.Parse(result.Text);

        Assert.Equal([1, 2, 3], doc.Sections.Select(static s => s.Level));
        Assert.Equal("C", doc.Tasks[0].Section!.Name);
        Assert.Equal(["A", "B", "C"], doc.Sections[2].Path);
        Assert.Contains(result.Notes, static n => n.Feature == "project" && n.Fidelity == TodoImportFidelity.Approximated && n.Source == "sibling after B");
    }

    [Fact]
    public void IndentedTasksBecomeSubtasks()
    {
        TodoImportResult result = Run("- Parent\n\t- Child\n\t\t- Grandchild\n\t- Second child\n");
        TodoTask parent = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal(["Child", "Second child"], parent.Children.Select(static c => c.Title));
        Assert.Equal("Grandchild", parent.Children[0].Children.Single().Title);
        Assert.Contains(result.Notes, static n => n.Feature == "nesting" && n.Fidelity == TodoImportFidelity.Exact);
    }

    [Fact]
    public void DoneWithADateAndTimeClosesTheTask()
    {
        TodoImportResult result = Run("- Collect the assets @done(2026-12-02 14:30)");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal('x', task.Char);
        Assert.True(task.IsClosed);
        Assert.Equal("2026-12-02T14:30", Tag(task, "done"));
        Assert.Equal(new DateTime(2026, 12, 2, 14, 30, 0), TodoArchive.ClosedAt(task));
        Assert.Equal("Collect the assets", task.Title);
        Assert.Contains(result.Notes, static n => n.Feature == "completed-date" && n.Fidelity == TodoImportFidelity.Exact);
    }

    [Fact]
    public void DoneWithoutADateJustCloses()
    {
        TodoTask task = One("Clean the gutters @done");

        Assert.True(task.IsClosed);
        Assert.Empty(task.Tags);
        Assert.Equal("Clean the gutters", task.Title);
    }

    [Fact]
    public void CancelledBecomesDropped()
    {
        TodoImportResult result = Run("- Book the offsite @cancelled(2026-12-08)");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal('~', task.Char);
        Assert.True(task.IsClosed);
        Assert.Equal("2026-12-08", Tag(task, "done"));
        Assert.Contains(result.Notes, static n => n.Feature == "status-cancelled" && n.Fidelity == TodoImportFidelity.Approximated);
    }

    [Fact]
    public void DueAndStartBecomeArrows()
    {
        TodoTask task = One("Draft @start(2026-12-10) @due(2026-12-20)");

        Assert.Equal("2026-12-10", task.Start);
        Assert.Equal("2026-12-20", task.Due);
        Assert.Equal("Draft", task.Title);
    }

    [Fact]
    public void RelativeDatesAreResolvedOnTheImportDayAndFlagged()
    {
        TodoImportResult result = Run("- A @due(tomorrow)\n- B @due(today)\n- C @due(friday)");
        List<TodoTask> tasks = TodoParser.Parse(result.Text).Tasks.ToList();

        Assert.Equal(["2026-12-14", "2026-12-13", "2026-12-18"], tasks.Select(static t => t.Due!));
        Assert.Equal(3, result.Notes.Count(static n => n.Feature == "due" && n.Fidelity == TodoImportFidelity.Approximated));
    }

    [Fact]
    public void ATimeOfDayOnADueDateIsTheAtTag()
    {
        TodoImportResult result = Run("- Reply @due(2026-12-14 17:30)\n- Review @due(monday 9am)");
        List<TodoTask> tasks = TodoParser.Parse(result.Text).Tasks.ToList();

        Assert.Equal("2026-12-14", tasks[0].Due);
        Assert.Equal("17:30", Tag(tasks[0], "at"));
        Assert.Equal("2026-12-14", tasks[1].Due);
        Assert.Equal("09:00", Tag(tasks[1], "at"));
        Assert.Contains(result.Notes, static n => n.Feature == "due-time" && n.Fidelity == TodoImportFidelity.Exact);
    }

    [Theory]
    [InlineData("@due(next friday)", "next friday")]
    [InlineData("@due(someday)", "someday")]
    [InlineData("@due(2026-02-30)", "2026-02-30")]
    public void ADueThatCanNotBeReadIsKeptAsDottedTag(string tag, string value)
    {
        TodoImportResult result = Run("- Task " + tag);
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Null(task.Due);
        Assert.Equal(value, Tag(task, "taskpaper.due"));
        Assert.Contains(result.Notes, static n => n.Feature == "due" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void EmptyDueAndASecondDueAreKept()
    {
        TodoTask empty = One("Tidy up @due()");
        TodoTask twice = One("Plan @due(2026-12-20) @due(2026-12-21)");

        Assert.Null(empty.Due);
        Assert.Contains(empty.Tags, static t => t.Name == "taskpaper.due");
        Assert.Equal("2026-12-20", twice.Due);
        Assert.Equal("2026-12-21", Tag(twice, "taskpaper.due"));
    }

    [Theory]
    [InlineData("@priority(high)", 3)]
    [InlineData("@priority(medium)", 2)]
    [InlineData("@priority(low)", 1)]
    [InlineData("@priority(HIGH)", 3)]
    public void PriorityWordsBecomeBangs(string tag, int level)
    {
        TodoTask task = One("Call mom " + tag);

        Assert.Equal(level, task.Priority);
        Assert.Equal("Call mom", task.Title);
    }

    [Fact]
    public void NumericPrioritiesAreNotGuessed()
    {
        TodoImportResult result = Run("- Write @priority(2)");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal(0, task.Priority);
        Assert.Equal("2", Tag(task, "taskpaper.priority"));
        Assert.Contains(result.Notes, static n => n.Feature == "priority-levels" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void FlagIsKeptAndTodayBecomesTheDayOfImport()
    {
        TodoImportResult result = Run("- Hero @flag\n- Milk @today");
        List<TodoTask> tasks = TodoParser.Parse(result.Text).Tasks.ToList();

        Assert.Contains(tasks[0].Tags, static t => t.Name == "taskpaper.flag");
        Assert.Equal("2026-12-13", Tag(tasks[1], "day"));
        Assert.Contains(result.Notes, static n => n.Feature == "flag" && n.Fidelity == TodoImportFidelity.KeptAsText);
        Assert.Contains(result.Notes, static n => n.Feature == "planned-day" && n.Fidelity == TodoImportFidelity.Approximated);
    }

    [Fact]
    public void TagsKeepTheirPlaceAndValuesWithSpacesAreQuoted()
    {
        TodoImportResult result = Run("- Buy @milk and eggs @waiting(Ana Lopez) @project(Q1)");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal(["[ ] Buy @milk and eggs @waiting=\"Ana Lopez\" @project=Q1"], result.Lines);
        Assert.Equal("Buy and eggs", task.Title);
        Assert.Equal("Ana Lopez", Tag(task, "waiting"));
        Assert.Equal("Q1", Tag(task, "project"));
        Assert.Contains(result.Notes, static n => n.Feature == "tag" && n.Fidelity == TodoImportFidelity.Exact);
        Assert.Contains(result.Notes, static n => n.Feature == "tag-value" && n.Fidelity == TodoImportFidelity.Exact);
    }

    [Fact]
    public void DoubleQuotesInAValueBecomeSingleQuotes()
    {
        TodoImportResult result = Run("- Say @quote(say \"hi\" now)");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal("say 'hi' now", Tag(task, "quote"));
        Assert.Contains(result.Notes, static n => n.Feature == "tag-value" && n.Fidelity == TodoImportFidelity.Approximated);
    }

    [Fact]
    public void TagsWithAReservedTodomarkNameAreRenamed()
    {
        TodoImportResult result = Run("- Weekly @every(week) @who(ana) @estimate(2h)");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal(["taskpaper.every", "taskpaper.who", "taskpaper.estimate"], task.Tags.Select(static t => t.Name!));
        Assert.Empty(task.People);
        Assert.Equal(0, task.Estimate);
        Assert.Equal(3, result.Notes.Count(static n => n.Feature == "tag" && n.Fidelity == TodoImportFidelity.Approximated));
    }

    [Fact]
    public void TaskPaperBehaviourTagsAreKeptAsDottedTags()
    {
        TodoImportResult result = Run("- Fix the tap @parallel @autodone");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal(["taskpaper.parallel", "taskpaper.autodone"], task.Tags.Select(static t => t.Name!));
        Assert.Contains(result.Notes, static n => n.Feature == "parallel" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void NotesUnderATaskBecomeDescriptionLines()
    {
        TodoImportResult result = Run("- Draft the page\n\tNeeds input from Ana.\n\tA second line.\n\t- Hero section\n");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal(["Needs input from Ana.", "A second line."], task.Description.Select(static d => d.Text));
        Assert.Equal("Hero section", task.Children.Single().Title);
        Assert.Empty(task.Notes);
        Assert.Contains(result.Notes, static n => n.Feature == "note" && n.Fidelity == TodoImportFidelity.Exact);
    }

    [Fact]
    public void ANoteThatWouldReadAsStructureBecomesALogLine()
    {
        TodoImportResult result = Run("- Task\n\t> quoted\n\tticket:: ABC-1\n\t[x] looks like a box\n");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal(3, task.Notes.Count);
        Assert.Empty(task.Properties);
        Assert.Empty(task.Children);
        Assert.Equal(3, result.Notes.Count(static n => n.Feature == "note" && n.Fidelity == TodoImportFidelity.Approximated));
    }

    [Fact]
    public void ANoteUnderAProjectBecomesATextLineThatDoesNotTitleTheNextTask()
    {
        TodoImportResult result = Run("Proj:\n\tSome prose here\n\t- the task\n");
        TodoDocument doc = TodoParser.Parse(result.Text);

        Assert.Equal(["# Proj", "Some prose here", string.Empty, "[ ] the task"], result.Lines);
        Assert.Equal(TodoLineKind.Text, doc.LineInfo[1].Kind);
        Assert.Null(doc.Tasks.Single().TitleGroup);
        Assert.Contains(result.Notes, static n => n.Feature == "note" && n.Fidelity == TodoImportFidelity.Approximated);
    }

    [Fact]
    public void ANoteThatLooksLikeAHeadingIsKeptAsText()
    {
        TodoImportResult result = Run("Proj:\n\t# not a heading\n\t- task\n");
        TodoDocument doc = TodoParser.Parse(result.Text);

        Assert.Single(doc.Sections);
        Assert.Single(doc.Tasks);
    }

    [Fact]
    public void SavedSearchesAreKeptAsTextNotTasksOrViews()
    {
        TodoImportResult result = Run("Searches:\n\tToday: @search(@due <= today and (not @done))\n\tFlagged: @search(@flag)\n");
        TodoDocument doc = TodoParser.Parse(result.Text);

        Assert.Empty(doc.Tasks);
        Assert.Empty(doc.Header.Views);
        Assert.Contains("Today: @search(@due <= today and (not @done))", result.Lines);
        Assert.Equal(2, result.Notes.Count(static n => n.Feature == "saved-search" && n.Fidelity == TodoImportFidelity.KeptAsText));
    }

    [Fact]
    public void TagsOnAProjectStayInTheHeadingText()
    {
        TodoImportResult result = Run("Work: @focus\n\t- task\n");

        Assert.Equal("# Work @focus", result.Lines[0]);
        Assert.Contains(result.Notes, static n => n.Feature == "project-tags" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void AProjectInsideATaskBecomesAMarkedSubtask()
    {
        TodoImportResult result = Run("- Task\n\tSub project:\n\t\t- inner\n");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        TodoTask sub = task.Children.Single();
        Assert.Equal("Sub project", sub.Title);
        Assert.Contains(sub.Tags, static t => t.Name == "taskpaper.project");
        Assert.Equal("inner", sub.Children.Single().Title);
    }

    [Fact]
    public void RootTasksBeforeAnyProjectStayAboveTheFirstHeading()
    {
        TodoImportResult result = Run("- First\nWork:\n\t- Second\n");
        TodoDocument doc = TodoParser.Parse(result.Text);

        Assert.Null(doc.Tasks[0].Section);
        Assert.Equal("Work", doc.Tasks[1].Section!.Name);
    }

    [Theory]
    [InlineData("Review PR #1234 and #urgent")]
    [InlineData("Write -> 2026-12-31 report")]
    [InlineData("A task with ^abc12 inside")]
    [InlineData("Order ~2h of work")]
    [InlineData("Wow !! that is loud")]
    public void TextThatLooksLikeATodomarkMarkerStaysText(string text)
    {
        TodoImportResult result = Run("- " + text);
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Empty(task.People);
        Assert.Null(task.Due);
        Assert.Null(task.Id);
        Assert.Equal(0, task.Priority);
        Assert.Equal(0, task.Estimate);
        Assert.Equal(text, task.Title);
        Assert.Contains(result.Notes, static n => n.Feature is "hashtag" or "marker-clash");
    }

    [Fact]
    public void EmailsAndUrlsStayTextAndLinks()
    {
        TodoImportResult result = Run("- Send mail to bob@example.com about https://example.com/q1?x=1 @due(2027-01-05)");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal("https://example.com/q1?x=1", task.Links.Single().Value);
        Assert.Equal("2027-01-05", task.Due);
        Assert.Empty(task.Tags);
        Assert.Equal("Send mail to bob@example.com about", task.Title);
    }

    [Fact]
    public void ALoneLowPriorityAtTheEndStillReads()
    {
        TodoTask task = One("Prepare @priority(low)");

        Assert.Equal(1, task.Priority);
        Assert.Equal("Prepare", task.Title);
    }

    [Fact]
    public void BlankLinesAreIgnoredAndSpacesAreAcceptedAsIndent()
    {
        TodoImportResult result = Run("\uFEFFProj:\r\n\r\n    - one\r\n        - two\r\n");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal("one", task.Title);
        Assert.Equal("two", task.Children.Single().Title);
    }

    [Fact]
    public void LooksLikeRecognisesTaskPaperAndNotTodomarkOrTodoTxt()
    {
        Assert.True(Importer.LooksLike("Inbox:\n\t- Call the ISP @due(2026-12-15)\n\t- Buy milk"));
        Assert.True(Importer.LooksLike("- A\n\t- B"));
        Assert.False(Importer.LooksLike("[ ] A Todomark task\n[x] Another"));
        Assert.False(Importer.LooksLike("# Heading\n- [ ] a markdown task"));
        Assert.False(Importer.LooksLike("(A) Call mom +Family @phone\nx 2026-12-01 Done"));
        Assert.False(Importer.LooksLike(string.Empty));
    }

    [Fact]
    public void ClaimsTheTaskPaperExtension()
    {
        Assert.Equal("taskpaper", Importer.Id);
        Assert.Equal([".taskpaper"], Importer.Extensions);
    }

    [Fact]
    public void SampleFileImportsToTodomarkAndWritesTheReportFiles()
    {
        string folder = FindSampleFolder("taskpaper");
        string text = File.ReadAllText(Path.Combine(folder, "sample.taskpaper"));
        TodoImportResult result = Run(text);
        string[] sourceLines = text.Split('\n').Select(static l => l.Trim()).ToArray();

        File.WriteAllText(Path.Combine(folder, "sample.todomark"), result.Text);
        File.WriteAllText(Path.Combine(folder, "sample.notes.tsv"), ToTsv(result));

        TodoDocument doc = TodoParser.Parse(result.Text);
        Assert.Equal(sourceLines.Count(static l => l.StartsWith("- ", StringComparison.Ordinal)), doc.AllTasks().Count());
        Assert.Equal(["Inbox", "Work @focus", "Website redesign", "Q1 plan", "Home", "Searches", "Reading list @done(2026-12-01)", "Archive"], doc.Sections.Select(static s => s.Name));
        Assert.Empty(doc.Header.Views);

        foreach (TodoImportFidelity fidelity in new[] { TodoImportFidelity.Exact, TodoImportFidelity.Approximated, TodoImportFidelity.KeptAsText })
        {
            Assert.Contains(result.Notes, n => n.Fidelity == fidelity);
        }

        Assert.All(result.Notes, static n => Assert.False(string.IsNullOrWhiteSpace(n.Why)));
    }

    private static string FindSampleFolder(string name)
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "tests", "import", name);
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("tests/import/" + name);
    }

    private static string ToTsv(TodoImportResult result)
    {
        static string Cell(string value) => value.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

        StringBuilder sb = new();
        sb.Append("SourceLine\tFeature\tFidelity\tSource\tResult\tWhy\n");
        foreach (TodoImportNote n in result.Notes)
        {
            sb.Append(n.SourceLine).Append('\t').Append(n.Feature).Append('\t').Append(n.Fidelity).Append('\t').Append(Cell(n.Source)).Append('\t').Append(Cell(n.Result)).Append('\t').Append(Cell(n.Why)).Append('\n');
        }

        return sb.ToString();
    }
}
