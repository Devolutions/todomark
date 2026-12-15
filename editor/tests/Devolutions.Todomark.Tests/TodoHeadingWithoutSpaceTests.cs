namespace Devolutions.Todomark.Tests;

using System.Linq;
using Xunit;

public sealed class TodoHeadingWithoutSpaceTests
{
    [Fact]
    public void AHashRightBeforeTheTextIsAHeading()
    {
        TodoDocument doc = TodoParser.Parse("#NEXT\n[ ] Call Bob\n##Later on\n[ ] Lunch\n");

        Assert.Equal(["NEXT", "Later on"], doc.Sections.Select(static s => s.Name));
        Assert.Equal([1, 2], doc.Sections.Select(static s => s.Level));
        Assert.Equal("NEXT", doc.Tasks[0].Section?.Name);
        Assert.Equal("Later on", doc.Tasks[1].Section?.Name);
    }

    [Theory]
    [InlineData("#######Seven")]
    [InlineData("#")]
    [InlineData("  #indented")]
    public void OtherHashLinesStayText(string line)
    {
        Assert.Empty(TodoParser.Parse(line + "\n[ ] Task\n").Sections);
    }

    [Fact]
    public void APersonInsideATaskIsStillAPerson()
    {
        TodoDocument doc = TodoParser.Parse("[ ] Ask #marc\n");

        Assert.Empty(doc.Sections);
        Assert.Single(doc.Tasks);
    }
}
