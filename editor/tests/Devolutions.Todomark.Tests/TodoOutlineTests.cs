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
}
