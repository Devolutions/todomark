namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using System.Linq;

public class TodoParserTests
{
    private static readonly DateTime Now = new(2026, 12, 13, 9, 0, 0);

    [Fact]
    public void ParsesEveryMarkerOfDraft03()
    {
        TodoDocument doc = TodoParser.Parse("[ ] Patch SQL01 <- 2026-12-15 -> 2026-12-18 ~2h ~30m !! << ^backup @@ops #marc @day=today https://x.test/a\n    ticket:: RDMW-1234\n    some description");
        TodoTask task = doc.Tasks.Single();

        Assert.Equal("Patch SQL01", task.Title);
        Assert.Equal("2026-12-15", task.Start);
        Assert.Equal("2026-12-18", task.Due);
        Assert.Equal(150, task.Estimate);
        Assert.Equal(2, task.Priority);
        Assert.Equal(["backup"], task.After);
        Assert.Equal("ops", task.Category);
        Assert.Equal("marc", task.People.Single().Name);
        Assert.Equal("today", task.Tags.Single().Value);
        Assert.Equal("https://x.test/a", task.Links.Single().Value);
        Assert.Equal(new TodoProperty(1, "ticket", "RDMW-1234"), task.Properties.Single());
        Assert.Equal("some description", task.Description.Single().Text);
        Assert.Equal(3, task.End);
    }

    [Theory]
    [InlineData("a << b and ~ 3h and x~2h")]
    [InlineData("email me@example.com")]
    [InlineData("issue#12 and a!b")]
    public void PlainTextStaysText(string text)
    {
        TodoTask task = TodoParser.Parse("[ ] " + text).Tasks.Single();

        Assert.Empty(task.Markers);
        Assert.Equal(0, task.Estimate);
        Assert.Equal(text, task.Title);
    }

    [Fact]
    public void ReadsHeaderStatusesAliasesSectionsAndChildren()
    {
        TodoDocument doc = TodoParser.Parse(TodoSample.Create(Now));
        List<TodoTask> all = doc.AllTasks().ToList();

        Assert.Equal(TodoStatusKind.Active, all.Single(static t => t.Char == '%').Status.Kind);
        Assert.Equal("testing", all.Single(static t => t.Char == '%').Status.Name);
        Assert.True(all.Single(static t => t.Char == 'X').IsClosed);
        Assert.Equal(["This week", "Later", "Inbox"], doc.Sections.Select(static s => s.Name));
        Assert.Equal(2, doc.SavedViewsCount());
        TodoTask parent = all.Single(static t => t.Char == '?');
        Assert.Equal(2, parent.Children.Count);
        Assert.Single(parent.Notes);
        Assert.Equal("assistant", parent.Notes[0].Who);
        Assert.Equal("Later", all.Single(static t => t.Id == "copy").Section!.Name);
    }

    [Theory]
    [InlineData("a\nb\n")]
    [InlineData("a\r\nb\r\n\r\n")]
    [InlineData("---\nstatus % testing\n---\n# X\n[ ] one\n\tdesc\n")]
    public void RoundTripsByteForByte(string text)
    {
        Assert.Equal(text, TodoParser.Parse(text).Text);
    }

    [Fact]
    public void SampleRoundTrips()
    {
        string sample = TodoSample.Create(Now);
        Assert.Equal(sample, TodoParser.Parse(sample).Text);
    }

    [Fact]
    public void EditsTouchOnlyTheirLine()
    {
        TodoDocument doc = TodoParser.Parse("# A\n  [ ] one @x\n[ ] two");
        List<string> lines = TodoEdits.SetStatus(doc.Lines, 1, 'x');

        Assert.Equal("  [x] one @x", lines[1]);
        Assert.Equal(doc.Lines[0], lines[0]);
        Assert.Equal(doc.Lines[2], lines[2]);
        Assert.Equal("  [x] renamed", TodoEdits.SetText(lines, 1, "renamed")[1]);
    }

    [Fact]
    public void MoveBlockMovesATaskWithItsChildren()
    {
        List<string> lines = TodoEdits.MoveBlock(["[ ] a", "    > note", "[ ] b"], 0, 2, 3);

        Assert.Equal(["[ ] b", "[ ] a", "    > note"], lines);
    }

    [Fact]
    public void AddTaskGoesAtTheEndOfItsSection()
    {
        TodoDocument doc = TodoParser.Parse("# A\n[ ] a\n\n# B\n[ ] b\n");
        List<string> lines = TodoEdits.AddTask(doc, doc.Sections[0], "new");

        Assert.Equal("[ ] new", lines[2]);
    }
}

internal static class TodoDocumentTestExtensions
{
    public static int SavedViewsCount(this TodoDocument doc) => TodoViews.SavedViews(doc.Header).Count;
}
