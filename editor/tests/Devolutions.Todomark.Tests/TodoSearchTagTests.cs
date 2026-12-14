namespace Devolutions.Todomark.Tests;

using System;
using System.Linq;
using Xunit;

public sealed class TodoSearchTagTests
{
    private static readonly DateTime Now = new(2026, 12, 13);

    private const string Sheet = "# Work\n[ ] Call the ISP @ops @billing=late\n[ ] Write the report @@home #ana\n[ ] Ship it @operations\n";

    private static string[] Find(string query, bool prefix = true)
    {
        TodoDocument doc = TodoParser.Parse(Sheet);
        Func<TodoTask, bool> match = TodoViews.CompileQuery(query, Now, prefixNames: prefix);
        return [.. doc.Tasks.Where(match).Select(static t => t.Title)];
    }

    [Theory]
    [InlineData("@ops", "Call the ISP")]
    [InlineData("@OPS", "Call the ISP")]
    [InlineData("@billing", "Call the ISP")]
    [InlineData("@@home", "Write the report")]
    [InlineData("#ana", "Write the report")]
    [InlineData("@operations", "Ship it")]
    public void ExactNamesFindTheirTask(string query, string title) => Assert.Equal([title], Find(query));

    [Fact]
    public void PartialTagWhileTypingFindsEveryTagStartingSo() => Assert.Equal(["Call the ISP", "Ship it"], Find("@op"));

    [Fact]
    public void SavedViewsKeepExactNames() => Assert.Empty(Find("@op", prefix: false));

    [Fact]
    public void PlainWordFindsTheTagToo() => Assert.Contains("Call the ISP", Find("billing"));
}
