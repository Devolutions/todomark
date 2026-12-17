namespace Devolutions.Todomark.Tests;

using System.Collections.Generic;
using System.Linq;
using Xunit;

public class TodoMoveNextToTests
{
    private static List<string>? Move(string text, string task, string target, bool after)
    {
        TodoDocument doc = TodoParser.Parse(text);
        TodoTask a = doc.AllTasks().First(t => t.Title == task);
        TodoTask b = doc.AllTasks().First(t => t.Title == target);
        return TodoUpdate.MoveNextTo(doc.Lines, a, b, after);
    }

    [Fact]
    public void ATaskGoesAboveAnotherWithItsSubtasks()
    {
        List<string>? lines = Move("[ ] A\n    [ ] A1\n[ ] B\n[ ] C", "C", "A", false);

        Assert.Equal(["[ ] C", "[ ] A", "    [ ] A1", "[ ] B"], lines);
    }

    [Fact]
    public void ATaskGoesBelowAnotherTakingItsSubtasksAlong()
    {
        List<string>? lines = Move("[ ] A\n    [ ] A1\n    > note\n[ ] B\n[ ] C", "A", "B", true);

        Assert.Equal(["[ ] B", "[ ] A", "    [ ] A1", "    > note", "[ ] C"], lines);
    }

    [Fact]
    public void ATaskTakesTheSectionOfTheOneItLandsNextTo()
    {
        List<string>? lines = Move("# One\n[ ] A\n# Two\n[ ] B", "A", "B", true);

        Assert.Equal(["# One", "# Two", "[ ] B", "[ ] A"], lines);
    }

    [Fact]
    public void ASubtaskOrTheSameTaskChangesNothing()
    {
        Assert.Null(Move("[ ] A\n    [ ] A1\n[ ] B", "A1", "B", false));
        Assert.Null(Move("[ ] A\n[ ] B", "A", "A", true));
    }

    [Fact]
    public void AnIndentedTaskTakesTheIndentOfTheOneItLandsNextTo()
    {
        List<string>? lines = Move("[ ] A\n\n    [ ] B\n[ ] C", "C", "B", true);

        Assert.Equal(["[ ] A", "", "    [ ] B", "    [ ] C"], lines);
    }

    [Fact]
    public void ATaskIndentedAfterABlankLineStaysATopLevelTaskWhenMoved()
    {
        Assert.Equal(["[ ] A", "[ ] B", ""], Move("[ ] A\n\n    [ ] B", "B", "A", true));
    }
}
