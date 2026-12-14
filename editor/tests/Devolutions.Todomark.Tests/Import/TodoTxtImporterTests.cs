namespace Devolutions.Todomark.Tests.Import;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Devolutions.Todomark.Import;

public class TodoTxtImporterTests
{
    private static readonly DateTime Now = new(2026, 12, 13, 9, 0, 0);

    private static readonly TodoTxtImporter Importer = new();

    private static TodoImportResult Run(string text) => Importer.Import(text, Now);

    // Imports one todo.txt line and reads the produced line back with the Todomark parser.
    private static TodoTask One(string line)
    {
        TodoImportResult result = Run(line);
        return TodoParser.Parse(result.Text).Tasks.Single();
    }

    private static string Tag(TodoTask task, string name) => task.Tags.Single(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)).Value ?? string.Empty;

    [Theory]
    [InlineData("(A) Call mom", 3)]
    [InlineData("(B) Call mom", 2)]
    [InlineData("(C) Call mom", 1)]
    [InlineData("(C) 2026-12-01 Call mom", 1)]
    public void PriorityLettersAToCBecomeBangs(string line, int level)
    {
        TodoTask task = One(line);

        Assert.Equal(level, task.Priority);
        Assert.Equal("Call mom", task.Title);
        Assert.Equal(' ', task.Char);
    }

    [Fact]
    public void LowerPrioritiesKeepTheLetterAsADottedTag()
    {
        TodoImportResult result = Run("(D) Read a book");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal(0, task.Priority);
        Assert.Equal("D", Tag(task, "todotxt.priority"));
        TodoImportNote note = Assert.Single(result.Notes, static n => n.Feature == "priority-levels");
        Assert.Equal(TodoImportFidelity.Approximated, note.Fidelity);
    }

    [Fact]
    public void PriorityWithoutASpaceStaysText()
    {
        TodoImportResult result = Run("(A)Call mom");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal(0, task.Priority);
        Assert.Equal("(A)Call mom", task.Title);
        Assert.Contains(result.Notes, static n => n.Feature == "priority" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void CompletionAndCreationDatesAreRead()
    {
        TodoImportResult result = Run("x 2026-12-03 2026-12-01 Back up the NAS");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal('x', task.Char);
        Assert.True(task.IsClosed);
        Assert.Equal("2026-12-03", Tag(task, "done"));
        Assert.Equal("2026-12-01", Tag(task, "created"));
        Assert.Equal("Back up the NAS", task.Title);
        Assert.Contains(result.Notes, static n => n.Feature == "completed-date" && n.Fidelity == TodoImportFidelity.Exact);
        Assert.Contains(result.Notes, static n => n.Feature == "created-date" && n.Fidelity == TodoImportFidelity.Exact);
    }

    [Fact]
    public void ASingleDateAfterTheXIsTheCompletionDateAndIsFlagged()
    {
        TodoImportResult result = Run("x 2026-12-04 Reply to Marc");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal("2026-12-04", Tag(task, "done"));
        Assert.DoesNotContain(task.Tags, static t => t.Name == "todotxt.created");
        Assert.Contains(result.Notes, static n => n.Feature == "completed-date" && n.Fidelity == TodoImportFidelity.Approximated);
    }

    [Fact]
    public void CreationDateOnAnOpenTaskIsTheCreatedTag()
    {
        TodoTask task = One("2026-12-10 Review the PR");

        Assert.Equal(' ', task.Char);
        Assert.Equal("2026-12-10", Tag(task, "created"));
        Assert.Equal("Review the PR", task.Title);
    }

    [Fact]
    public void ProjectBecomesCategoryAndContextBecomesTag()
    {
        TodoTask task = One("Call mom +Family @phone @evening");

        Assert.Equal("Family", task.Category);
        Assert.Equal(["phone", "evening"], task.NonTwinTags.Select(static t => t.Name!));
        Assert.Equal("Call mom", task.Title);
    }

    [Fact]
    public void TokensAreConvertedWhereTheyStand()
    {
        TodoImportResult result = Run("Call @phone mom +Family tonight");

        Assert.Equal(["[ ] Call @phone mom @@Family tonight"], result.Lines);
    }

    [Fact]
    public void ExtraProjectsAreKeptAsDottedTagsAndDuplicatesCollapse()
    {
        TodoImportResult result = Run("Ship it +Home +Errands +home");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal("Home", task.Category);
        Assert.Equal("Errands", Tag(task, "todotxt.project"));
        Assert.Equal(2, result.Notes.Count(static n => n.Feature == "project" && n.Fidelity != TodoImportFidelity.Exact));
    }

    [Fact]
    public void ALineThatIsOnlyAProjectBecomesATaskWithNoTitle()
    {
        TodoImportResult result = Run("+Garden");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal("Garden", task.Category);
        Assert.Equal(string.Empty, task.Title);
        Assert.Contains(result.Notes, static n => n.Feature == "empty-title");
    }

    [Fact]
    public void DueAndThresholdBecomeArrows()
    {
        TodoTask task = One("Pay rent due:2027-01-01 t:2026-12-20");

        Assert.Equal("2027-01-01", task.Due);
        Assert.Equal("2026-12-20", task.Start);
        Assert.Equal("Pay rent", task.Title);
    }

    [Fact]
    public void DueWithATimeKeepsTheTimeAsDottedTag()
    {
        TodoImportResult result = Run("Dinner due:2026-12-24T19:30");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal("2026-12-24", task.Due);
        Assert.Equal("19:30", Tag(task, "todotxt.due-time"));
        Assert.Contains(result.Notes, static n => n.Feature == "due-time" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Theory]
    [InlineData("due:friday")]
    [InlineData("due:2026-13-45")]
    public void ADueThatIsNotADateIsKeptAsDottedTag(string token)
    {
        TodoImportResult result = Run("Order a keyboard " + token);
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Null(task.Due);
        Assert.Equal(token[4..], Tag(task, "todotxt.due"));
        Assert.Contains(result.Notes, static n => n.Feature == "due" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void ASecondDueIsKeptAsDottedTag()
    {
        TodoTask task = One("Fix the printer due:2026-12-18 due:2026-12-19");

        Assert.Equal("2026-12-18", task.Due);
        Assert.Equal("2026-12-19", Tag(task, "todotxt.due"));
    }

    [Theory]
    [InlineData("rec:1w", "after:1week", TodoImportFidelity.Exact)]
    [InlineData("rec:2d", "after:2days", TodoImportFidelity.Exact)]
    [InlineData("rec:+1w", "week", TodoImportFidelity.Approximated)]
    [InlineData("rec:+3m", "3months", TodoImportFidelity.Approximated)]
    [InlineData("rec:+1y", "year", TodoImportFidelity.Approximated)]
    [InlineData("rec:+1b", "weekday", TodoImportFidelity.Approximated)]
    public void RecurrenceBecomesEvery(string token, string rule, TodoImportFidelity fidelity)
    {
        TodoImportResult result = Run("Water the plants due:2026-12-14 " + token);
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal(rule, Tag(task, "every"));
        Assert.NotNull(TodoPlanning.ParseRule(rule));
        Assert.Equal("2026-12-14", task.Due);
        Assert.Equal(fidelity, result.Notes.Single(static n => n.Feature.StartsWith("recurrence", StringComparison.Ordinal)).Fidelity);
    }

    [Theory]
    [InlineData("rec:3b")]
    [InlineData("rec:+2b")]
    [InlineData("rec:weekly")]
    public void RecurrenceWithoutAnEquivalentIsKept(string token)
    {
        TodoTask task = One("Check the mail " + token);

        Assert.DoesNotContain(task.Tags, static t => t.Name == "every");
        Assert.Equal(token[4..], Tag(task, "todotxt.rec"));
    }

    [Fact]
    public void AClosedCopyOfARecurringTaskIsFlagged()
    {
        TodoImportResult result = Run("x 2026-12-01 Water the plants rec:+1w");

        Assert.Contains(result.Notes, static n => n.Feature == "recurrence-history");
    }

    [Fact]
    public void HiddenIsKeptAsDottedTag()
    {
        TodoImportResult result = Run("Draft the plan h:1");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal("1", Tag(task, "todotxt.h"));
        Assert.Contains(result.Notes, static n => n.Feature == "hidden" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void IdsAndDependenciesBecomeCaretAndDoubleArrow()
    {
        TodoImportResult result = Run("Back up id:backup\nRenew the cert dep:backup");
        List<TodoTask> tasks = TodoParser.Parse(result.Text).Tasks.ToList();

        Assert.Equal("backup", tasks[0].Id);
        Assert.Equal(["backup"], tasks[1].After);
        Assert.Contains(result.Notes, static n => n.Feature == "dependency" && n.Fidelity == TodoImportFidelity.Exact);
    }

    [Fact]
    public void IdsThatDoNotFitAreRewrittenOnBothSides()
    {
        TodoImportResult result = Run("Task A id:1\nTask B dep:1 id:2\nTask C dep:2,1 id:t1");
        List<TodoTask> tasks = TodoParser.Parse(result.Text).Tasks.ToList();

        Assert.Equal("t1", tasks[2].Id);
        Assert.NotEqual(tasks[0].Id, tasks[2].Id);
        Assert.Equal([tasks[0].Id!], tasks[1].After);
        Assert.Equal([tasks[1].Id!, tasks[0].Id!], tasks[2].After);
        Assert.Contains(result.Notes, static n => n.Feature == "id" && n.Fidelity == TodoImportFidelity.Approximated);
    }

    [Fact]
    public void PriKeyOnAClosedTaskBecomesThePriority()
    {
        TodoTask task = One("x 2026-12-06 Fix the login bug pri:A");

        Assert.Equal(3, task.Priority);
        Assert.True(task.IsClosed);
    }

    [Fact]
    public void PriorityAfterTheXIsRead()
    {
        TodoTask task = One("x (B) 2026-12-02 Old item");

        Assert.Equal(2, task.Priority);
        Assert.Equal("Old item", task.Title);
    }

    [Fact]
    public void PriKeyDoesNotOverrideThePrefix()
    {
        TodoTask task = One("(A) Fix it pri:B");

        Assert.Equal(3, task.Priority);
        Assert.Equal("B", Tag(task, "todotxt.pri"));
    }

    [Fact]
    public void OtherKeyValuePairsAreKeptAsDottedTags()
    {
        TodoTask task = One("Call the dentist est:15m ctx:phone");

        Assert.Equal("15m", Tag(task, "todotxt.est"));
        Assert.Equal("phone", Tag(task, "todotxt.ctx"));
        Assert.Equal(0, task.Estimate);
        Assert.Equal("Call the dentist", task.Title);
    }

    [Fact]
    public void ClockTimesAndPlainColonsStayText()
    {
        TodoImportResult result = Run("Meet at 10:30 about 12:00pm");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal("Meet at 10:30 about 12:00pm", task.Title);
        Assert.Empty(task.Tags);
    }

    [Fact]
    public void UrlsAndMailtoStayLinks()
    {
        TodoImportResult result = Run("Read https://example.com/post?id=1&x=2 and mailto:ann@example.com");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal(["https://example.com/post?id=1&x=2", "mailto:ann@example.com"], task.Links.Select(static l => l.Value!));
        Assert.Empty(task.Tags);
        Assert.Contains(result.Notes, static n => n.Feature == "link" && n.Fidelity == TodoImportFidelity.Exact);
    }

    [Fact]
    public void HashtagsStayTextInsteadOfBecomingPeople()
    {
        TodoImportResult result = Run("Review PR #1234 and #urgent stuff");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Empty(task.People);
        Assert.Equal("Review PR #1234 and #urgent stuff", task.Title);
        Assert.Contains(result.Notes, static n => n.Feature == "hashtag" && n.Fidelity == TodoImportFidelity.Approximated);
    }

    [Theory]
    [InlineData("Write -> 2026-12-31 report")]
    [InlineData("Plan <- 2026-12-31 report")]
    [InlineData("A task with ^abc12 inside")]
    [InlineData("Order ~2h of work")]
    [InlineData("Deploy << ^zzz first")]
    [InlineData("Link [[a link]] here")]
    [InlineData("Wow !! that is loud")]
    public void TextThatLooksLikeATodomarkMarkerStaysText(string line)
    {
        TodoImportResult result = Run(line);
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Null(task.Due);
        Assert.Null(task.Start);
        Assert.Null(task.Id);
        Assert.Equal(0, task.Priority);
        Assert.Equal(0, task.Estimate);
        Assert.Empty(task.After);
        Assert.Equal(line, task.Title);
        Assert.Contains(result.Notes, static n => n.Feature == "marker-clash");
    }

    [Fact]
    public void ATrailingBangStaysPunctuationAndALoneBangPriorityStillReads()
    {
        TodoTask punctuation = One("Attention !");
        TodoTask important = One("Pay it pri:C");

        Assert.Equal(0, punctuation.Priority);
        Assert.Equal("Attention !", punctuation.Title);
        Assert.Equal(1, important.Priority);
    }

    [Fact]
    public void ContextWithAReservedNameIsAnOrdinaryTagExceptSpent()
    {
        TodoImportResult result = Run("Do it @every @day @spent");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Equal(["every", "day", "todotxt.spent"], task.Tags.Select(static t => t.Name!));
        Assert.Equal(1, result.Notes.Count(static n => n.Feature == "context" && n.Fidelity == TodoImportFidelity.Approximated));
    }

    [Fact]
    public void NamesTodomarkCanNotHoldStayText()
    {
        TodoImportResult result = Run("Plan +C++ @home/office and +Work.");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();

        Assert.Null(task.Category);
        Assert.Empty(task.Tags);
        Assert.Equal("Plan +C++ @home/office and +Work.", task.Title);
        Assert.Equal(3, result.Notes.Count(static n => n.Fidelity == TodoImportFidelity.KeptAsText));
    }

    [Fact]
    public void ExactNotesAppearOncePerFeatureAndOtherNotesPerOccurrence()
    {
        TodoImportResult result = Run("(A) One +P @c due:2026-12-15\n(A) Two +P @c due:2026-12-16\n(D) Three\n(E) Four");

        Assert.Equal(1, result.Notes.Count(static n => n.Feature == "due" && n.Fidelity == TodoImportFidelity.Exact));
        Assert.Equal(1, result.Notes.Count(static n => n.Feature == "priority" && n.Fidelity == TodoImportFidelity.Exact));
        Assert.Equal(2, result.Notes.Count(static n => n.Feature == "priority-levels"));
        Assert.All(result.Notes, static n => Assert.True(n.SourceLine >= 1));
        Assert.Equal(3, result.Notes.Single(static n => n.Feature == "priority-levels" && n.Source == "(D)").SourceLine);
    }

    [Fact]
    public void BlankLinesAreSkippedAndBomAndCrlfAreAccepted()
    {
        TodoImportResult result = Run("﻿(A) First\r\n\r\n   \r\nx Second\r\n");

        Assert.Equal(["[ ] First !!!", "[x] Second"], result.Lines);
        Assert.EndsWith("\n", result.Text);
    }

    [Fact]
    public void UppercaseXIsText()
    {
        TodoTask task = One("X marks the spot");

        Assert.Equal(' ', task.Char);
        Assert.Equal("X marks the spot", task.Title);
    }

    [Fact]
    public void LooksLikeRecognisesTodoTxtAndNotTodomarkOrTaskPaper()
    {
        Assert.True(Importer.LooksLike("(A) Call mom +Family @phone\nx 2026-12-01 2026-11-30 Done thing\nBuy milk due:2026-12-20"));
        Assert.False(Importer.LooksLike("[ ] A Todomark task @tag\n[x] Another"));
        Assert.False(Importer.LooksLike("Inbox:\n\t- A TaskPaper task @due(2026-12-20)"));
        Assert.False(Importer.LooksLike("# Notes\nJust some prose without markers.\nMore prose."));
        Assert.False(Importer.LooksLike(string.Empty));
    }

    [Fact]
    public void ClaimsTheTodoTxtNames()
    {
        Assert.Equal("todotxt", Importer.Id);
        Assert.Contains("todo.txt", Importer.Extensions);
        Assert.Contains("done.txt", Importer.Extensions);
    }

    [Fact]
    public void SampleFileImportsToTodomarkAndWritesTheReportFiles()
    {
        string folder = FindSampleFolder("todotxt");
        string text = File.ReadAllText(Path.Combine(folder, "sample.todo.txt"));
        TodoImportResult result = Run(text);
        string[] sourceLines = text.Split('\n').Where(static l => l.Trim().Length > 0).ToArray();

        File.WriteAllText(Path.Combine(folder, "sample.todomark"), result.Text);
        File.WriteAllText(Path.Combine(folder, "sample.notes.tsv"), ToTsv(result));

        TodoDocument doc = TodoParser.Parse(result.Text);
        Assert.Equal(sourceLines.Length, result.Lines.Count);
        Assert.Equal(sourceLines.Length, doc.Tasks.Count);
        Assert.Equal(sourceLines.Count(static l => l.StartsWith("x ", StringComparison.Ordinal)), doc.Tasks.Count(static t => t.IsClosed));

        // Nothing is silently lost: the sample exercises every kind of note.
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
