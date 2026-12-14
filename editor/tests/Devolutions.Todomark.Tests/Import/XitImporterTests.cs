namespace Devolutions.Todomark.Tests.Import;

using System;
using System.Collections.Generic;
using System.Linq;
using Devolutions.Todomark.Import;

public class XitImporterTests
{
    private static readonly XitImporter Importer = new();

    private static TodoImportResult Run(string xit) => Importer.Import(xit, PlanningImportSamples.Now);

    private static TodoDocument Read(string xit) => TodoParser.Parse(Run(xit).Text);

    private static List<string> TagNames(TodoTask task) => task.NonTwinTags.Select(static t => t.Name!).ToList();

    [Fact]
    public void TheSampleImportsAndMatchesTheCheckedInOutput()
    {
        TodoImportResult result = PlanningImportSamples.Run(Importer, "xit", "sample.xit");
        PlanningImportSamples.AssertNoteRules(result);
        TodoDocument doc = TodoParser.Parse(result.Text);
        Assert.Equal(PlanningImportSamples.Single(doc, "Cheese").Due, "2026-12-18");
        Assert.Equal(25, doc.AllTasks().Count());
    }

    [Fact]
    public void TheImporterIdentifiesItself()
    {
        Assert.Equal("xit", Importer.Id);
        Assert.Contains(".xit", Importer.Extensions);
        Assert.True(Importer.LooksLike("Title\n[ ] a\n[@] b\n"));
        Assert.False(Importer.LooksLike("- [ ] markdown task\n"));
    }

    [Fact]
    public void EveryBoxKeepsItsMeaning()
    {
        TodoDocument doc = Read("[ ] a\n[x] b\n[@] c\n[~] d\n[?] e\n");
        List<TodoTask> tasks = doc.AllTasks().ToList();
        Assert.Equal([' ', 'x', '-', '~', '?'], tasks.Select(static t => t.Char).ToArray());
        Assert.Equal(TodoStatusKind.Open, tasks[0].Status.Kind);
        Assert.Equal(TodoStatusKind.Closed, tasks[1].Status.Kind);
        Assert.Equal("doing", tasks[2].Status.Name);
        Assert.Equal(TodoStatusKind.Closed, tasks[3].Status.Kind);
        Assert.Equal("question", tasks[4].Status.Name);
        Assert.Equal(TodoStatusKind.Active, tasks[4].Status.Kind);
    }

    [Fact]
    public void QuestionStatusNeedsAHeaderOnlyWhenUsed()
    {
        Assert.Null(Read("[ ] a\n").Header.Statuses.FirstOrDefault());
        Assert.Single(Read("[?] a\n").Header.Statuses);
    }

    [Theory]
    [InlineData("[ ] ! a", 1)]
    [InlineData("[ ] !! a", 2)]
    [InlineData("[ ] !!! a", 3)]
    [InlineData("[ ] !!. a", 2)]
    [InlineData("[ ] .!. a", 1)]
    [InlineData("[ ] ... a", 0)]
    [InlineData("[ ] !!!! a", 3)]
    [InlineData("[ ] a", 0)]
    public void PriorityBecomesOneToThreeBangs(string xit, int expected)
    {
        TodoTask task = Read(xit + "\n").AllTasks().Single();
        Assert.Equal(expected, task.Priority);
        Assert.Equal("a", task.Title.Replace("@xit.priority=4", string.Empty, StringComparison.Ordinal).Trim());
    }

    [Fact]
    public void MoreThanThreeBangsKeepTheNumberInATag()
    {
        TodoImportResult result = Run("[ ] !!!!! a\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Equal(3, task.Priority);
        Assert.Contains(task.NonTwinTags, static t => t.Name == "xit.priority" && t.Value == "5");
        Assert.Contains(result.Notes, static n => n.Feature == "priority-levels" && n.Fidelity == TodoImportFidelity.Approximated);
    }

    [Fact]
    public void PaddingDotsAreNotedAsRemoved()
    {
        TodoImportResult result = Run("[ ] !!. a\n");
        Assert.Contains(result.Notes, static n => n.Feature == "priority-padding");
    }

    [Theory]
    [InlineData("-> 2027-01-15", "2027-01-15")]
    [InlineData("-> 2027/01/15", "2027-01-15")]
    [InlineData("-> 2027-03", "2027-03")]
    [InlineData("-> 2027-W05", "2027-W05")]
    [InlineData("-> 2027-w05", "2027-W05")]
    [InlineData("-> 2027", "2027")]
    [InlineData("-> 2027-Q1", "2027-03-31")]
    [InlineData("-> 2027-q4", "2027-12-31")]
    public void DueDatesOfEveryGranularityReadBack(string due, string expected)
    {
        TodoTask task = Read("[ ] Task " + due + "\n").AllTasks().Single();
        Assert.Equal(expected, task.Due);
        Assert.Equal("Task", task.Title);
    }

    [Fact]
    public void ADueQuarterKeepsTheQuarterInATag()
    {
        TodoImportResult result = Run("[ ] Task -> 2027-Q2\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Contains(task.NonTwinTags, static t => t.Name == "xit.due-quarter" && t.Value == "2027-Q2");
        Assert.Contains(result.Notes, static n => n.Feature == "due-quarter" && n.Fidelity == TodoImportFidelity.Approximated);
    }

    [Fact]
    public void ADueDateInTheMiddleOfTheTextIsStillFound()
    {
        TodoTask task = Read("[ ] Call -> 2027-01-15 the ISP\n").AllTasks().Single();
        Assert.Equal("2027-01-15", task.Due);
        Assert.Equal("Call the ISP", task.Title);
    }

    [Fact]
    public void AnInvalidDateStaysTextAndDoesNotSetADueDate()
    {
        TodoTask task = Read("[ ] Task -> 2027-13-45\n").AllTasks().Single();
        Assert.Null(task.Due);
        Assert.Equal("Task -> 2027-13-45", task.Title.Replace("`", string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public void ASecondDueDateIsKeptInATagInsteadOfBeingPickedSilently()
    {
        TodoTask task = Read("[ ] Task -> 2027-02-01 -> 2027-02-15\n").AllTasks().Single();
        Assert.Equal("2027-02-01", task.Due);
        Assert.Contains(task.NonTwinTags, static t => t.Name == "xit.due-extra" && t.Value == "2027-02-15");
    }

    [Fact]
    public void HashTagsBecomeTagsNotPeople()
    {
        TodoTask task = Read("[ ] Call #bob about #project=alpha and #topic=\"deep work\" and #mood='tired'\n").AllTasks().Single();
        Assert.Empty(task.People);
        Assert.Equal(["bob", "project", "topic", "mood"], TagNames(task));
        Assert.Equal("alpha", task.NonTwinTags[1].Value);
        Assert.Equal("deep work", task.NonTwinTags[2].Value);
        Assert.Equal("tired", task.NonTwinTags[3].Value);
        Assert.Equal("Call about and and", task.Title);
    }

    [Theory]
    [InlineData("#due=2027-01-01", "xit.due")]
    [InlineData("#every=week", "xit.every")]
    [InlineData("#done=2027-01-01", "xit.done")]
    [InlineData("#priority=3", "xit.priority")]
    [InlineData("#who=ana", "xit.who")]
    [InlineData("#category=work", "xit.category")]
    [InlineData("#start=2027-01-01", "xit.start")]
    [InlineData("#estimate=2h", "xit.estimate")]
    [InlineData("#after=abc", "xit.after")]
    public void ATagWithAReservedNameDoesNotChangeMeaning(string tag, string expectedName)
    {
        TodoTask task = Read("[ ] Task " + tag + "\n").AllTasks().Single();
        Assert.Equal(0, task.Priority);
        Assert.Null(task.Due);
        Assert.Null(task.Start);
        Assert.Null(task.Category);
        Assert.Empty(task.People);
        Assert.Empty(task.After);
        Assert.Equal(0, task.Estimate);
        Assert.Equal([expectedName], TagNames(task));
    }

    [Theory]
    [InlineData("#done", "done")]
    [InlineData("#due=soon", "due")]
    [InlineData("#every=whenever", "every")]
    [InlineData("#priority=9", "priority")]
    public void AReservedNameWithoutAValidValueIsAnOrdinaryTag(string tag, string expectedName)
    {
        TodoTask task = Read("[ ] Task " + tag + "\n").AllTasks().Single();
        Assert.Equal(0, task.Priority);
        Assert.Null(task.Due);
        Assert.Equal([expectedName], TagNames(task));
        Assert.Null(TodoPlanning.Tag(task, expectedName));
    }

    [Fact]
    public void ATagWithDigitsFirstIsATag()
    {
        TodoTask task = Read("[ ] Plan #2027 goals\n").AllTasks().Single();
        Assert.Equal(["2027"], TagNames(task));
    }

    [Fact]
    public void WordsThatTodomarkWouldReadAsMarkersAreQuoted()
    {
        TodoImportResult result = Run("[ ] Ask @bob about ~2h and ^abc and << x and a !! b and <- 2027-01-01 and [[wiki]] and @@cat\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Empty(task.Tags);
        Assert.Null(task.Category);
        Assert.Null(task.Id);
        Assert.Null(task.Start);
        Assert.Equal(0, task.Priority);
        Assert.Equal(0, task.Estimate);
        Assert.Empty(task.Markers.Where(static m => m.Type != TodoMarkerType.Link));
        Assert.Equal(7, result.Notes.Count(static n => n.Feature == "marker-collision"));
        Assert.Equal("Ask @bob about ~2h and ^abc and << x and a !! b and <- 2027-01-01 and [[wiki]] and @@cat", task.Title);
    }

    [Fact]
    public void AnEmailAddressIsNotQuotedBecauseItIsNotAMarker()
    {
        TodoImportResult result = Run("[ ] Email bob@example.com\n");
        Assert.DoesNotContain(result.Notes, static n => n.Feature == "marker-collision");
        Assert.Equal("Email bob@example.com", TodoParser.Parse(result.Text).AllTasks().Single().Title);
    }

    [Fact]
    public void AUrlStaysALink()
    {
        TodoTask task = Read("[ ] See https://example.com/a?b=1#frag now\n").AllTasks().Single();
        Assert.Single(task.Links);
        Assert.Equal("See now", task.Title);
    }

    [Fact]
    public void ALoneBangAtTheEndOfTheTextStaysPunctuationButTheLeadingPriorityIsKept()
    {
        TodoTask task = Read("[ ] ! Hurry up !\n").AllTasks().Single();
        Assert.Equal(1, task.Priority);
        Assert.Equal("Hurry up !", task.Title);
    }

    [Fact]
    public void APriorityWithNothingElseOnTheLineUsesTheLongForm()
    {
        TodoImportResult result = Run("[ ] !\n");
        Assert.Equal("[ ] @priority=1", result.Lines.Single());
        Assert.Equal(1, TodoParser.Parse(result.Text).AllTasks().Single().Priority);
    }

    [Fact]
    public void ContinuationLinesBecomeDescriptionAndTheirMarkersMoveUp()
    {
        TodoImportResult result = Run("[ ] Review the PR\n    Look at the diff #review\n    and also -> 2027-01-20\n    More text\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Equal("2027-01-20", task.Due);
        Assert.Equal(["review"], TagNames(task));
        Assert.Equal(["Look at the diff", "and also", "More text"], task.Description.Select(static d => d.Text).ToArray());
        Assert.Equal(2, result.Notes.Count(static n => n.Feature == "continuation-markers"));
    }

    [Fact]
    public void ContinuationLinesThatLookLikeStructureStayDescription()
    {
        TodoTask task = Read("[ ] Task\n    > quote\n    [ ] box\n    key:: value\n").AllTasks().Single();
        Assert.Empty(task.Notes);
        Assert.Empty(task.Children);
        Assert.Empty(task.Properties);
        Assert.Equal(3, task.Description.Count);
    }

    [Fact]
    public void GroupTitlesBecomeHeadingsAndTasksKeepTheirSection()
    {
        TodoDocument doc = Read("Groceries\n[ ] Milk\n[ ] Eggs\n\nWork\n[ ] Report\n");
        Assert.Equal(["Groceries", "Work"], doc.Sections.Select(static s => s.Name).ToArray());
        Assert.Equal("Groceries", PlanningImportSamples.Single(doc, "Milk").Section!.Name);
        Assert.Equal("Work", PlanningImportSamples.Single(doc, "Report").Section!.Name);
    }

    [Fact]
    public void AStrayLineIsKeptAsText()
    {
        TodoImportResult result = Run("[ ] a\nstray line\n[ ] b\n");
        Assert.Contains("stray line", result.Lines);
        Assert.Contains(result.Notes, static n => n.Feature == "text" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void ExactNotesAppearOncePerFeatureAndOthersOncePerOccurrence()
    {
        TodoImportResult result = Run("[x] a\n[x] b\n[ ] c -> 2027-Q1\n[ ] d -> 2027-Q2\n");
        Assert.Single(result.Notes, static n => n.Feature == "status-done");
        Assert.Equal(2, result.Notes.Count(static n => n.Feature == "due-quarter"));
    }

    [Fact]
    public void WindowsLineEndingsAreAccepted()
    {
        Assert.Equal(2, Read("[ ] a\r\n[x] b\r\n").AllTasks().Count());
    }

    // The spec says [x]it! files read as is. These pin down where they do not.
    [Fact]
    public void AsIs_ABoxAndATitleReadAsTheyAre()
    {
        TodoDocument doc = TodoParser.Parse("Groceries\n[ ] Milk\n[x] Bread\n[@] Cheese\n[~] Truffles\n[?] Wine\n");
        Assert.Equal(5, doc.AllTasks().Count());
        Assert.Equal("Groceries", doc.Tasks[0].TitleGroup!.Name);
        Assert.Equal("doing", doc.Tasks[2].Status.Name);
        Assert.Equal("review", doc.Tasks[4].Status.Name);
    }

    [Fact]
    public void AsIs_APaddedPriorityIsNotRead()
    {
        TodoTask task = TodoParser.Parse("[ ] !!. Pad\n[ ] .!. Pad\n[ ] !!!! Many\n").AllTasks().First();
        Assert.Equal(0, task.Priority);
        Assert.Equal("!!. Pad", task.Title);
        Assert.Equal(0, TodoParser.Parse("[ ] !!!! Many\n").AllTasks().Single().Priority);
    }

    [Fact]
    public void AsIs_AHashTagIsAPersonAndAValueSplitsOff()
    {
        TodoTask plain = TodoParser.Parse("[ ] Call #bob\n").AllTasks().Single();
        Assert.Equal(["bob"], plain.People.Select(static p => p.Name!).ToArray());
        Assert.Empty(plain.Tags);
        TodoTask valued = TodoParser.Parse("[ ] Call #tag=value\n").AllTasks().Single();
        Assert.Equal(["tag"], valued.People.Select(static p => p.Name!).ToArray());
        Assert.Equal("Call =value", valued.Title);
        Assert.Empty(TodoParser.Parse("[ ] Plan #2027\n").AllTasks().Single().People);
    }

    [Fact]
    public void AsIs_ADueQuarterReadsAsAYearWithStrayText()
    {
        TodoTask task = TodoParser.Parse("[ ] Plan -> 2027-Q1\n").AllTasks().Single();
        Assert.Null(task.Due);
        Assert.Equal("Plan -> 2027-Q1", task.Title);
    }

    [Fact]
    public void AsIs_MarkersOnAContinuationLineAreNotRead()
    {
        TodoTask task = TodoParser.Parse("[ ] Task\n    -> 2027-01-20 #tag\n").AllTasks().Single();
        Assert.Null(task.Due);
        Assert.Empty(task.People);
        Assert.Empty(task.Tags);
    }

    [Fact]
    public void AsIs_PlainWordsReadAsMarkers()
    {
        TodoTask task = TodoParser.Parse("[ ] Ask @bob about a !! plan ~2h ^abc\n").AllTasks().Single();
        Assert.Single(task.Tags);
        Assert.Equal(2, task.Priority);
        Assert.Equal(120, task.Estimate);
        Assert.Equal("abc", task.Id);
    }

    [Fact]
    public void AsIs_ContinuationLinesThatStartLikeStructureBecomeStructure()
    {
        TodoTask task = TodoParser.Parse("[ ] Task\n    > quote\n    [ ] box\n    key:: value\n").AllTasks().First();
        Assert.Single(task.Notes);
        Assert.Single(task.Children);
        Assert.Single(task.Properties);
    }

    [Fact]
    public void AsIs_WeekMonthAndYearDueDatesDoNotTurnOverdue()
    {
        DateTime now = PlanningImportSamples.Now;
        Assert.Equal("Overdue", TodoPlanning.PlannedBucket(TodoParser.Parse("[ ] a -> 2026-W01\n").AllTasks().Single(), now));
        Assert.Equal("Later", TodoPlanning.PlannedBucket(TodoParser.Parse("[ ] a -> 2026-W53\n").AllTasks().Single(), now));
        Assert.Equal("Later", TodoPlanning.PlannedBucket(TodoParser.Parse("[ ] a -> 2026\n").AllTasks().Single(), now));
        Assert.Equal("Overdue", TodoPlanning.PlannedBucket(TodoParser.Parse("[ ] a -> 2025\n").AllTasks().Single(), now));
    }
}
