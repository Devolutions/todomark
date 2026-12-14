namespace Devolutions.Todomark.Tests;

using System.Collections.Generic;
using Xunit;

public sealed class TodoSortTests
{
    private const string Sheet = "# Work\n[x] Old\n[ ] Low -> 2027-03\n    > note stays with Low\n[-] Busy !!\n[ ] Urgent !!! -> 2027-01-10\n\n[ ] After the blank\n# Next\n[ ] Other section";

    private static List<string> Sorted(TodoSortKey key, int line = 2) => TodoSort.Sort(TodoParser.Parse(Sheet), line, key);

    [Fact]
    public void StatusPutsDoingFirstAndDoneLastKeepingChildLines()
    {
        Assert.Equal(
            ["# Work", "[-] Busy !!", "[ ] Low -> 2027-03", "    > note stays with Low", "[ ] Urgent !!! -> 2027-01-10", "[x] Old", "", "[ ] After the blank", "# Next", "[ ] Other section"],
            Sorted(TodoSortKey.Status));
    }

    [Fact]
    public void PriorityHighestFirst()
    {
        Assert.Equal("[ ] Urgent !!! -> 2027-01-10", Sorted(TodoSortKey.Priority)[1]);
        Assert.Equal("[-] Busy !!", Sorted(TodoSortKey.Priority)[2]);
    }

    [Fact]
    public void DueEarliestFirstUndatedAndClosedLast()
    {
        List<string> lines = Sorted(TodoSortKey.Due);
        Assert.Equal("[ ] Urgent !!! -> 2027-01-10", lines[1]);
        Assert.Equal("[ ] Low -> 2027-03", lines[2]);
    }

    [Fact]
    public void BlankLineEndsTheRun()
    {
        Assert.Equal(4, TodoSort.RunAt(TodoParser.Parse(Sheet), 2)!.Value.Count);
        Assert.Null(TodoSort.RunAt(TodoParser.Parse(Sheet), 7));
    }
}

public sealed class TodoDropTests
{
    private const string Sheet = "# Work\n[ ] A\n    [ ] A1\n[ ] B\n\n# Later\n[ ] C";

    private static List<string> Drop(int from, int target, bool after)
    {
        TodoDocument doc = TodoParser.Parse(Sheet);
        return TodoEdits.DropBlock(doc, doc.LineInfo[from].Task!, target, after).Lines;
    }

    [Fact]
    public void BelowATaskMovesTheWholeBlock() => Assert.Equal(["# Work", "[ ] B", "[ ] A", "    [ ] A1", "", "# Later", "[ ] C"], Drop(1, 3, true));

    [Fact]
    public void JustAboveTheNextTaskStaysPut() => Assert.Equal(Sheet.Split('\n'), Drop(1, 3, false));

    [Fact]
    public void IntoAnotherSection() => Assert.Equal(["# Work", "[ ] B", "", "# Later", "[ ] C", "[ ] A", "    [ ] A1"], Drop(1, 6, true));

    [Fact]
    public void OnAHeadingGoesFirstInIt() => Assert.Equal(["# Work", "[ ] A", "    [ ] A1", "", "# Later", "[ ] B", "[ ] C"], Drop(3, 5, false));

    [Fact]
    public void SubtaskBesideATopLevelTaskLosesItsIndent() => Assert.Equal(["# Work", "[ ] A", "[ ] B", "[ ] A1", "", "# Later", "[ ] C"], Drop(2, 3, true));

    [Fact]
    public void TaskBesideASubtaskTakesItsIndent() => Assert.Equal(["# Work", "[ ] A", "    [ ] A1", "    [ ] B", "", "# Later", "[ ] C"], Drop(3, 2, true));

    [Fact]
    public void OntoItselfDoesNothing() => Assert.Equal(Sheet.Split('\n'), Drop(1, 2, false));
}

public sealed class TodoSortSubtaskTests
{
    [Fact]
    public void SubtasksSortAmongThemselves()
    {
        TodoDocument doc = TodoParser.Parse("[ ] Parent\n    [x] Done one\n    [ ] Open one\n[ ] Next");
        Assert.Equal(["[ ] Parent", "    [ ] Open one", "    [x] Done one", "[ ] Next"], TodoSort.Sort(doc, 1, TodoSortKey.Status));
    }
}
