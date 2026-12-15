namespace Devolutions.Todomark.Tests;

using System;
using Devolutions.Todomark.Import;
using Xunit;

public sealed class TodoUrlsAndBracesTests
{
    [Theory]
    [InlineData("https://forum.devolutions.net/topics/51648/custom-entry", "forum · custom entry")]
    [InlineData("https://forum.devolutions.net/topics/52415/restore-connections-with-their-last-status-connected-disconnected#227216", "forum · restore connections with their…")]
    [InlineData("https://forum.devolutions.net/messages.aspx?TopicID=27252&MessageID=101257#post101257", "forum · topic 27252")]
    [InlineData("https://devolutions.atlassian.net/browse/RDMW-14377", "RDMW-14377")]
    [InlineData("https://devolutions.atlassian.net/browse/RDMW-24624?atlOrigin=eyJpIjoiNmY3&issueKey=RDMW-24624&subProduct=jira-software", "RDMW-24624")]
    [InlineData("https://www.beyondtrust.com/demo-videos", "beyondtrust · demo videos")]
    [InlineData("https://github.com/owner/repo/issues/12", "owner/repo#12")]
    [InlineData("https://example.com/", "example")]
    [InlineData("mailto:bob@example.com", "mailto:bob@example.com")]
    public void ShortLabel(string url, string expected)
    {
        Assert.Equal(expected, TodoUrls.ShortLabel(url));
    }

    // Badges are kept: turning them into tags or categories is a choice made from the menu, not a paste side effect.
    [Fact]
    public void PasteOfTodomarkWithBadgesStaysAsIs()
    {
        Assert.Null(TodoPasteConverter.Convert("NEXT\r\n[ ] {Connection} IP list\r\n[X] Local stats\r\n", new DateTime(2027, 1, 11)));
    }

    [Fact]
    public void PasteOfPlainTodomarkStaysAsIs()
    {
        Assert.Null(TodoPasteConverter.Convert("[ ] Call Bob\n[x] Done\n", new DateTime(2027, 1, 11)));
    }
}
