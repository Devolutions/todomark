namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

public class TodoBoardAddCardTests
{
    private static readonly DateTime Now = new(2027, 1, 12, 9, 0, 0);

    private static TodoTask Added(List<string> lines, string title) => TodoParser.Parse(lines, "\n").Tasks.Single(t => t.Title == title);

    [Theory]
    [InlineData("section")]
    [InlineData("category")]
    [InlineData("person")]
    public void TheUnnamedLaneOfAnEmptyBoardAddsNoHeadingAndNoMarker(string lanes)
    {
        TodoDocument doc = TodoParser.Parse("---\nset lanes = " + lanes + "\n---\n");

        List<string> lines = TodoBoard.AddCard(doc, TodoBoard.Build(doc).Single().Name, ' ', "C", "me", Now);

        Assert.Contains("[ ] C", lines);
        Assert.DoesNotContain(lines, static l => l.TrimEnd() is "#" or "[ ] C @@" or "[ ] C #");
    }

    [Fact]
    public void TheNoSectionLaneAddsAboveTheFirstHeadingWithoutMakingAnInbox()
    {
        TodoDocument doc = TodoParser.Parse("---\nset lanes = section\n---\n[ ] Loose\n\n# Work\n[ ] A\n");

        List<string> lines = TodoBoard.AddCard(doc, TodoBoard.NoSection, ' ', "C", "me", Now);

        Assert.Null(Added(lines, "C").Section);
        Assert.DoesNotContain(lines, static l => l.StartsWith("# Inbox", StringComparison.Ordinal));
    }

    [Fact]
    public void ASectionWithSubsectionsAddsUnderItsOwnHeading()
    {
        TodoDocument doc = TodoParser.Parse("---\nset lanes = section\n---\n# Work\n[ ] A\n\n## Child\n[ ] B\n");

        Assert.Equal("Work", Added(TodoBoard.AddCard(doc, "Work", ' ', "C", "me", Now), "C").Section?.Name);
    }

    [Fact]
    public void ACardDroppedInAnEmptyNoSectionColumnLeavesItsSection()
    {
        TodoDocument doc = TodoParser.Parse("---\nset lanes = section\n---\n[ ] Loose\n\n# Work\n[ ] A\n");
        TodoTask a = doc.Tasks.Single(static t => t.Title == "A");

        List<string>? lines = TodoBoard.MoveCard(doc, a, "Work", TodoBoard.NoSection, '-', null, false, "me", Now);

        TodoTask moved = Added(lines!, "A");
        Assert.Null(moved.Section);
        Assert.Equal('-', moved.Status.Char);
    }

    [Fact]
    public void ACardDroppedInASectionWithSubsectionsLandsUnderItsHeading()
    {
        TodoDocument doc = TodoParser.Parse("---\nset lanes = section\n---\n# Work\n## Child\n[ ] B\n\n# Home\n[ ] H\n");
        TodoTask h = doc.Tasks.Single(static t => t.Title == "H");

        List<string>? lines = TodoBoard.MoveCard(doc, h, "Home", "Work", ' ', null, false, "me", Now);

        Assert.Equal("Work", Added(lines!, "H").Section?.Name);
    }

    [Fact]
    public void ACardDraggedToAPersonPutsThemFirstAndKeepsTheOthers()
    {
        TodoDocument doc = TodoParser.Parse("---\nset lanes = person\n---\n[ ] A #marc #ana\n");
        TodoTask a = doc.Tasks.Single();

        TodoTask moved = Added(TodoBoard.MoveCard(doc, a, "marc", "bob", ' ', null, false, "me", Now)!, "A");

        Assert.Equal(["bob", "ana"], moved.People.Select(static p => p.Name));
        Assert.Equal(["bob"], TodoBoard.Build(TodoParser.Parse(TodoBoard.MoveCard(doc, a, "marc", "bob", ' ', null, false, "me", Now)!, "\n")).Select(static l => l.Name));
    }

    [Fact]
    public void ACardDraggedToNobodyLosesEveryPerson()
    {
        TodoDocument doc = TodoParser.Parse("---\nset lanes = person\n---\n[ ] A #marc #ana\n");

        Assert.Empty(Added(TodoBoard.MoveCard(doc, doc.Tasks.Single(), "marc", "Nobody", ' ', null, false, "me", Now)!, "A").People);
    }

    [Fact]
    public void ATagOnlyNamedLikeAFieldStaysAnOrdinaryTag()
    {
        TodoTask task = TodoParser.Parse("[ ] A @estimate=soon @estimate=30m @backend\n").Tasks.Single();

        Assert.Equal(["@estimate=soon", "@backend"], task.NonTwinTags.Select(static m => m.Raw));
    }

    [Fact]
    public void ASectionLaneAddsUnderItsHeading()
    {
        TodoDocument doc = TodoParser.Parse("---\nset lanes = section\n---\n# Work\n[ ] A\n\n# Home\n[ ] B\n");

        TodoTask task = Added(TodoBoard.AddCard(doc, "Home", ' ', "C", "me", Now), "C");

        Assert.Equal("Home", task.Section?.Name);
        Assert.Equal(' ', task.Status.Char);
    }

    [Fact]
    public void ACategoryLaneAddsTheCategory()
    {
        TodoDocument doc = TodoParser.Parse("---\nset lanes = category\n---\n[ ] A @@work\n");

        TodoTask task = Added(TodoBoard.AddCard(doc, "work", ' ', "C", "me", Now), "C");

        Assert.Equal("work", task.Category);
    }

    [Fact]
    public void APersonLaneAddsThePerson()
    {
        TodoDocument doc = TodoParser.Parse("---\nset lanes = person\n---\n[ ] A #marc\n");

        TodoTask task = Added(TodoBoard.AddCard(doc, "marc", ' ', "C", "me", Now), "C");

        Assert.Equal("marc", task.People.Single().Name);
    }

    [Fact]
    public void TheNobodyLaneAddsNoPerson()
    {
        TodoDocument doc = TodoParser.Parse("---\nset lanes = person\n---\n[ ] A #marc\n");

        TodoTask task = Added(TodoBoard.AddCard(doc, "Nobody", ' ', "C", "me", Now), "C");

        Assert.Empty(task.People);
    }

    [Fact]
    public void ACardDroppedBelowTheLastOneStaysInItsSection()
    {
        TodoDocument doc = TodoParser.Parse("# Work\n[ ] A\n[ ] B\n[ ] C\n\n# Home\n[ ] D\n");
        TodoTask a = doc.Tasks.Single(static t => t.Title == "A");
        TodoTask c = doc.Tasks.Single(static t => t.Title == "C");

        List<string>? lines = TodoUpdate.MoveNextTo(doc.Lines, a, c, after: true);

        Assert.NotNull(lines);
        TodoDocument moved = TodoParser.Parse(lines, "\n");
        Assert.Equal(["B", "C", "A"], moved.Tasks.Where(static t => t.Section?.Name == "Work").Select(static t => t.Title));
    }

    [Fact]
    public void ACardDroppedInAnEmptyColumnOfAnotherSectionMovesThere()
    {
        TodoDocument doc = TodoParser.Parse("---\nset lanes = section\n---\n# Server-next\n[ ] A\n[ ] B\n\n# Later\n[ ] C\n");
        TodoTask a = doc.Tasks.Single(static t => t.Title == "A");

        List<string>? lines = TodoBoard.MoveCard(doc, a, "Server-next", "Later", '-', null, false, "me", Now);

        Assert.NotNull(lines);
        TodoTask moved = Added(lines, "A");
        Assert.Equal("Later", moved.Section?.Name);
        Assert.Equal('-', moved.Status.Char);
    }

    [Fact]
    public void ACardDroppedBesideACardOfAnotherSectionLandsThere()
    {
        TodoDocument doc = TodoParser.Parse("---\nset lanes = section\n---\n# Server-next\n[ ] A\n[ ] B\n\n# Later\n[-] C\n[-] D\n");
        TodoTask a = doc.Tasks.Single(static t => t.Title == "A");
        TodoTask d = doc.Tasks.Single(static t => t.Title == "D");

        List<string>? lines = TodoBoard.MoveCard(doc, a, "Server-next", "Later", '-', d, false, "me", Now);

        Assert.NotNull(lines);
        TodoDocument moved = TodoParser.Parse(lines, "\n");
        Assert.Equal(["C", "A", "D"], moved.Tasks.Where(static t => t.Section?.Name == "Later").Select(static t => t.Title));
        Assert.Equal('-', Added(lines, "A").Status.Char);
    }

    [Fact]
    public void ACardDroppedInAnotherCategoryLaneChangesItsCategory()
    {
        TodoDocument doc = TodoParser.Parse("---\nset lanes = category\n---\n[ ] A @@work\n[ ] B @@home\n");
        TodoTask a = doc.Tasks.Single(static t => t.Title == "A");

        List<string>? lines = TodoBoard.MoveCard(doc, a, "work", "home", 'x', null, false, "me", Now);

        Assert.NotNull(lines);
        Assert.Equal("home", Added(lines, "A").Category);
        Assert.Equal('x', Added(lines, "A").Status.Char);
    }

    [Fact]
    public void ACardDroppedInAnotherPersonLaneChangesThePerson()
    {
        TodoDocument doc = TodoParser.Parse("---\nset lanes = person\n---\n[ ] A #marc\n[ ] B #ana\n");
        TodoTask a = doc.Tasks.Single(static t => t.Title == "A");

        List<string>? lines = TodoBoard.MoveCard(doc, a, "marc", "ana", ' ', null, false, "me", Now);

        Assert.NotNull(lines);
        Assert.Equal(["ana"], Added(lines, "A").People.Select(static p => p.Name));
    }

    [Fact]
    public void DeletingACardTakesItsSubtasksAndNotesAndLeavesNoDoubleBlank()
    {
        TodoDocument doc = TodoParser.Parse("# Work\n[ ] A\n[ ] B\n    [ ] B1\n    > a note\n\n# Home\n[ ] C\n");
        int b = doc.Tasks.Single(static t => t.Title == "B").Line;

        List<string> lines = TodoActions.DeleteTasks(doc, [b]);

        Assert.Equal(["# Work", "[ ] A", string.Empty, "# Home", "[ ] C", string.Empty], lines);
    }

    [Fact]
    public void DeletingATaskAndItsOwnSubtaskDeletesTheBlockOnce()
    {
        TodoDocument doc = TodoParser.Parse("[ ] A\n    [ ] A1\n[ ] B\n");
        int a = doc.Tasks.Single(static t => t.Title == "A").Line;

        List<string> lines = TodoActions.DeleteTasks(doc, [a, a + 1]);

        Assert.Equal(["[ ] B", string.Empty], lines);
    }

    [Fact]
    public void HiddenSectionsAreLeftOffTheBoardAndEmptySectionsGetALane()
    {
        TodoDocument doc = TodoParser.Parse("---\nset lanes = section\n---\n[ ] Loose\n\n# Work\n[ ] A\n\n# Home\n[x] B\n\n# Empty\n");

        Assert.Equal(["No section", "Work", "Home", "Empty"], TodoBoard.Build(doc).Select(static l => l.Name));

        List<TodoBoardLane> lanes = TodoBoard.Build(doc, ["home", "No section"]);
        Assert.Equal(["Work", "Empty"], lanes.Select(static l => l.Name));
        Assert.Contains(lanes[0].Columns, static c => c.Status.Char == 'x');
    }

    [Fact]
    public void HiddenSectionsAreLeftOutOfOtherLanesToo()
    {
        TodoDocument doc = TodoParser.Parse("---\nset lanes = person\n---\n# Work\n[ ] A #ann\n\n# Home\n[ ] B #bob\n");

        Assert.Equal(["ann"], TodoBoard.Build(doc, ["Home"]).Select(static l => l.Name));
    }

    [Fact]
    public void ANewSectionGoesAtTheEndAndANameInUseIsRefused()
    {
        TodoDocument doc = TodoParser.Parse("# Work\n[ ] A\n\n");

        List<string>? lines = TodoActions.AddSection(doc, " ## Later ");

        Assert.Equal(["# Work", "[ ] A", "", "# Later", ""], lines);
        Assert.Null(TodoActions.AddSection(doc, "work"));
        Assert.Null(TodoActions.AddSection(doc, "  "));
    }

    [Fact]
    public void SeveralCardsAreAddedInOrderInTheirLane()
    {
        TodoDocument doc = TodoParser.Parse("---\nset lanes = section\n---\n# Work\n[ ] A\n\n# Home\n[ ] B\n");

        List<string> lines = TodoBoard.AddCards(doc, "Work", '-', ["Task1", " ", "Task2", "Task3"], "me", Now);

        TodoDocument added = TodoParser.Parse(lines, "\n");
        Assert.Equal(["A", "Task1", "Task2", "Task3"], added.Tasks.Where(static t => t.Section?.Name == "Work").Select(static t => t.Title));
        Assert.All(added.Tasks.Where(static t => t.Title.StartsWith("Task", StringComparison.Ordinal)), static t => Assert.Equal('-', t.Status.Char));
    }

    [Fact]
    public void TheCardTakesTheColumnsStatus()
    {
        TodoDocument doc = TodoParser.Parse("[ ] A\n");

        List<string> lines = TodoBoard.AddCard(doc, string.Empty, '-', "C", "me", Now);

        Assert.Equal('-', Added(lines, "C").Status.Char);
        Assert.Contains(TodoBoard.Build(TodoParser.Parse(lines, "\n")).Single().Columns.Single(c => c.Status.Char == '-').Tasks, static t => t.Title == "C");
    }
}
