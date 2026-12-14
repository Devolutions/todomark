namespace Devolutions.Todomark.Tests;

using Xunit;

public sealed class TodoHeaderEditsTests
{
    [Fact]
    public void AddViewCreatesAHeaderWhenThereIsNone()
    {
        TodoDocument doc = TodoParser.Parse("# Work\n[ ] One @ops\n");
        string text = string.Join("\n", TodoHeaderEdits.AddView(doc, "@ops", "@ops")!);
        Assert.Equal("---\nview @ops = @ops\n---\n# Work\n[ ] One @ops\n", text);
        Assert.Equal("@ops", Assert.Single(TodoParser.Parse(text).Header.Views).Query);
    }

    [Fact]
    public void AddViewGoesAtTheEndOfTheHeaderAndRefusesADuplicate()
    {
        TodoDocument doc = TodoParser.Parse("---\nset inbox = Inbox\n---\n[ ] One\n");
        string text = string.Join("\n", TodoHeaderEdits.AddView(doc, "Ops", "@ops")!);
        Assert.Equal("---\nset inbox = Inbox\nview Ops = @ops\n---\n[ ] One\n", text);
        Assert.Null(TodoHeaderEdits.AddView(TodoParser.Parse(text), "ops", "@x"));
    }

    [Fact]
    public void RemoveViewTakesOutOnlyThatLine()
    {
        TodoDocument doc = TodoParser.Parse("---\nview A = @a\nview B = @b\n---\n[ ] One\n");
        Assert.Equal("---\nview B = @b\n---\n[ ] One\n", string.Join("\n", TodoHeaderEdits.RemoveView(doc, "A")!));
        Assert.Null(TodoHeaderEdits.RemoveView(doc, "C"));
    }

    [Fact]
    public void RemovingTheLastViewRemovesTheEmptyHeader()
    {
        const string Original = "# Work\n[ ] One\n";
        string pinned = string.Join("\n", TodoHeaderEdits.AddView(TodoParser.Parse(Original), "x", "x")!);
        Assert.Equal(Original, string.Join("\n", TodoHeaderEdits.RemoveView(TodoParser.Parse(pinned), "x")!));
    }
}
