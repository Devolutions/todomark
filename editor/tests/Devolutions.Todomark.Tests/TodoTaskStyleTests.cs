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
    public void AColourKeyAddsTheColourBesideTheOthersAndTheSameKeyRemovesIt()
    {
        TodoDocument doc = TodoParser.Parse("[ ] A @color=red\n[ ] B\n");
        List<string> both = TodoBulk.Apply(doc, [0, 1], TodoBulkAction.Color, "green", "me", Now)!;
        Assert.Equal("[ ] A @color=red @color=green", both[0]);
        Assert.Equal("[ ] B @color=green", both[1]);
        Assert.Equal(["red", "green"], TodoTaskStyle.ColorsOf(First(both[0] + "\n")));

        List<string> off = TodoBulk.Apply(TodoParser.Parse(both, "\n"), [0, 1], TodoBulkAction.Color, "green", "me", Now)!;
        Assert.Equal("[ ] A @color=red", off[0]);
        Assert.Equal("[ ] B", off[1]);

        Assert.Equal("[ ] A", TodoBulk.Apply(TodoParser.Parse(both, "\n"), [0], TodoBulkAction.Color, "none", "me", Now)![0]);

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

    [Fact]
    public void AnOrdinaryTagOfThatNameAndTheRestOfTheLineAreLeftAlone()
    {
        TodoDocument doc = TodoParser.Parse("[ ] Fix `a  b` @color=pink @note=\"x  y\" @progress=half\n");
        Assert.Equal("[ ] Fix `a  b` @color=pink @note=\"x  y\" @progress=half @color=green", TodoBulk.Apply(doc, [0], TodoBulkAction.Color, "green", "me", Now)![0]);
        Assert.Equal(doc.Lines[0], TodoBulk.Apply(doc, [0], TodoBulkAction.Color, "none", "me", Now)![0]);
        Assert.Equal(doc.Lines[0], TodoBulk.Apply(doc, [0], TodoBulkAction.Progress, "none", "me", Now)![0]);

        TodoDocument both = TodoParser.Parse("[ ] A @color=pink @color=red  two  spaces\n");
        Assert.Equal("[ ] A @color=pink @color=red  two  spaces @color=blue", TodoBulk.Apply(both, [0], TodoBulkAction.Color, "blue", "me", Now)![0]);
        Assert.Equal("[ ] A @color=pink  two  spaces", TodoBulk.Apply(both, [0], TodoBulkAction.Color, "none", "me", Now)![0]);
    }

    [Fact]
    public void ARecurringTaskKeepsAProgressTagThatIsNotAPercent()
    {
        TodoDocument doc = TodoParser.Parse("[ ] Report -> 2026-12-16 @every=week @progress=half\n");
        List<string> lines = TodoPlanning.CloseTask(doc.Lines, TodoEdits.AllTasks(doc).First(), 'x', "me", Now);
        Assert.Contains("@progress=half", lines[0]);
    }

    [Fact]
    public void APersonIsPutOnOrTakenOffEveryTaskInEitherForm()
    {
        TodoDocument doc = TodoParser.Parse("[ ] A #me\n[ ] B @who=me #ana\n[ ] C\n");
        Assert.Equal(["[ ] A", "[ ] B #ana", "[ ] C"], TodoBulk.SetPerson(doc, [0, 1, 2], "me", false)!.Take(3));
        Assert.Equal(["[ ] A #me", "[ ] B @who=me #ana", "[ ] C #me"], TodoBulk.SetPerson(doc, [0, 1, 2], "me", true)!.Take(3));
        (List<string> updated, _) = TodoUpdate.Apply(doc, TodoEdits.AllTasks(doc).ElementAt(1), new TodoUpdateRequest { RemovePeople = ["me"] });
        Assert.Equal("[ ] B #ana", updated[1]);
    }

    [Fact]
    public void DoneUsesAClosedStatusWhenXWasGivenAnotherKind()
    {
        Assert.Equal('x', TodoActions.DoneChar(TodoParser.Parse("[ ] A\n")));
        Assert.Equal('~', TodoActions.DoneChar(TodoParser.Parse("---\nstatus x reviewing active\nstatus X checking active\n---\n[ ] A\n")));
    }
}
