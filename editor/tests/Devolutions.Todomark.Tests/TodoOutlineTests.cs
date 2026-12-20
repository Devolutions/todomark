namespace Devolutions.Todomark.Tests;

using System.Collections.Generic;
using System.Linq;
using Xunit;

public class TodoOutlineTests
{
    [Fact]
    public void HeadingsAndTitlesComeInLineOrderWithTheirOpenTasks()
    {
        List<TodoOutlineEntry> outline = TodoOutline.Build(TodoParser.Parse("# Work\n[ ] A\n[x] B\n\n## Later\n[ ] C\n    [ ] C1\n\n# Home\n"));

        Assert.Equal(["Work", "Later", "Home"], outline.Select(static e => e.Name));
        Assert.Equal([1, 2, 1], outline.Select(static e => e.Level));
        Assert.Equal([1, 2, 0], outline.Select(static e => e.Open));
        Assert.Equal([0, 4, 8], outline.Select(static e => e.Line));
    }

    [Fact]
    public void PlainTitleLinesAboveTasksAreSections()
    {
        List<TodoOutlineEntry> outline = TodoOutline.Build(TodoParser.Parse("DEVEX\n[ ] One\n[-] Two\n\n\nMISC\n[X] Done\n"));

        Assert.Equal(["DEVEX", "MISC"], outline.Select(static e => e.Name));
        Assert.Equal([2, 0], outline.Select(static e => e.Open));
    }

    [Fact]
    public void AMistypedTaskBetweenTasksIsNotASection()
    {
        List<TodoOutlineEntry> outline = TodoOutline.Build(TodoParser.Parse("NEXT\n[ ] One\n[j] Typo box\n[ ] Two\n[X]---- no space\n[ ] Three\n"));

        Assert.Equal(["NEXT"], outline.Select(static e => e.Name));
        Assert.Equal([3], outline.Select(static e => e.Open));
    }

    [Fact]
    public void ATitleInBracketsIsStillASection()
    {
        List<TodoOutlineEntry> outline = TodoOutline.Build(TodoParser.Parse("[Draft] Q3 plans\n[ ] Budget\n"));

        Assert.Equal(["[Draft] Q3 plans"], outline.Select(static e => e.Name));
    }

    [Fact]
    public void ASheetWithoutSectionsHasNoOutline()
    {
        Assert.Empty(TodoOutline.Build(TodoParser.Parse("[ ] A\n[ ] B\n")));
    }

    [Fact]
    public void ASectionOfOnlyClosedTasksCountsThemApartFromTheOpenOnes()
    {
        List<TodoOutlineEntry> outline = TodoOutline.Build(TodoParser.Parse("# Todo\n[ ] A\n[x] B\n\n# Done\n[x] C\n[X] D\n[~] E"));

        Assert.Equal([1, 0], outline.Select(static e => e.Open));
        Assert.Equal([1, 3], outline.Select(static e => e.Closed));
    }

    [Theory]
    [InlineData("# Short term\n[ ] A\n\nFun stuff\n[ ] B\n\n# Done\n[x] C\n", "Short term")]
    [InlineData("# Done\n[x] C\n\n# Later\n[ ] A\n", "Later")]
    [InlineData("# Work\n[ ] A\n\n# Inbox\n[ ] B\n", "Inbox")]
    [InlineData("---\nset inbox = todo\n---\n# Short term\n[ ] A\n\n# Todo\n", "Todo")]
    [InlineData("---\nset inbox = todo\n---\n# Short term\n[ ] A\n", "todo")]
    [InlineData("[ ] A\n[ ] B\n", null)]
    public void ALineWithNoSectionPickedGoesToTheInboxElseTheFirstOpenSection(string text, string? expected)
    {
        TodoDocument doc = TodoParser.Parse(text);

        Assert.Equal(expected, TodoOutline.DefaultAddSection(doc, TodoOutline.Build(doc)));
    }

    [Fact]
    public void AddingByNameFindsATitleLineAndKeepsItsBlankLine()
    {
        TodoDocument doc = TodoParser.Parse("# Short term\n[ ] A\n\nFun stuff\n[ ] B\n\n# Done\n");

        (List<string> lines, int line) = TodoActions.AddTo(doc, "Fun stuff", " Milk ", new System.DateTime(2026, 12, 20));

        Assert.Equal(["# Short term", "[ ] A", "", "Fun stuff", "[ ] B", "[ ] Milk", "", "# Done"], lines.Take(8));
        Assert.Equal(5, line);
    }

    [Theory]
    [InlineData("# Short term\n[ ] A\n\nFun stuff\n[ ] B\n")]
    [InlineData("# Short term\n[ ] A\n## Later\n[ ] B\n")]
    public void AddingToAHeadingStaysAboveWhatFollowsUnderIt(string text)
    {
        TodoDocument doc = TodoParser.Parse(text);

        (List<string> lines, int line) = TodoActions.AddTo(doc, "Short term", "Milk", new System.DateTime(2026, 12, 20));

        Assert.Equal(2, line);
        Assert.Equal("[ ] Milk", lines[2]);
        Assert.Equal("[ ] Milk", TodoActions.QuickAdd(doc, "Milk", new System.DateTime(2026, 12, 20), 0)[2]);
    }

    [Fact]
    public void AddingToANameTheSheetLacksMakesTheHeading()
    {
        TodoDocument doc = TodoParser.Parse("---\nset inbox = todo\n---\n# Short term\n[ ] A\n");

        (List<string> lines, _) = TodoActions.AddTo(doc, TodoOutline.DefaultAddSection(doc, TodoOutline.Build(doc)), "Milk", new System.DateTime(2026, 12, 20));

        Assert.Equal("# todo", lines[^3]);
        Assert.Equal("[ ] Milk", lines[^2]);
    }
}
