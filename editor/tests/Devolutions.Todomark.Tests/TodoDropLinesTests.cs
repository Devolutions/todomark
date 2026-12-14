namespace Devolutions.Todomark.Tests;

using System.Collections.Generic;
using Xunit;

public class TodoDropLinesTests
{
    private static (List<string> Lines, int Line) Drop(string text, int from, int to, int target, bool after) =>
        TodoEdits.DropLines(TodoParser.Parse(text), from, to, target, after);

    [Fact]
    public void AHeadingDroppedBeforeTheFirstTaskMovesAboveIt()
    {
        (List<string> lines, int line) = Drop("[ ] Test\n[ ] testt\n# AAA", 2, 3, 0, false);

        Assert.Equal(["# AAA", "[ ] Test", "[ ] testt"], lines);
        Assert.Equal(0, line);
    }

    [Fact]
    public void SeveralLinesMoveTogetherDown()
    {
        (List<string> lines, int line) = Drop("a\nb\nc\nd", 0, 2, 3, true);

        Assert.Equal(["c", "d", "a", "b"], lines);
        Assert.Equal(2, line);
    }

    [Fact]
    public void DroppedOnItselfNothingMoves()
    {
        (List<string> lines, int line) = Drop("a\nb\nc", 1, 2, 1, true);

        Assert.Equal(["a", "b", "c"], lines);
        Assert.Equal(1, line);
    }

    [Fact]
    public void ADropAmongATasksNotesLandsAfterTheTask()
    {
        (List<string> lines, _) = Drop("[ ] A\n    > note one\n    > note two\n[ ] B\n# H", 4, 5, 1, true);

        Assert.Equal(["[ ] A", "    > note one", "    > note two", "# H", "[ ] B"], lines);
    }

    [Fact]
    public void ADropBetweenSubtasksLandsAfterTheTask()
    {
        (List<string> lines, int line) = Drop("# H\n[ ] Parent\n    [ ] One\n    [ ] Two", 0, 1, 2, true);

        Assert.Equal(["[ ] Parent", "    [ ] One", "    [ ] Two", "# H"], lines);
        Assert.Equal(3, line);
    }

    [Fact]
    public void ADropBelowTheTaskAboveItsSubtasksStaysOutside()
    {
        (List<string> lines, _) = Drop("[ ] Parent\n    [ ] One\n    [ ] Two\n# H", 3, 4, 0, true);

        Assert.Equal(["[ ] Parent", "    [ ] One", "    [ ] Two", "# H"], lines);
    }

    [Fact]
    public void SubtaskLinesStillReorderInsideTheirTask()
    {
        (List<string> lines, _) = Drop("[ ] Parent\n    [ ] One\n    [ ] Two", 2, 3, 1, false);

        Assert.Equal(["[ ] Parent", "    [ ] Two", "    [ ] One"], lines);
    }
}
