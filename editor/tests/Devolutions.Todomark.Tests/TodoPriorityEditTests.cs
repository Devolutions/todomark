namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using Xunit;

public sealed class TodoPriorityEditTests
{
    [Theory]
    [InlineData("Call the ISP", 3, "Call the ISP !!!")]
    [InlineData("Call the ISP", 2, "Call the ISP !!")]
    [InlineData("Call the ISP", 1, "Call the ISP @priority=1")]
    [InlineData("Call !! the ISP", 3, "Call !!! the ISP")]
    [InlineData("Call !! the ISP @ops", 0, "Call the ISP @ops")]
    [InlineData("Call the ISP @priority=2", 3, "Call the ISP @priority=3")]
    [InlineData("Call the ISP @priority=2", 0, "Call the ISP")]
    [InlineData("Call the ISP !!", 1, "Call the ISP @priority=1")]
    [InlineData("Call the ISP", 0, "Call the ISP")]
    public void SetsReplacesOrRemoves(string text, int level, string expected)
    {
        Assert.Equal(expected, TodoEdits.SetPriority(text, level));
    }

    [Theory]
    [InlineData("Call the ISP", 1)]
    [InlineData("Call the ISP !!", 1)]
    [InlineData("Call !! the ISP", 1)]
    [InlineData("Call the ISP", 3)]
    public void TheParserReadsTheLevelWritten(string text, int level)
    {
        TodoDocument doc = TodoParser.Parse("[ ] " + TodoEdits.SetPriority(text, level) + "\n");
        Assert.Equal(level, doc.LineInfo[0].Task!.Priority);
    }

    [Fact]
    public void BulkSetsEveryTaskAndSkipsOtherLines()
    {
        TodoDocument doc = TodoParser.Parse("[ ] One\nA note\n[x] Two !\n");
        List<string> lines = TodoBulk.Apply(doc, [0, 1, 2], TodoBulkAction.Priority, "2", "me", DateTime.Now)!;
        Assert.Equal("[ ] One !!", lines[0]);
        Assert.Equal("A note", lines[1]);
        Assert.Equal("[x] Two ! !!", lines[2]);
    }

    [Fact]
    public void BulkRefusesAnUnknownLevel()
    {
        Assert.Null(TodoBulk.Apply(TodoParser.Parse("[ ] One\n"), [0], TodoBulkAction.Priority, "5", "me", DateTime.Now));
    }
}
