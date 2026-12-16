namespace Devolutions.Todomark.Tests;

using System.Collections.Generic;
using System.Linq;
using Xunit;

public sealed class TodoPaletteSearchTests
{
    private static readonly TodoPaletteItem[] Items =
    [
        new(TodoPaletteKind.Section, "DEVEX"),
        new(TodoPaletteKind.Section, "DEVSEC"),
        new(TodoPaletteKind.Task, "DVLS OpSec console for investigation"),
        new(TodoPaletteKind.Task, "Split Devolutions.Protocol -> SSH .NET"),
        new(TodoPaletteKind.Task, "Use passwordmanager in devolutions"),
        new(TodoPaletteKind.Command, "Find and replace", Shortcut: "Ctrl+H"),
        new(TodoPaletteKind.Command, "Move this section to a new sheet"),
        new(TodoPaletteKind.Tag, "@urgent"),
    ];

    [Fact]
    public void WordStartsComeBeforeInsideMatchesAndFuzzyLast()
    {
        List<TodoPaletteMatch> matches = TodoPaletteSearch.Search(Items, "dev");

        // Sections hold the best match (a title that starts with it), so their group leads. The two word-start tasks tie,
        // and the shorter title goes first; the fuzzy one comes last.
        Assert.Equal(["DEVEX", "DEVSEC", "Use passwordmanager in devolutions", "Split Devolutions.Protocol -> SSH .NET", "DVLS OpSec console for investigation"], matches.Select(static m => m.Item.Title));
    }

    [Fact]
    public void EveryQueryWordMustMatchAWordStart()
    {
        int? both = TodoPaletteSearch.Score("Move this section to a new sheet", "new sh", out List<int> hits);

        Assert.True(both >= 300);
        // "new" starts at 23 and "sh" at 27 in "Move this section to a new sheet".
        Assert.Equal([23, 24, 25, 27, 28], hits);
    }

    [Fact]
    public void LettersOutOfOrderDoNotMatch()
    {
        Assert.Null(TodoPaletteSearch.Score("Find and replace", "zq", out _));
        Assert.Null(TodoPaletteSearch.Score("DEVEX", "xed", out _));
    }

    [Theory]
    [InlineData(">find", TodoPaletteKind.Command, "Find and replace")]
    [InlineData("#sec", TodoPaletteKind.Section, "DEVSEC")]
    [InlineData("@urg", TodoPaletteKind.Tag, "@urgent")]
    public void APrefixKeepsOneKind(string query, TodoPaletteKind kind, string first)
    {
        List<TodoPaletteMatch> matches = TodoPaletteSearch.Search(Items, query);

        Assert.All(matches, m => Assert.Equal(kind, m.Item.Kind));
        Assert.Equal(first, matches[0].Item.Title);
    }

    [Fact]
    public void ATagIsHighlightedAfterItsAt()
    {
        TodoPaletteMatch match = TodoPaletteSearch.Search(Items, "@urg").Single();

        Assert.Equal([1, 2, 3], match.Highlight);
    }

    [Fact]
    public void ACommandWinsWhenItMatchesBest()
    {
        List<TodoPaletteMatch> matches = TodoPaletteSearch.Search(Items, "find");

        Assert.Equal("Find and replace", matches[0].Item.Title);
    }

    [Fact]
    public void ResultsAreCappedPerKind()
    {
        IEnumerable<TodoPaletteItem> many = Enumerable.Range(0, 30).Select(static i => new TodoPaletteItem(TodoPaletteKind.Task, "Call " + i));

        Assert.Equal(20, TodoPaletteSearch.Search(many, "call").Count);
    }

    [Fact]
    public void APrefixAloneListsTheWholeKind()
    {
        IEnumerable<TodoPaletteItem> commands = Enumerable.Range(0, 25).Select(static i => new TodoPaletteItem(TodoPaletteKind.Command, "Command " + i));

        Assert.Equal(25, TodoPaletteSearch.Search(commands, ">").Count);
        Assert.Equal(8, TodoPaletteSearch.Search(commands, ">command").Count);
    }
}
