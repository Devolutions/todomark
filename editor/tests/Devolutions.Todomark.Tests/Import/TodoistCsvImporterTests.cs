namespace Devolutions.Todomark.Tests.Import;

using System;
using System.Collections.Generic;
using System.Linq;
using Devolutions.Todomark.Import;

public class TodoistCsvImporterTests
{
    private const string Header = "TYPE,CONTENT,DESCRIPTION,PRIORITY,INDENT,AUTHOR,RESPONSIBLE,DATE,DATE_LANG,TIMEZONE,DURATION,DURATION_UNIT\n";

    private static readonly TodoistCsvImporter Importer = new();

    private static TodoImportResult Run(string rows) => Importer.Import(Header + rows, PlanningImportSamples.Now);

    private static TodoDocument Read(string rows) => TodoParser.Parse(Run(rows).Text);

    private static TodoTask One(string rows) => Read(rows).AllTasks().First();

    private static List<string> TagNames(TodoTask task) => task.NonTwinTags.Select(static t => t.Name!).ToList();

    [Fact]
    public void TheSampleImportsAndMatchesTheCheckedInOutput()
    {
        TodoImportResult result = PlanningImportSamples.Run(Importer, "todoist-csv", "sample.csv");
        PlanningImportSamples.AssertNoteRules(result);
        TodoDocument doc = TodoParser.Parse(result.Text);
        Assert.Equal(["Admin", "Routines", "Reading and ideas"], doc.Sections.Select(static s => s.Name).ToArray());
        TodoTask bill = PlanningImportSamples.Single(doc, "Pay the electricity bill");
        Assert.Equal(3, bill.Priority);
        Assert.Equal("Admin", bill.Section!.Name);
        Assert.Equal(["finance", "home"], bill.Tags.Select(static t => t.Name!).ToArray());
    }

    [Fact]
    public void TheImporterIdentifiesItself()
    {
        Assert.Equal("todoist-csv", Importer.Id);
        Assert.Contains(".csv", Importer.Extensions);
        Assert.True(Importer.LooksLike("﻿TYPE,CONTENT,DESCRIPTION\ntask,a,\n"));
        Assert.False(Importer.LooksLike("name,age\nbob,3\n"));
    }

    [Fact]
    public void TheCsvReaderHandlesQuotesCommasAndNewlines()
    {
        List<(int Line, List<string> Fields)> records = TodoistCsvImporter.ReadCsv("a,\"b,1\",\"say \"\"hi\"\"\"\r\n\"line1\nline2\",,x\r\n\r\nlast,field");
        Assert.Equal(3, records.Count);
        Assert.Equal(["a", "b,1", "say \"hi\""], records[0].Fields.ToArray());
        Assert.Equal(["line1\nline2", string.Empty, "x"], records[1].Fields.ToArray());
        Assert.Equal(2, records[1].Line);
        Assert.Equal(5, records[2].Line);
        Assert.Equal(["last", "field"], records[2].Fields.ToArray());
    }

    [Fact]
    public void TheCsvReaderToleratesABomAndAMissingFinalNewline()
    {
        List<(int Line, List<string> Fields)> records = TodoistCsvImporter.ReadCsv("﻿x,y");
        Assert.Equal(["x", "y"], records.Single().Fields.ToArray());
    }

    [Fact]
    public void AnUnclosedQuoteTakesTheRestOfTheFile()
    {
        List<(int Line, List<string> Fields)> records = TodoistCsvImporter.ReadCsv("a,\"never closed\nstill\n");
        Assert.Single(records);
        Assert.Equal("never closed\nstill\n", records[0].Fields[1]);
    }

    [Theory]
    [InlineData("4", 3)]
    [InlineData("3", 2)]
    [InlineData("2", 1)]
    [InlineData("1", 0)]
    [InlineData("", 0)]
    public void PriorityFourIsTheHighest(string priority, int bangs)
    {
        TodoTask task = One("task,Task,," + priority + ",1,,,,,,,\n");
        Assert.Equal(bangs, task.Priority);
        Assert.Equal("Task", task.Title);
    }

    [Fact]
    public void SectionsBecomeHeadingsAndTheMetaRowIsLost()
    {
        TodoImportResult result = Run("meta,view_style=list,,,,,,,,,,\nsection,Admin,,,,,,,,,,\ntask,a,,1,1,,,,,,,\nsection,Later,,,,,,,,,,\ntask,b,,1,1,,,,,,,\n");
        TodoDocument doc = TodoParser.Parse(result.Text);
        Assert.Equal("Admin", PlanningImportSamples.Single(doc, "a").Section!.Name);
        Assert.Equal("Later", PlanningImportSamples.Single(doc, "b").Section!.Name);
        Assert.Contains(result.Notes, static n => n.Feature == "project-view" && n.Fidelity == TodoImportFidelity.Lost);
        Assert.Contains(result.Notes, static n => n.Feature == "project" && n.Fidelity == TodoImportFidelity.Lost);
    }

    [Fact]
    public void IndentBecomesNesting()
    {
        TodoDocument doc = Read("task,a,,1,1,,,,,,,\ntask,b,,1,2,,,,,,,\ntask,c,,1,3,,,,,,,\ntask,d,,1,2,,,,,,,\ntask,e,,1,1,,,,,,,\n");
        Assert.Equal(2, doc.Tasks.Count);
        Assert.Equal(["b", "d"], doc.Tasks[0].Children.Select(static t => t.Title).ToArray());
        Assert.Equal("c", doc.Tasks[0].Children[0].Children.Single().Title);
    }

    [Fact]
    public void ASectionResetsTheNesting()
    {
        TodoDocument doc = Read("task,a,,1,1,,,,,,,\nsection,S,,,,,,,,,,\ntask,b,,1,2,,,,,,,\n");
        Assert.Equal(2, doc.Tasks.Count);
    }

    [Fact]
    public void LabelsBecomeTagsAndMoveToTheEnd()
    {
        TodoTask task = One("task,@errands Buy milk @home,,1,1,,,,,,,\n");
        Assert.Equal(["errands", "home"], task.Tags.Select(static t => t.Name!).ToArray());
        Assert.Equal("Buy milk", task.Title);
    }

    [Theory]
    [InlineData("@every", "every")]
    [InlineData("@done", "done")]
    [InlineData("@due", "due")]
    [InlineData("@day", "day")]
    [InlineData("@priority", "priority")]
    [InlineData("@spent", "todoist.spent")]
    public void ALabelWithAReservedNameIsAnOrdinaryTagExceptSpent(string label, string expected)
    {
        TodoTask task = One("task,Task " + label + ",,1,1,,,,,,,\n");
        Assert.Equal([expected], TagNames(task));
        Assert.Null(task.Due);
    }

    [Fact]
    public void ALabelInsideBackticksIsNotALabel()
    {
        TodoTask task = One("task,Learn `@Inject` use,,1,1,,,,,,,\n");
        Assert.Empty(task.Tags);
        Assert.Equal("Learn @Inject use", task.Title);
    }

    [Fact]
    public void WordsThatTodomarkWouldReadAsMarkersAreQuoted()
    {
        TodoImportResult result = Run("task,Fix #123 and #bug and a !! thing ~2h ^abc,,1,1,,,,,,,\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Empty(task.People);
        Assert.Equal(0, task.Priority);
        Assert.Equal(0, task.Estimate);
        Assert.Null(task.Id);
        Assert.Equal("Fix #123 and #bug and a !! thing ~2h ^abc", task.Title);
    }

    [Fact]
    public void MarkdownLinksBecomeTextAndAddress()
    {
        TodoImportResult result = Run("task,Read [Clean Code](https://example.com/cc) now,,1,1,,,,,,,\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Equal(["https://example.com/cc"], task.Links.Select(static l => l.Value!).ToArray());
        Assert.Equal("Read Clean Code now", task.Title);
        Assert.Contains(result.Notes, static n => n.Feature == "link" && n.Fidelity == TodoImportFidelity.Approximated);
    }

    [Fact]
    public void MarkdownEmphasisStaysAndIsNoted()
    {
        TodoImportResult result = Run("task,Do the **big** thing,,1,1,,,,,,,\n");
        Assert.Equal("Do the **big** thing", TodoParser.Parse(result.Text).AllTasks().Single().Title);
        Assert.Contains(result.Notes, static n => n.Feature == "markdown-in-text" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void ANonTaskItemIsKeptAsText()
    {
        TodoImportResult result = Run("task,* Just a remark,,1,1,,,,,,,\ntask,real,,1,1,,,,,,,\n");
        Assert.Equal(["Just a remark"], result.Lines.Take(1).ToArray());
        Assert.Single(TodoParser.Parse(result.Text).AllTasks());
        Assert.Contains(result.Notes, static n => n.Feature == "non-task-item");
    }

    [Fact]
    public void ADescriptionBecomesDescriptionLinesAndStructureLookalikesAreQuoted()
    {
        TodoImportResult result = Run("task,a,\"line one\n\n> quote\n[ ] box\nkey:: v\",1,1,,,,,,,\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Equal(4, task.Description.Count);
        Assert.Empty(task.Notes);
        Assert.Empty(task.Children);
        Assert.Empty(task.Properties);
        Assert.Contains(result.Notes, static n => n.Feature == "description-blank-lines");
    }

    [Fact]
    public void ARowCanContainACommaAndAnEmbeddedQuote()
    {
        TodoTask task = One("task,\"Call, then \"\"ask\"\" nicely\",,1,1,,,,,,,\n");
        Assert.Equal("Call, then \"ask\" nicely", task.Title);
    }

    [Fact]
    public void AnAssigneeBecomesAPersonAndTheRawNameIsKept()
    {
        TodoImportResult result = Run("task,a,,1,1,Me (1),Ana Lopez (67890),,,,,\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Equal(["ana-lopez"], task.People.Select(static p => p.Name!).ToArray());
        Assert.Equal("Ana Lopez (67890)", task.Properties.Single(static p => p.Name == "todoist.responsible").Value);
        Assert.Equal("Me (1)", task.Properties.Single(static p => p.Name == "todoist.author").Value);
        Assert.Contains(result.Notes, static n => n.Feature == "assignee" && n.Fidelity == TodoImportFidelity.Approximated);
        Assert.Contains(result.Notes, static n => n.Feature == "author" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Theory]
    [InlineData("30,minute", "~30m", 30)]
    [InlineData("2,hour", "~2h", 120)]
    [InlineData("90,minute", "~90m", 90)]
    [InlineData("1,day", "~1d", 480)]
    public void DurationBecomesAnEstimate(string duration, string token, int minutes)
    {
        TodoTask task = One("task,a,,1,1,,,,,," + duration + "\n");
        Assert.Contains(token, task.Markers.Select(static m => m.Raw));
        Assert.Equal(minutes, task.Estimate);
    }

    [Theory]
    [InlineData("2027-01-15", "2027-01-15")]
    [InlineData("2027/01/15", "2027-01-15")]
    [InlineData("Jan 15 2027", "2027-01-15")]
    [InlineData("15 Jan 2027", "2027-01-15")]
    [InlineData("January 15, 2027", "2027-01-15")]
    [InlineData("Dec 20", "2026-12-20")]
    [InlineData("Jan 5", "2027-01-05")]
    [InlineData("tomorrow", "2026-12-15")]
    [InlineData("today", "2026-12-14")]
    [InlineData("monday", "2026-12-14")]
    [InlineData("next monday", "2026-12-21")]
    [InlineData("friday", "2026-12-18")]
    [InlineData("Fri 18 Dec", "2026-12-18")]
    [InlineData("in 2 weeks", "2026-12-28")]
    [InlineData("next week", "2026-12-21")]
    public void ADateBecomesADueDate(string date, string expected)
    {
        TodoTask task = One("task,a,,1,1,,,\"" + date + "\",en,,,\n");
        Assert.Equal(expected, task.Due);
        Assert.Equal("a", task.Title);
    }

    [Fact]
    public void ATimeIsTheAtTagAndTheDateStays()
    {
        TodoImportResult result = Run("task,a,,1,1,,,tomorrow at 9am,en,Europe/Paris,,\ntask,b,,1,1,,,2027-02-14T19:30:00,en,Europe/Paris,,\ntask,c,,1,1,,,Dec 20 5:15 pm,en,UTC,,\n");
        TodoDocument doc = TodoParser.Parse(result.Text);
        TodoTask a = PlanningImportSamples.Single(doc, "a");
        Assert.Equal("2026-12-15", a.Due);
        Assert.Equal("09:00", TodoPlanning.Tag(a, "at"));
        Assert.Contains(a.NonTwinTags, static t => t.Name == "todoist.timezone" && t.Value == "Europe/Paris");
        TodoTask b = PlanningImportSamples.Single(doc, "b");
        Assert.Equal("2027-02-14", b.Due);
        Assert.Equal("19:30", TodoPlanning.Tag(b, "at"));
        TodoTask c = PlanningImportSamples.Single(doc, "c");
        Assert.Equal("17:15", TodoPlanning.Tag(c, "at"));
        Assert.Contains(result.Notes, static n => n.Feature == "due-time" && n.Fidelity == TodoImportFidelity.Exact);
    }

    [Fact]
    public void ATimeZoneWithNoTimeOfDayIsNotedAsLost()
    {
        TodoImportResult result = Run("task,a,,1,1,,,2027-01-15,en,Europe/Paris,,\n");
        Assert.Contains(result.Notes, static n => n.Feature == "timezone" && n.Fidelity == TodoImportFidelity.Lost);
        Assert.DoesNotContain(TodoParser.Parse(result.Text).AllTasks().Single().NonTwinTags, static t => t.Name == "todoist.timezone");
    }

    [Theory]
    [InlineData("every day", "day", "2026-12-14")]
    [InlineData("every week", "week", "2026-12-14")]
    [InlineData("every month", "month", "2026-12-14")]
    [InlineData("every year", "year", "2026-12-14")]
    [InlineData("every 3 days", "3days", "2026-12-14")]
    [InlineData("every other week", "2weeks", "2026-12-14")]
    [InlineData("every mon", "monday", "2026-12-14")]
    [InlineData("every friday", "friday", "2026-12-18")]
    [InlineData("every mon, wed, fri", "monday,wednesday,friday", "2026-12-14")]
    [InlineData("every tue and thu", "tuesday,thursday", "2026-12-15")]
    [InlineData("every weekday", "weekday", "2026-12-14")]
    [InlineData("every workday", "weekday", "2026-12-14")]
    [InlineData("every weekend", "saturday,sunday", "2026-12-19")]
    [InlineData("every! 3 days", "after:3days", "2026-12-14")]
    [InlineData("every! week", "after:1week", "2026-12-14")]
    [InlineData("every other friday", "2weeks", "2026-12-18")]
    [InlineData("every 2 weeks on monday", "2weeks", "2026-12-14")]
    [InlineData("every 15th", "month:15", "2026-12-15")]
    [InlineData("every month on the 3rd", "month:3", "2027-01-03")]
    [InlineData("every 31st", "month:31", "2026-12-31")]
    [InlineData("every 3rd friday", "3rd:friday", "2026-12-18")]
    [InlineData("every last friday", "last:friday", "2026-12-25")]
    [InlineData("every last day", "last:day", "2026-12-31")]
    [InlineData("every jan 15", "year", "2027-01-15")]
    [InlineData("ev day", "day", "2026-12-14")]
    [InlineData("every day starting jan 5", "day", "2027-01-05")]
    public void RecurrenceBecomesEveryWithTheFirstDateComputedFromTheImportDay(string date, string rule, string due)
    {
        TodoTask task = One("task,a,,1,1,,,\"" + date + "\",en,,,\n");
        Assert.Equal(rule, TodoPlanning.Tag(task, "every"));
        Assert.NotNull(TodoPlanning.ParseRule(rule));
        Assert.Equal(due, task.Due);
    }

    [Theory]
    [InlineData("every 4 hours")]
    [InlineData("every! mon")]
    public void ARepeatTodomarkCannotExpressIsKeptInATag(string date)
    {
        TodoImportResult result = Run("task,a,,1,1,,,\"" + date + "\",en,,,\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Null(TodoPlanning.Tag(task, "every"));
        Assert.Null(task.Due);
        Assert.Contains(task.NonTwinTags, t => t.Name == "todoist.date" && t.Value == date);
        Assert.Contains(result.Notes, static n => n.Feature == "recurrence" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void ATimeInARepeatIsKeptAndTheRuleStays()
    {
        TodoTask task = One("task,a,,1,1,,,every weekday at 9:30,en,UTC,,\n");
        Assert.Equal("weekday", TodoPlanning.Tag(task, "every"));
        Assert.Equal("09:30", TodoPlanning.Tag(task, "at"));
    }

    [Fact]
    public void TheEndOfARepeatIsTheUntilTag()
    {
        TodoImportResult result = Run("task,a,,1,1,,,every day until mar 1,en,,,\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Equal("day", TodoPlanning.Tag(task, "every"));
        Assert.Equal("2027-03-01", TodoPlanning.Tag(task, "until"));
        Assert.DoesNotContain(task.NonTwinTags, static t => t.Name == "todoist.until");
        Assert.Contains(result.Notes, static n => n.Feature == "recurrence-end");
    }

    [Fact]
    public void ALengthOfTimeEndingARepeatIsKeptInATag()
    {
        TodoImportResult result = Run("task,a,,1,1,,,every day for 3 weeks,en,,,\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Equal("day", TodoPlanning.Tag(task, "every"));
        Assert.Null(TodoPlanning.Tag(task, "until"));
        Assert.Contains(task.NonTwinTags, static t => t.Name == "todoist.until" && t.Value == "for 3 weeks");
        Assert.Contains(result.Notes, static n => n.Feature == "recurrence-end" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void RepeatNotesDistinguishStrictFromPlain()
    {
        TodoImportResult result = Run("task,a,,1,1,,,every! 2 days,en,,,\ntask,b,,1,1,,,every other week,en,,,\ntask,c,,1,1,,,every day,en,,,\n");
        Assert.Contains(result.Notes, static n => n.Feature == "recurrence-strict");
        Assert.Contains(result.Notes, static n => n.Feature == "recurrence" && n.Fidelity == TodoImportFidelity.Approximated);
        Assert.Contains(result.Notes, static n => n.Feature == "recurrence" && n.Fidelity == TodoImportFidelity.Exact);
        Assert.Equal(3, result.Notes.Count(static n => n.Feature == "due" && n.Fidelity == TodoImportFidelity.Approximated));
    }

    [Fact]
    public void ADateWordInAnotherLanguageIsKept()
    {
        TodoImportResult result = Run("task,Réserver le train,,1,1,,,mardi prochain,fr,Europe/Paris,,\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Null(task.Due);
        Assert.Contains(task.NonTwinTags, static t => t.Name == "todoist.date" && t.Value == "mardi prochain");
        Assert.Contains(result.Notes, static n => n.Feature == "due" && n.Why.Contains("fr", StringComparison.Ordinal));
    }

    [Fact]
    public void AnImpossibleDateIsKeptAsText()
    {
        TodoTask task = One("task,a,,1,1,,,Feb 30 2027,en,,,\n");
        Assert.Null(task.Due);
        Assert.Contains(task.NonTwinTags, static t => t.Name == "todoist.date");
    }

    [Fact]
    public void ADeadlineColumnIsTheDueDateAndTheDateIsScheduled()
    {
        TodoImportResult result = Importer.Import("TYPE,CONTENT,DESCRIPTION,PRIORITY,INDENT,AUTHOR,RESPONSIBLE,DATE,DATE_LANG,TIMEZONE,DURATION,DURATION_UNIT,DEADLINE,DEADLINE_LANG\ntask,a,,1,1,,,2027-01-10,en,,,,2027-01-20,en\ntask,b,,1,1,,,,,,,,2027-02-01,en\n", PlanningImportSamples.Now);
        TodoDocument doc = TodoParser.Parse(result.Text);
        TodoTask a = PlanningImportSamples.Single(doc, "a");
        Assert.Equal("2027-01-20", a.Due);
        Assert.Equal("2027-01-10", TodoPlanning.Tag(a, "scheduled"));
        Assert.Equal("2027-02-01", PlanningImportSamples.Single(doc, "b").Due);
    }

    [Fact]
    public void ACommentBecomesANoteOfTheTaskAbove()
    {
        TodoImportResult result = Run("task,a,,1,1,,,,,,,\nnote,Ask Marc first,,,,Marc Roy (2),,2026-12-10 08:15,,,,\nnote,\"Second line\nof text\",,,,Me (1),,,,,,\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Equal(3, task.Notes.Count);
        Assert.Equal("2026-12-10", task.Notes[0].Date);
        Assert.Equal("marc-roy", task.Notes[0].Who);
        Assert.Equal("Ask Marc first", task.Notes[0].Body);
        Assert.Null(task.Notes[1].Date);
        Assert.Contains(result.Notes, static n => n.Feature == "note" && n.Fidelity == TodoImportFidelity.Exact);
        Assert.Contains(result.Notes, static n => n.Feature == "note" && n.Fidelity == TodoImportFidelity.Approximated);
    }

    [Fact]
    public void AProjectCommentWithNoTaskAboveIsKeptAsText()
    {
        TodoImportResult result = Run("note,Project level comment,,,,Me (1),,,,,,\ntask,a,,1,1,,,,,,,\n");
        Assert.Equal("Project level comment", result.Lines[0]);
        Assert.Contains(result.Notes, static n => n.Feature == "note" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void BlankRowsAndUnknownRowTypesAreHandled()
    {
        TodoImportResult result = Run(",,,,,,,,,,,\nweird,x,,,,,,,,,,\ntask,a,,1,1,,,,,,,\n");
        Assert.Single(TodoParser.Parse(result.Text).AllTasks());
        Assert.Contains(result.Notes, static n => n.Feature == "text");
    }

    [Fact]
    public void ColumnsAreFoundByNameWhenTheOrderDiffers()
    {
        TodoImportResult result = Importer.Import("CONTENT,TYPE,PRIORITY,INDENT\nBuy milk,task,4,1\n", PlanningImportSamples.Now);
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Equal("Buy milk", task.Title);
        Assert.Equal(3, task.Priority);
    }

    [Fact]
    public void WindowsLineEndingsAndAMissingFinalNewlineAreAccepted()
    {
        TodoImportResult result = Importer.Import("TYPE,CONTENT\r\ntask,a\r\ntask,b", PlanningImportSamples.Now);
        Assert.Equal(2, TodoParser.Parse(result.Text).AllTasks().Count());
    }

    [Fact]
    public void ExactNotesAppearOncePerFeature()
    {
        TodoImportResult result = Run("task,a,,4,1,,,,,,,\ntask,b,,4,1,,,,,,,\n");
        Assert.Single(result.Notes, static n => n.Feature == "priority");
        Assert.Single(result.Notes, static n => n.Feature == "status-open");
    }

    [Fact]
    public void EveryTaskLineReadsBackWithTheMeaningIntended()
    {
        TodoImportResult result = Run("task,Plan @home,,4,1,Me (1),Ana Lopez (2),2027-01-15,en,UTC,2,hour\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Equal("Plan", task.Title);
        Assert.Equal(3, task.Priority);
        Assert.Equal("2027-01-15", task.Due);
        Assert.Equal(120, task.Estimate);
        Assert.Equal(["home"], task.Tags.Select(static t => t.Name!).ToArray());
        Assert.Equal(["ana-lopez"], task.People.Select(static p => p.Name!).ToArray());
    }
}
