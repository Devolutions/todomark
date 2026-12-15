namespace Devolutions.Todomark.Tests;

using System;
using System.Linq;
using Xunit;

public sealed class TodoWalkthroughTests
{
    private static readonly DateTime Now = new(2027, 1, 12, 9, 0, 0);

    private static TodoDocument Doc() => TodoParser.Parse(TodoWalkthrough.Create(Now));

    private static TodoTask Task(TodoDocument doc, string start) => doc.Tasks.Single(t => t.Title.StartsWith(start, StringComparison.Ordinal));

    [Fact]
    public void EveryChapterIsAHeadingAndOnlyTheLabelLineIsATitle()
    {
        TodoDocument doc = Doc();

        Assert.Equal(12, doc.Sections.Count);
        Assert.Equal("Welcome", doc.Sections[0].Name);
        Assert.Equal(["Done", "Inbox"], doc.Sections.TakeLast(2).Select(static s => s.Name));
        Assert.Equal(["A line right above tasks labels them, like a small heading:"], doc.Tasks.Select(static t => t.TitleGroup?.Name).OfType<string>().Distinct());
    }

    [Fact]
    public void TheExamplesReadAsTheirTextSays()
    {
        TodoDocument doc = Doc();

        Assert.Equal("testing", Task(doc, "Testing:").Status.Name);
        Assert.Equal("home", Task(doc, "Buy paint").Category);
        Assert.Equal(30, Task(doc, "Buy paint").Estimate);
        Assert.Equal(3, Task(doc, "Renew the domain").Priority);
        Assert.Equal("2027-01-11", Task(doc, "Late:").Due);
        Assert.Equal(["laptop"], Task(doc, "Set up the new laptop").After);
        Assert.Equal(3, Task(doc, "Write the release notes").Children.Count);
        Assert.Single(Task(doc, "Write the release notes").Notes);
        Assert.Equal("Explain the @Inject annotation", Task(doc, "Explain the").Title);
        Assert.True(Task(doc, "Read the welcome").IsClosed);
        Assert.Equal("bottom", doc.Header.Settings["done"]);
    }

    [Fact]
    public void TheHeadingLinksPointToHeadingsThatExist()
    {
        TodoDocument doc = Doc();

        Assert.Contains(doc.Sections, static s => s.Name == "3. Dates");
        Assert.Contains(doc.Sections, static s => s.Name == "Done");
    }
}
