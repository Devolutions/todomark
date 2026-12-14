namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using Xunit;

public sealed class TodoSelectionHeadingTests
{
    private static readonly DateTime Now = new(2026, 12, 13);

    [Fact]
    public void PlainLineOffersHeading()
    {
        TodoDocument doc = TodoParser.Parse("Groceries\n[ ] milk\n");
        Assert.Contains(TodoSelectionAction.Heading, TodoSelection.Available(doc, 0, 0, 9, 0, Now));
    }

    [Fact]
    public void TaskLineDoesNotOfferHeading()
    {
        TodoDocument doc = TodoParser.Parse("[ ] milk and bread\n");
        Assert.DoesNotContain(TodoSelectionAction.Heading, TodoSelection.Available(doc, 0, 4, 8, 0, Now));
    }

    [Fact]
    public void HeadingDropsBulletAndColonAndLeavesTasks()
    {
        TodoDocument doc = TodoParser.Parse("- Fun stuff:\n[ ] milk\nWork\n\n");
        List<string> lines = TodoSelection.Apply(doc, TodoSelectionAction.Heading, 0, 0, 0, 3, Now);
        Assert.Equal(["# Fun stuff", "[ ] milk", "# Work", "", ""], lines);
    }

    [Fact]
    public void MultiLineSelectionOffersBoth()
    {
        TodoDocument doc = TodoParser.Parse("Fun\nWork\n");
        IReadOnlyList<TodoSelectionAction> actions = TodoSelection.Available(doc, 0, 0, 4, 1, Now);
        Assert.Equal([TodoSelectionAction.Tasks, TodoSelectionAction.Heading], actions);
    }
}
