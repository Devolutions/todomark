namespace Devolutions.Todomark.Tests.Import;

using System;
using System.Collections.Generic;
using System.Linq;
using Devolutions.Todomark.Import;

public class LogseqImporterTests
{
    private static readonly LogseqImporter Importer = new();

    private static TodoImportResult Run(params string[] lines) => Importer.Import(string.Join("\n", lines) + "\n", MarkdownLogseqSampleFiles.Now);

    private static TodoDocument Doc(TodoImportResult result) => TodoParser.Parse(result.Text);

    private static TodoTask One(params string[] lines) => Doc(Run(lines)).Tasks.Single();

    [Fact]
    public void IdentifiesItselfAndStaysOffMarkdownExtensions()
    {
        Assert.Equal("logseq", Importer.Id);
        Assert.Empty(Importer.Extensions);
        Assert.True(Importer.LooksLike("- TODO a\n"));
        Assert.True(Importer.LooksLike("- a\n  id:: 6501a2b3-1111-4222-8333-444455556666\n"));
        Assert.False(Importer.LooksLike("- [ ] a\n"));
    }

    [Theory]
    [InlineData("TODO", ' ', "status-todo")]
    [InlineData("LATER", ' ', "status-custom")]
    [InlineData("DOING", '-', "status-doing")]
    [InlineData("NOW", '-', "status-custom")]
    [InlineData("IN-PROGRESS", '-', "status-doing")]
    [InlineData("WAITING", '>', "status-waiting")]
    [InlineData("WAIT", '>', "status-waiting")]
    [InlineData("DONE", 'x', "status-done")]
    [InlineData("CANCELED", '~', "status-cancelled")]
    [InlineData("CANCELLED", '~', "status-cancelled")]
    public void MapsEveryMarker(string marker, char box, string feature)
    {
        TodoImportResult result = Run("- " + marker + " Task");
        TodoTask task = Doc(result).Tasks.Single();
        Assert.Equal(box, task.Char);
        Assert.Equal("Task", task.Title);
        Assert.Contains(result.Notes, n => n.Feature == feature);
    }

    [Fact]
    public void ClosedMarkersAreClosedTasks()
    {
        TodoDocument doc = Doc(Run("- DONE a", "- CANCELED b", "- TODO c"));
        Assert.Equal([true, true, false], doc.Tasks.Select(static t => t.IsClosed));
    }

    [Theory]
    [InlineData("A", 3)]
    [InlineData("B", 2)]
    [InlineData("C", 1)]
    public void PrioritiesAreTheThreeLevels(string letter, int level)
    {
        TodoImportResult result = Run("- TODO [#" + letter + "] Task #x");
        TodoTask task = Doc(result).Tasks.Single();
        Assert.Equal(level, task.Priority);
        Assert.Equal("Task", task.Title);
        Assert.Contains(result.Notes, static n => n.Feature == "priority" && n.Fidelity == TodoImportFidelity.Exact);
    }

    [Fact]
    public void AnotherPriorityLetterIsKeptAsATag()
    {
        TodoImportResult result = Run("- TODO [#D] Task");
        TodoTask task = Doc(result).Tasks.Single();
        Assert.Equal(0, task.Priority);
        Assert.Equal("D", task.Tags.Single(static t => t.Name == "logseq.priority").Value);
        Assert.Contains(result.Notes, static n => n.Feature == "priority-levels" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void ALoneLowPriorityEndingTheLineUsesTheLongForm()
    {
        TodoImportResult result = Run("- TODO [#C] Task");
        Assert.Equal("[ ] Task @priority=1", result.Lines.Single());
        Assert.Equal(1, Doc(result).Tasks.Single().Priority);
    }

    [Fact]
    public void DeadlineIsDueAndScheduledIsScheduled()
    {
        TodoImportResult result = Run("- TODO Pay", "  DEADLINE: <2027-01-15 Fri>", "  SCHEDULED: <2027-01-13 Wed>");
        TodoTask task = Doc(result).Tasks.Single();
        Assert.Equal("2027-01-15", task.Due);
        Assert.Equal("2027-01-13", task.Tags.Single(static t => t.Name == "scheduled").Value);
        Assert.Equal(1, result.Notes.Count(static n => n.Feature == "scheduled" && n.Fidelity == TodoImportFidelity.Exact));
    }

    [Fact]
    public void BothPlanningKeywordsOnOneLineAreRead()
    {
        TodoTask task = One("- TODO Pay", "  SCHEDULED: <2027-01-13 Wed> DEADLINE: <2027-01-15 Fri>");
        Assert.Equal("2027-01-15", task.Due);
        Assert.Equal("2027-01-13", task.Tags.Single(static t => t.Name == "scheduled").Value);
    }

    [Theory]
    [InlineData(".+1w", "after:1week", TodoImportFidelity.Exact)]
    [InlineData(".+2d", "after:2days", TodoImportFidelity.Exact)]
    [InlineData("++1m", "month", TodoImportFidelity.Exact)]
    [InlineData("++3w", "3weeks", TodoImportFidelity.Exact)]
    [InlineData("+1y", "year", TodoImportFidelity.Approximated)]
    [InlineData("+1d", "day", TodoImportFidelity.Approximated)]
    public void RepeatersBecomeEveryRules(string repeater, string rule, TodoImportFidelity fidelity)
    {
        TodoImportResult result = Run("- TODO Task", "  DEADLINE: <2027-01-15 Fri " + repeater + ">");
        TodoTask task = Doc(result).Tasks.Single();
        Assert.Equal(rule, task.Tags.Single(static t => t.Name == "every").Value);
        Assert.NotNull(TodoPlanning.ParseRule(rule));
        Assert.Equal("2027-01-15", task.Due);
        Assert.Contains(result.Notes, n => n.Fidelity == fidelity && n.Feature.StartsWith("recurrence", StringComparison.Ordinal));
    }

    [Fact]
    public void AHourlyRepeaterIsOnlyKept()
    {
        TodoImportResult result = Run("- TODO Task", "  SCHEDULED: <2027-01-15 Fri .+4h>");
        TodoTask task = Doc(result).Tasks.Single();
        Assert.DoesNotContain(task.Tags, static t => t.Name == "every");
        Assert.Equal(".+4h", task.Tags.Single(static t => t.Name == "logseq.repeat").Value);
        Assert.Contains(result.Notes, static n => n.Feature == "recurrence" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void ARepeaterOnlyOnScheduledMovesTheScheduledDay()
    {
        TodoImportResult result = Run("- TODO Water", "  SCHEDULED: <2027-01-13 Wed .+1w>");
        TodoTask task = Doc(result).Tasks.Single();
        Assert.Null(task.Due);
        Assert.Equal("after:1week", task.Tags.Single(static t => t.Name == "every").Value);
        Assert.Contains(result.Notes, static n => n.Feature == "recurrence" && n.Fidelity == TodoImportFidelity.Exact);
    }

    [Fact]
    public void ATimeOfDayBecomesAtAndAWarningIsKeptInATag()
    {
        TodoImportResult result = Run("- TODO Call", "  DEADLINE: <2027-01-15 Fri 9:30 -2d>");
        TodoTask task = Doc(result).Tasks.Single();
        Assert.Equal("2027-01-15", task.Due);
        Assert.Equal("09:30", task.Tags.Single(static t => t.Name == "at").Value);
        Assert.Equal("-2d", task.Tags.Single(static t => t.Name == "logseq.warning").Value);
        Assert.Contains(result.Notes, static n => n.Feature == "due-time" && n.Fidelity == TodoImportFidelity.Exact);
        Assert.Contains(result.Notes, static n => n.Feature == "reminder" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void ClosedLineBecomesDone()
    {
        TodoTask task = One("- DONE Renew", "  CLOSED: [2027-01-12 Tue 11:15]");
        Assert.Equal("2027-01-12T11:15", task.Tags.Single(static t => t.Name == "done").Value);
    }

    [Fact]
    public void LogbookClocksAreKeptAsDottedTags()
    {
        TodoImportResult result = Run(
            "- DOING Write",
            "  :LOGBOOK:",
            "  CLOCK: [2027-01-12 Tue 09:35:10]--[2027-01-12 Tue 10:20:44] =>  00:45:34",
            "  CLOCK: [2027-01-12 Tue 23:00:00]--[2027-01-13 Wed 01:00:00] =>  02:00:00",
            "  CLOCK: [2027-01-14 Thu 14:00:00]",
            "  :END:");
        TodoTask task = Doc(result).Tasks.Single();
        Assert.Equal(
            ["2027-01-12T09:35..10:20", "2027-01-12T23:00..2027-01-13T01:00", "2027-01-14T14:00.."],
            task.Tags.Where(static t => t.Name == "logseq.clock").Select(static t => t.Value));
        Assert.Equal(3, result.Notes.Count(static n => n.Feature == "time-tracking" && n.Fidelity == TodoImportFidelity.KeptAsText));
        Assert.Empty(task.Description);
    }

    [Fact]
    public void AnUnreadableLogbookLineIsReportedAsLost()
    {
        TodoImportResult result = Run("- TODO Write", "  :LOGBOOK:", "  State \"DONE\" from \"TODO\"", "  :END:");
        Assert.Contains(result.Notes, static n => n.Feature == "time-tracking" && n.Fidelity == TodoImportFidelity.Lost);
    }

    [Fact]
    public void PropertiesBecomePropertyLinesAndViewStateIsLost()
    {
        TodoImportResult result = Run("- TODO Task", "  type:: chore", "  collapsed:: true", "  background-color:: yellow");
        TodoTask task = Doc(result).Tasks.Single();
        Assert.Equal(new TodoProperty(1, "type", "chore"), task.Properties.Single());
        Assert.Equal(2, result.Notes.Count(static n => n.Feature == "view-state" && n.Fidelity == TodoImportFidelity.Lost));
        Assert.DoesNotContain("collapsed", result.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void TagsPropertyBecomesTags()
    {
        TodoTask task = One("- TODO Task", "  tags:: home, [[weekend plans]], #idea");
        Assert.Equal(["home", "weekend-plans", "idea"], task.NonTwinTags.Select(static t => t.Name));
        Assert.Empty(task.Properties);
    }

    [Fact]
    public void HashtagsAndPageReferences()
    {
        TodoImportResult result = Run("- TODO Plan [[Lisbon trip]] #travel #[[Big ideas]] #a/b");
        TodoTask task = Doc(result).Tasks.Single();
        Assert.Equal(["travel", "Big-ideas", "a/b"], task.NonTwinTags.Select(static t => t.Name));
        Assert.Equal("Lisbon trip", task.Markers.Single(static m => m.Type == TodoMarkerType.SheetLink).Value);
        Assert.Empty(task.People);
        Assert.Contains(result.Notes, static n => n.Feature == "tag" && n.Fidelity == TodoImportFidelity.Approximated);
        Assert.Contains(result.Notes, static n => n.Feature == "page-link" && n.Fidelity == TodoImportFidelity.Exact);
    }

    [Fact]
    public void BlockReferencesBecomeIdLinksWhenTheTargetIsInTheFile()
    {
        TodoImportResult result = Run(
            "- TODO Target",
            "  id:: 6501a2b3-1111-4222-8333-444455556666",
            "- TODO Other ((6501a2b3-1111-4222-8333-444455556666))",
            "- TODO Far ((11111111-2222-4333-8444-555555555555))");
        TodoDocument doc = Doc(result);
        Assert.Equal("6501a2b3", doc.Tasks[0].Id);
        Assert.Equal("logseq.id", doc.Tasks[0].Properties.Single().Name);
        Assert.Contains("[[#^6501a2b3]]", doc.Tasks[1].Text, StringComparison.Ordinal);
        Assert.Contains("((11111111-2222-4333-8444-555555555555))", doc.Tasks[2].Text, StringComparison.Ordinal);
        Assert.Contains(result.Notes, static n => n.Feature == "block-ref" && n.Fidelity == TodoImportFidelity.Approximated);
        Assert.Contains(result.Notes, static n => n.Feature == "block-ref" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void AnIdNothingRefersToIsOnlyKeptAsAProperty()
    {
        TodoImportResult result = Run("- TODO Task", "  id:: 6501a2b3-1111-4222-8333-444455556666");
        TodoTask task = Doc(result).Tasks.Single();
        Assert.Null(task.Id);
        Assert.Equal("6501a2b3-1111-4222-8333-444455556666", task.Properties.Single(static p => p.Name == "logseq.id").Value);
        Assert.Contains(result.Notes, static n => n.Feature == "block-id" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void DeepNestingOfTasksBecomesSubtasks()
    {
        TodoDocument doc = Doc(Run("- TODO a", "\t- TODO b", "\t\t- TODO c", "\t\t\t- DONE d", "\t- TODO e", "- TODO f"));
        Assert.Equal(["a", "f"], doc.Tasks.Select(static t => t.Title));
        Assert.Equal(["b", "e"], doc.Tasks[0].Children.Select(static t => t.Title));
        Assert.Equal("d", doc.Tasks[0].Children[0].Children[0].Children.Single().Title);
    }

    [Fact]
    public void TwoSpaceIndentNestsLikeTabs()
    {
        TodoDocument doc = Doc(Run("- TODO a", "  - TODO b", "    - TODO c"));
        Assert.Equal("c", doc.Tasks.Single().Children.Single().Children.Single().Title);
    }

    [Fact]
    public void PlainBlocksUnderATaskAreNotesAndTasksUnderThemAreSubtasks()
    {
        TodoImportResult result = Run("- TODO a", "\t- a thought", "\t\t- TODO deep", "\t- another thought");
        TodoTask task = Doc(result).Tasks.Single();
        Assert.Equal(["a thought", "another thought"], task.Notes.Select(static n => n.Body));
        Assert.Equal("deep", task.Children.Single().Title);
        Assert.Contains(result.Notes, static n => n.Feature == "note" && n.Fidelity == TodoImportFidelity.Exact);
        Assert.Contains(result.Notes, static n => n.Feature == "nesting" && n.Fidelity == TodoImportFidelity.Approximated);
    }

    [Fact]
    public void ABulletThatGroupsTasksBecomesAHeading()
    {
        TodoImportResult result = Run("- ## Work", "\t- TODO a", "- Group", "\t- TODO b", "\t- note only", "- plain");
        Assert.Equal(["## Work", "[ ] a", "", "# Group", "[ ] b", "- note only", "- plain"], result.Lines);
        TodoDocument doc = Doc(result);
        Assert.Equal(["Work", "Group"], doc.Sections.Select(static s => s.Name));
        Assert.Equal("Group", doc.Tasks[1].Section?.Name);
    }

    [Fact]
    public void PlainBulletsStayAsTextAndDoNotBecomeTitles()
    {
        TodoImportResult result = Run("- grey day", "\t- nested thought", "- TODO a");
        Assert.Equal(["- grey day", "    - nested thought", "[ ] a"], result.Lines);
        Assert.Null(Doc(result).Tasks.Single().TitleGroup);
        Assert.Equal(2, result.Notes.Count(static n => n.Feature == "non-task-bullet" && n.Fidelity == TodoImportFidelity.KeptAsText));
    }

    [Fact]
    public void PageProperties()
    {
        TodoImportResult result = Run("title:: Journal", "alias:: day", "", "- TODO a");
        TodoDocument doc = Doc(result);
        Assert.Equal(["---", "logseq.title: Journal", "logseq.alias: day", "---", "[ ] a"], result.Lines);
        Assert.Equal(4, doc.Header.End);
        Assert.Single(doc.Tasks);
    }

    [Fact]
    public void AFirstBlockOfOnlyPropertiesIsPageProperties()
    {
        TodoImportResult result = Run("- title:: Journal", "  public:: true", "- TODO a");
        Assert.Equal(["---", "logseq.title: Journal", "logseq.public: true", "---", "[ ] a"], result.Lines);
    }

    [Fact]
    public void CodeLinesInABlockAreNeverBlocks()
    {
        TodoImportResult result = Run("- TODO a", "  ```", "  - TODO fake", "  ```", "- TODO b");
        TodoDocument doc = Doc(result);
        Assert.Equal(["a", "b"], doc.Tasks.Select(static t => t.Title));
    }

    [Fact]
    public void ExactNotesComeOncePerFeature()
    {
        TodoImportResult result = Run("- TODO a", "  DEADLINE: <2027-01-01 Fri>", "- TODO b", "  DEADLINE: <2027-01-02 Sat>");
        Assert.Equal(1, result.Notes.Count(static n => n.Feature == "due"));
        Assert.Equal(1, result.Notes.Count(static n => n.Feature == "status-todo"));
        Assert.All(result.Notes, static n => Assert.False(string.IsNullOrWhiteSpace(n.Why)));
    }

    [Fact]
    public void HandlesAnEmptyFileAndWindowsLineEndings()
    {
        Assert.Empty(Importer.Import(string.Empty, MarkdownLogseqSampleFiles.Now).Lines);
        Assert.Equal(["[ ] a", "[x] b"], Importer.Import("- TODO a\r\n- DONE b\r\n", MarkdownLogseqSampleFiles.Now).Lines);
    }

    [Fact]
    public void ImportsTheSampleAndWritesItsOutputs()
    {
        TodoImportResult result = MarkdownLogseqSampleFiles.Check(Importer, "logseq");
        TodoDocument doc = Doc(result);
        List<TodoTask> all = doc.AllTasks().ToList();
        Assert.Equal(["Work", "Home"], doc.Sections.Select(static s => s.Name));
        Assert.Equal(11, all.Count);

        TodoTask budget = all.Single(static t => t.Title.StartsWith("Send the budget", StringComparison.Ordinal));
        Assert.Equal(2, budget.Priority);
        Assert.Equal("2027-01-15", budget.Due);
        Assert.Equal("Ask Ana for the figures", budget.Children.Single().Title);

        TodoTask report = all.Single(static t => t.Id == "6501a2b3");
        Assert.Equal('-', report.Char);
        Assert.Equal(3, report.Priority);
        Assert.Equal(2, report.Tags.Count(static t => t.Name == "logseq.clock"));
        Assert.Contains(budget.Notes, static n => n.Body.Contains("[[#^6501a2b3]]", StringComparison.Ordinal));

        TodoTask done = all.Single(static t => t.Title == "Renew the VPN certificate");
        Assert.True(done.IsClosed);
        Assert.Equal("2027-01-12T11:15", done.Tags.Single(static t => t.Name == "done").Value);
        Assert.Contains(all, static t => t.Title == "Book the offsite venue" && t.Char == '~');
        Assert.DoesNotContain("collapsed", result.Text, StringComparison.Ordinal);
    }
}
