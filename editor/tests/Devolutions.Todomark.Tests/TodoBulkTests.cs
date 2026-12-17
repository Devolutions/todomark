namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using Xunit;

public sealed class TodoBulkTests
{
    private static readonly DateTime Now = new(2026, 12, 13, 9, 0, 0);

    private const string Sheet = "# Work\n[ ] Write the report @ops\n[ ] Review the build\nA note line\n[-] Ship it @@release\n";

    private static List<string>? Run(TodoBulkAction action, string value, params int[] lines) =>
        TodoBulk.Apply(TodoParser.Parse(Sheet), lines, action, value, "me", Now);

    [Fact]
    public void TagIsAddedOnceToEachTask()
    {
        List<string> lines = Run(TodoBulkAction.Tag, "ops", 1, 2)!;
        Assert.Equal("[ ] Write the report @ops", lines[1]);
        Assert.Equal("[ ] Review the build @ops", lines[2]);
    }

    [Fact]
    public void PersonAcceptsTheHashAndSkipsNonTasks()
    {
        List<string> lines = Run(TodoBulkAction.Person, "#ana", 2, 3)!;
        Assert.Equal("[ ] Review the build #ana", lines[2]);
        Assert.Equal("A note line", lines[3]);
    }

    [Fact]
    public void CategoryReplacesTheOldOne()
    {
        List<string> lines = Run(TodoBulkAction.Category, "infra", 1, 4)!;
        Assert.Equal("[ ] Write the report @ops @@infra", lines[1]);
        Assert.Equal("[-] Ship it @@infra", lines[4]);
    }

    [Fact]
    public void DueReadsTypedDates()
    {
        List<string> lines = Run(TodoBulkAction.Due, "2026-12-20", 1, 2)!;
        Assert.Equal("[ ] Write the report @ops -> 2026-12-20", lines[1]);
        Assert.Equal("[ ] Review the build -> 2026-12-20", lines[2]);
    }

    [Fact]
    public void UnreadableValuesChangeNothing()
    {
        Assert.Null(Run(TodoBulkAction.Due, "not a date at all", 1));
        Assert.Null(Run(TodoBulkAction.Tag, "!!!", 1));
        Assert.Null(Run(TodoBulkAction.Tag, "ops", 3));
    }

    [Fact]
    public void StatusChangesEveryTaskAndKeepsTheRest()
    {
        List<string> lines = Run(TodoBulkAction.Status, "-", 1, 2)!;
        Assert.StartsWith("[-] Write the report", lines[1]);
        Assert.StartsWith("[-] Review the build", lines[2]);
        Assert.Equal("A note line", lines[3]);
        Assert.Equal(6, lines.Count);
    }

    [Fact]
    public void UpdateWritesEachTaskOnItsOwnLine()
    {
        TodoDocument doc = TodoParser.Parse("# Work\n[ ] Write the report @ops #ana ~1h\n[ ] Review the build #ana #marc\nA note line\n");
        List<string> lines = TodoBulk.Update(doc, [1, 2, 3], _ => new TodoUpdateRequest { Estimate = "2H", RemovePeople = ["ana"], AddTags = ["review"] })!;
        Assert.Equal("[ ] Write the report @ops ~2h @review", lines[1]);
        Assert.Equal("[ ] Review the build #marc ~2h @review", lines[2]);
        Assert.Equal("A note line", lines[3]);
        Assert.Equal(doc.Lines.Count, lines.Count);
    }

    [Fact]
    public void UpdateRemovesAnEstimateInEitherFormAndRefusesABadOne()
    {
        TodoDocument doc = TodoParser.Parse("[ ] One ~1h\n[ ] Two @estimate=3d\n");
        List<string> cleared = TodoBulk.Update(doc, [0, 1], _ => new TodoUpdateRequest { Estimate = string.Empty })!;
        Assert.Equal("[ ] One", cleared[0]);
        Assert.Equal("[ ] Two", cleared[1]);
        Assert.Null(TodoBulk.Update(doc, [0], _ => new TodoUpdateRequest { Estimate = "soon" }));
    }

    [Fact]
    public void UpdateClearsACategoryInEitherForm()
    {
        TodoDocument doc = TodoParser.Parse("[ ] One @category=ops\n[ ] Two @@ops\n");
        List<string> cleared = TodoBulk.Update(doc, [0, 1], _ => new TodoUpdateRequest { Category = TodoUpdate.None })!;
        Assert.Equal("[ ] One", cleared[0]);
        Assert.Equal("[ ] Two", cleared[1]);
        Assert.Equal("[ ] One @@docs", TodoBulk.Update(doc, [0], _ => new TodoUpdateRequest { Category = "docs" })![0]);
    }

    [Fact]
    public void UpdateThatChangesNothingIsNull()
    {
        TodoDocument doc = TodoParser.Parse("[ ] One @@ops\n");
        Assert.Null(TodoBulk.Update(doc, [0], _ => new TodoUpdateRequest { Category = "ops" }));
    }
}
