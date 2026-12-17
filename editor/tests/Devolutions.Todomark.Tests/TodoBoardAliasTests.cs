namespace Devolutions.Todomark.Tests;

using System.Linq;
using Xunit;

public class TodoBoardAliasTests
{
    [Fact]
    public void AnUpperCaseXTaskIsInTheDoneColumn()
    {
        TodoBoardLane lane = TodoBoard.Build(TodoParser.Parse("[ ] A\n[X] B\n[x] C")).Single();
        TodoBoardColumn done = lane.Columns.Single(static c => c.Status.Char == 'x');

        Assert.Equal(["B", "C"], done.Tasks.Select(static t => t.Title));
        Assert.DoesNotContain(lane.Columns, static c => c.Status.Char == 'X');
    }
}
