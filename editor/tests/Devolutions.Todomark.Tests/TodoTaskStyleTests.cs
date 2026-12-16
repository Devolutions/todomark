namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

public sealed class TodoTaskStyleTests
{
    private static readonly DateTime Now = new(2026, 12, 16, 9, 0, 0);

    private static TodoTask First(string sheet) => TodoEdits.AllTasks(TodoParser.Parse(sheet)).First();

    [Theory]
    [InlineData("color", "green", true)]
    [InlineData("color", "Blue", true)]
    [InlineData("color", "pink", false)]
    [InlineData("color", "", false)]
    [InlineData("progress", "40%", true)]
    [InlineData("progress", "40", true)]
    [InlineData("progress", "0", true)]
    [InlineData("progress", "100%", true)]
    [InlineData("progress", "101", false)]
    [InlineData("progress", "-5", false)]
    [InlineData("progress", "4.5", false)]
    [InlineData("progress", "%", false)]
    [InlineData("progress", "half", false)]
    public void AColourOrAProgressIsValidOnlyInItsOwnForm(string name, string value, bool valid)
    {
        Assert.Equal(valid, TodoPlanning.IsValidReservedValue(name, value));
    }

    [Fact]
    public void TheColourIsReadWithoutCaseAndAnUnknownOneIsNoColour()
    {
        Assert.Equal("green", TodoTaskStyle.Color(First("[ ] A @color=Green\n")));
        Assert.Null(TodoTaskStyle.Color(First("[ ] A @color=pink\n")));
        Assert.Null(TodoTaskStyle.Color(First("[ ] A @color\n")));
    }

    [Fact]
    public void TheWrittenProgressWinsOverTheSubtasks()
    {
        Assert.Equal(40, TodoTaskStyle.ShownProgress(First("[ ] A @progress=40%\n    [x] one\n    [x] two\n")));
        Assert.Equal(67, TodoTaskStyle.ShownProgress(First("[ ] A\n    [x] one\n    [~] two\n    [ ] three\n")));
        Assert.Null(TodoTaskStyle.ShownProgress(First("[ ] A\n")));
        Assert.Null(TodoTaskStyle.Progress(First("[ ] A @progress=150\n")));
    }

    [Fact]
    public void AColourKeyReplacesTheColourAndTheSameKeyRemovesIt()
    {
        TodoDocument doc = TodoParser.Parse("[ ] A @color=red\n[ ] B\n");
        List<string> both = TodoBulk.Apply(doc, [0, 1], TodoBulkAction.Color, "green", "me", Now)!;
        Assert.Equal("[ ] A @color=green", both[0]);
        Assert.Equal("[ ] B @color=green", both[1]);

        List<string> off = TodoBulk.Apply(TodoParser.Parse(both, "\n"), [0, 1], TodoBulkAction.Color, "green", "me", Now)!;
        Assert.Equal("[ ] A", off[0]);
        Assert.Equal("[ ] B", off[1]);

        Assert.Null(TodoBulk.Apply(doc, [0], TodoBulkAction.Color, "pink", "me", Now));
        Assert.Equal("[ ] A", TodoBulk.Apply(doc, [0], TodoBulkAction.Color, "none", "me", Now)![0]);
    }

    [Fact]
    public void ProgressIsWrittenWithThePercentSign()
    {
        TodoDocument doc = TodoParser.Parse("[ ] A ->2027-01-05\n");
        List<string> set = TodoBulk.Apply(doc, [0], TodoBulkAction.Progress, "50", "me", Now)!;
        Assert.Equal("[ ] A ->2027-01-05 @progress=50%", set[0]);
        Assert.Equal("[ ] A ->2027-01-05", TodoBulk.Apply(TodoParser.Parse(set, "\n"), [0], TodoBulkAction.Progress, "none", "me", Now)![0]);
        Assert.Null(TodoBulk.Apply(doc, [0], TodoBulkAction.Progress, "lots", "me", Now));
    }

    [Fact]
    public void ARecurringTaskStartsAgainWithoutItsProgress()
    {
        TodoDocument doc = TodoParser.Parse("[ ] Report -> 2026-12-16 @every=week @progress=80% @color=blue\n");
        List<string> lines = TodoPlanning.CloseTask(doc.Lines, TodoEdits.AllTasks(doc).First(), 'x', "me", Now);
        Assert.StartsWith("[ ] Report -> 2026-12-23 @every=week @color=blue", lines[0]);
        Assert.DoesNotContain("@progress", lines[0]);
    }
}
