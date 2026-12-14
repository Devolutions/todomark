namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using System.Linq;

// The reading rules of draft 0.1: header, boxes, names, literal text, priority, tag twins and ids.
public class TodoSpecReadingTests
{
    private static readonly DateTime Now = new(2026, 12, 13, 9, 0, 0);

    private static TodoTask Task(string line) => TodoParser.Parse(line).Tasks.Single();

    [Fact]
    public void HeaderEndsAtTheFirstClosingLineAndReadsTheVersion()
    {
        TodoDocument doc = TodoParser.Parse("---\ntodomark 0.1\nset inbox = Capture\n---\n[ ] a\n---\n[ ] b");

        Assert.Equal(0, doc.Header.Start);
        Assert.Equal(4, doc.Header.End);
        Assert.Equal("0.1", doc.Header.Version);
        Assert.Equal(2, doc.Tasks.Count);
        Assert.Equal("Capture", TodoSettings.Get(doc, TodoSettings.Inbox));
    }

    [Theory]
    [InlineData("---\n[ ] a\n---\n[ ] b")]
    [InlineData("---\nstatus ! blocked active\n[ ] b")]
    [InlineData("---\nTitle: Plan\n---\n[ ] b")]
    [InlineData("---\n  status ! blocked\n---\n[ ] b")]
    [InlineData("---\n- item\n---\n[ ] b")]
    public void WithoutAValidHeaderTheFirstLineIsText(string text)
    {
        TodoDocument doc = TodoParser.Parse(text);

        Assert.Equal(-1, doc.Header.Start);
        Assert.Equal(0, doc.Header.End);
        Assert.NotEqual(TodoLineKind.Header, doc.LineInfo[0].Kind);
        Assert.Equal(text, doc.Text);
    }

    [Fact]
    public void YamlFrontMatterReadsAsAHeaderOfUnknownKeys()
    {
        TodoDocument doc = TodoParser.Parse("---\ntitle: Plan\ntags: a, b\n\n---\n[ ] a");

        Assert.Equal(5, doc.Header.End);
        Assert.Empty(doc.Header.Statuses);
        Assert.Equal(["title: Plan", "tags: a, b"], doc.Header.Extra);
    }

    [Fact]
    public void SetLinesAndTheOlderBareLinesReadTheSame()
    {
        TodoDocument older = TodoParser.Parse("---\nlanes section\narchive old file.todomark\nweekstart sunday\n---\n");
        TodoDocument current = TodoParser.Parse("---\nset lanes = section\nset archive = old file.todomark\nset weekstart = sunday\n---\n");

        foreach (TodoDocument doc in new[] { older, current })
        {
            Assert.Equal("section", doc.Header.Lanes);
            Assert.Equal("old file.todomark", doc.Header.Archive);
            Assert.Equal("sunday", doc.Header.WeekStart);
            Assert.Equal("section", TodoSettings.Get(doc, TodoSettings.Lanes));
            Assert.Equal("old file.todomark", TodoSettings.Get(doc, TodoSettings.Archive));
            Assert.Equal("sunday", TodoSettings.Get(doc, TodoSettings.WeekStart));
        }
    }

    [Theory]
    [InlineData("[*] Something", 1)]
    [InlineData("[?] Something", 1)]
    [InlineData("[@] Something", 1)]
    [InlineData("[1] see below", 0)]
    [InlineData("[a] first option", 0)]
    [InlineData("[é] first option", 0)]
    public void AnUndeclaredBoxIsATaskOnlyWhenItsCharacterIsNotALetterOrDigit(string line, int tasks)
    {
        Assert.Equal(tasks, TodoParser.Parse(line).Tasks.Count);
    }

    [Fact]
    public void ADeclaredLetterOrDigitIsAStatusAndSubtasksFollowTheSameRule()
    {
        TodoDocument declared = TodoParser.Parse("---\nstatus 1 first open\n---\n[1] one");
        Assert.Equal("first", declared.Tasks.Single().Status.Name);

        TodoTask parent = Task("[ ] parent\n    [1] text\n    [*] star\n    [x] done");
        Assert.Equal(['*', 'x'], parent.Children.Select(static c => c.Char));
        Assert.Equal("[1] text", parent.Description.Single().Text);
        Assert.True(parent.Children[0].Status.Unknown);
        Assert.Equal(TodoStatusKind.Active, parent.Children[0].Status.Kind);
    }

    [Fact]
    public void ChangingTheStatusOfAnAtBoxWritesDoing()
    {
        TodoDocument doc = TodoParser.Parse("[@] a");
        TodoTask task = doc.Tasks.Single();

        Assert.Equal("doing", task.Status.Name);
        Assert.Equal("[-] a", TodoActions.SetStatus(doc, task, '@', "me", Now)[0]);
        Assert.Equal("[x] a", TodoActions.CycleStatus(doc, task, "me", Now)[0]);
        Assert.Equal("[ ] a", TodoActions.SetStatus(doc, task, ' ', "me", Now)[0]);
    }

    [Fact]
    public void NamesTakeLettersDigitsAndInnerPunctuationButNotATrailingDotOrDash()
    {
        TodoTask task = Task("[ ] Call @bob. @1st @_x @a.b @ab- #zoë @@Ünï.");

        Assert.Equal(["bob", "1st", "_x", "a.b", "ab"], task.Tags.Select(static t => t.Name));
        Assert.Equal(["zoë"], task.People.Select(static p => p.Name));
        Assert.Equal("Ünï", task.Category);
        Assert.Equal("Call . - .", task.Title);
    }

    [Fact]
    public void APersonNeedsALetterFirst()
    {
        Assert.Empty(Task("[ ] fix #1abc and #_x").People);
    }

    [Fact]
    public void LiteralTextHoldsNoMarkersAndKeepsItsInnerTextWithoutBackticks()
    {
        TodoTask task = Task("[ ] Add the `@Inject` annotation");

        Assert.Empty(task.Markers);
        Assert.Equal("Add the @Inject annotation", task.Title);
        Assert.Equal("Use a  b and", Task("[ ] Use `a  b` and @x").Title);
        Assert.Empty(Task("[ ] `@a ^b1 -> 2027-01-01 !!`").Markers);
        Assert.Equal(2, Task("[ ] `!!` and !!").Priority);
    }

    [Fact]
    public void AnUnpairedBacktickIsAnOrdinaryCharacter()
    {
        TodoTask task = Task("[ ] it's a ` tick @x");

        Assert.Equal("x", task.Tags.Single().Name);
        Assert.Equal("it's a ` tick", task.Title);
    }

    [Theory]
    [InlineData("[ ] Attention !", 0)]
    [InlineData("[ ] Attention !  ", 0)]
    [InlineData("[ ] !", 0)]
    [InlineData("[ ] ! Attention", 1)]
    [InlineData("[ ] Attention ! now", 1)]
    [InlineData("[ ] Attention !!", 2)]
    [InlineData("[ ] Attention !!!", 3)]
    [InlineData("[ ] Attention @priority=1", 1)]
    public void ALoneBangEndingTheLineIsPunctuation(string line, int priority)
    {
        Assert.Equal(priority, Task(line).Priority);
    }

    [Fact]
    public void TagTwinsFeedTheSameFieldsAsTheShorthands()
    {
        TodoTask task = Task("[ ] T @due=2027-01-15 @start=2027/01/05 @priority=2 @estimate=2h @after=plm @who=marc @category=home @x=1");

        Assert.Equal("2027-01-15", task.Due);
        Assert.Equal("2027-01-05", task.Start);
        Assert.Equal(2, task.Priority);
        Assert.Equal(120, task.Estimate);
        Assert.Equal(["plm"], task.After);
        Assert.Equal(["marc"], task.People.Select(static p => p.Name));
        Assert.Equal("home", task.Category);
        Assert.Equal("T", task.Title);
        Assert.Equal(8, task.Markers.Count(static m => m.Type == TodoMarkerType.Tag));
        Assert.Equal(8, task.Tags.Count);
        Assert.Equal(["x"], task.NonTwinTags.Select(static t => t.Name));
    }

    [Fact]
    public void ForSingleValuesTheShorthandWinsThenTheFirstOfAForm()
    {
        TodoTask task = Task("[ ] T @due=2027-01-15 -> 2027-02-01 @priority=1 !! @@a @@b @category=c");

        Assert.Equal("2027-02-01", task.Due);
        Assert.Equal(2, task.Priority);
        Assert.Equal("a", task.Category);

        TodoTask twins = Task("[ ] T @due=2027-01-01 @due=2027-02-02 @category=x @Category=y @priority=3 @priority=1");
        Assert.Equal("2027-01-01", twins.Due);
        Assert.Equal("x", twins.Category);
        Assert.Equal(3, twins.Priority);

        Assert.Equal(1, Task("[ ] T ! !!").Priority);
    }

    [Fact]
    public void ForCombiningValuesBothFormsCount()
    {
        TodoTask task = Task("[ ] T ~1h @estimate=30m #ana @who=bob << ^aa1 @after=bb2");

        Assert.Equal(90, task.Estimate);
        Assert.Equal(["ana", "bob"], task.People.Select(static p => p.Name));
        Assert.Equal(["aa1", "bb2"], task.After);
    }

    [Fact]
    public void ATwinWithAValueOfAnotherShapeStaysAnOrdinaryTag()
    {
        TodoTask task = Task("[ ] T @priority=high @due=soon @after=x");

        Assert.Equal(0, task.Priority);
        Assert.Null(task.Due);
        Assert.Empty(task.After);
        Assert.Equal(3, task.NonTwinTags.Count);
    }

    [Fact]
    public void SettingTheDueDateUpdatesATwinInItsOwnForm()
    {
        Assert.Equal("T @due=2027-03-01", TodoEdits.SetDue("T @due=2027-01-15", "2027-03-01"));
        Assert.Equal("T -> 2027-03-01", TodoEdits.SetDue("T", "2027/03/01"));
        Assert.Equal("T -> 2027-03-01 @due=2027-01-15", TodoEdits.SetDue("T -> 2027-02-01 @due=2027-01-15", "2027-03-01"));
    }

    [Fact]
    public void IdsCompareWithoutCaseAndTheFirstInFileOrderOwnsADuplicate()
    {
        TodoDocument doc = TodoParser.Parse("# Head ^zz\n[ ] a ^Ab1\n[ ] b ^aB1\n[ ] c ^cc2\nText ^ZZ");

        Assert.Equal("a", doc.TasksById()["AB1"].Title);
        Assert.Equal(2, doc.TasksById().Count);
        List<TodoDuplicateId> duplicates = doc.DuplicateIds();
        Assert.Equal(["zz", "Ab1"], duplicates.Select(static d => d.Id));
        Assert.Equal([0, 4], duplicates[0].Lines);
        Assert.Equal([1, 2], duplicates[1].Lines);
        Assert.Empty(TodoParser.Parse("[ ] a ^aa\n[ ] b ^bb").DuplicateIds());
    }

    [Fact]
    public void DatesAcceptSlashesAndASpaceAfterTheArrowAndAreWrittenCanonically()
    {
        TodoTask task = Task("[ ] T ->2027/01/15 <-2027/01/05");

        Assert.Equal("2027-01-15", task.Due);
        Assert.Equal("2027-01-05", task.Start);
        Assert.Equal("T -> 2027-03-01", TodoEdits.SetDue("T ->2027/02/01", "2027/03/01"));
    }
}
