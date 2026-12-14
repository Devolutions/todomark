namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using Xunit;

public sealed class TodoDraft07Tests
{
    [Theory]
    [InlineData("[ ] Mail mailto:bob@example.com", "mailto:bob@example.com")]
    [InlineData("[ ] Call tel:+15551234", "tel:+15551234")]
    [InlineData("[ ] Open rdm:entry/123", "rdm:entry/123")]
    public void SchemeOnlyLinksAreLinks(string line, string link)
    {
        TodoTask task = TodoParser.Parse(line).Tasks[0];
        Assert.Equal([link], task.Links.ConvertAll(static m => m.Value));
    }

    [Theory]
    [InlineData("[ ] note: call back")]
    [InlineData("[ ] ratio 3:4 today")]
    [InlineData("[ ] see http:/broken")]
    public void OtherWordsWithAColonAreText(string line)
    {
        Assert.Empty(TodoParser.Parse(line).Tasks[0].Links);
    }

    [Fact]
    public void CleanDayRemovesOnlyOldDayTags()
    {
        DateTime now = new(2027, 1, 12, 9, 0, 0);
        TodoDocument doc = TodoParser.Parse("---\nset clean-day = on\n---\n[ ] A @day=2027-01-10 @ops\n[ ] B @day=2027-01-12\n[ ] C");

        List<string>? lines = TodoCleanDay.Run(doc, now);

        Assert.NotNull(lines);
        Assert.Equal(["---", "set clean-day = on", "---", "[ ] A @ops", "[ ] B @day=2027-01-12", "[ ] C"], lines);
    }

    [Fact]
    public void CleanDayIsOffByDefault()
    {
        Assert.Null(TodoCleanDay.Run(TodoParser.Parse("[ ] A @day=2020-01-01"), new DateTime(2027, 1, 12)));
    }
}
