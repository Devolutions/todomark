namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using System.Linq;

public sealed class TodoCompletionTests
{
    private static readonly DateTime Now = new(2026, 12, 14, 10, 0, 0); // a Monday

    private static readonly TodoDocument Doc = TodoParser.Parse("# Work\n[ ] A @@ops #ana @waiting\n[ ] B @@ops #anton\n[ ] C @@office @env=prod\n");

    private static List<string> Labels(string line) => TodoCompletion.Suggest(Doc, line, line.Length, Now)?.Items.Select(static i => i.Insert).ToList() ?? [];

    [Fact]
    public void CategoriesMostUsedFirst() => Assert.Equal(["@@ops", "@@office"], Labels("[ ] New @@o"));

    [Fact]
    public void TagsThenPlanningTags()
    {
        List<string> items = Labels("[ ] New @");
        Assert.Equal("@env", items[0]);
        Assert.Contains("@waiting", items);
        Assert.Contains("@every=", items);
    }

    [Fact]
    public void People() => Assert.Equal(["#ana", "#anton"], Labels("[ ] New #an"));

    [Fact]
    public void HeadingHashIsNotAPerson() => Assert.Empty(Labels("#"));

    [Fact]
    public void DatesAfterTheArrow()
    {
        (int start, IReadOnlyList<TodoSuggestion> items) = TodoCompletion.Suggest(Doc, "[ ] New -> fri", 14, Now)!.Value;
        Assert.Equal(11, start);
        Assert.Equal("2026-12-18", items.Single().Insert);
    }

    [Fact]
    public void PlainWordsOfferNothing() => Assert.Empty(Labels("[ ] New wor"));
}

public sealed class TodoSelectionTests
{
    private static readonly DateTime Now = new(2026, 12, 14, 10, 0, 0);

    private static string Apply(string line, string selected, TodoSelectionAction action)
    {
        int start = line.IndexOf(selected, StringComparison.Ordinal);
        return TodoSelection.Apply(TodoParser.Parse(line), action, 0, start, start + selected.Length, 0, Now)[0];
    }

    [Fact]
    public void WordsBecomeCategoryAtTheEnd() =>
        Assert.Equal("[ ] counters - https://x.com/a @@ad-console", Apply("[ ] AD Console counters - https://x.com/a", "AD Console", TodoSelectionAction.Category));

    [Fact]
    public void CategoryReplacesTheOldOne() =>
        Assert.Equal("[ ] Fix it @@work", Apply("[ ] Fix it work @@ops", "work", TodoSelectionAction.Category));

    [Fact]
    public void ALineWithoutASpaceAfterTheBoxKeepsItsFirstLetter() =>
        Assert.Equal("[ ] Fix it @@work", Apply("[ ]Fix it work", "work", TodoSelectionAction.Category));

    [Fact]
    public void LinkOnALineWithoutASpaceKeepsTheTaskATask() =>
        Assert.Equal("[ ] [[Sent]]", Apply("[ ]Sent", "Sent", TodoSelectionAction.Link));

    [Fact]
    public void TagAndPersonStayInPlace()
    {
        Assert.Equal("[ ] Call @vendor about it", Apply("[ ] Call vendor about it", "vendor", TodoSelectionAction.Tag));
        Assert.Equal("[ ] Ask #marc today", Apply("[ ] Ask Marc today", "Marc", TodoSelectionAction.Person));
    }

    [Fact]
    public void DatePhraseBecomesDue() =>
        Assert.Equal("[ ] Ship the build -> 2026-12-18", Apply("[ ] Ship the build friday", "friday", TodoSelectionAction.Due));

    [Fact]
    public void LiteralWrapsInBackticks() =>
        Assert.Equal("[ ] Add the `@Inject` note", Apply("[ ] Add the @Inject note", "@Inject", TodoSelectionAction.Literal));

    [Fact]
    public void WordsBecomeASubtask()
    {
        TodoDocument doc = TodoParser.Parse("[ ] Release, then tell sales\n    > note");
        List<string> lines = TodoSelection.Apply(doc, TodoSelectionAction.Subtask, 0, 13, 28, 0, Now);
        Assert.Equal(["[ ] Release,", "    [ ] then tell sales", "    > note"], lines);
    }

    [Fact]
    public void LinesBecomeTasks()
    {
        TodoDocument doc = TodoParser.Parse("Groceries\n- milk\n- eggs\n[ ] bread");
        Assert.Equal(["# Groceries", "[ ] milk", "[ ] eggs", "[ ] bread"], TodoSelection.Apply(doc, TodoSelectionAction.Tasks, 0, 0, 3, 3, Now));
    }

    [Fact]
    public void PastedBulletListBecomesTasksUnderHeadings()
    {
        TodoDocument doc = TodoParser.Parse(" - Launcher merge\n - Flyout X -> just hide\n \nFun stuff\n - SQlite multi vault support?\n - Skeleton");
        Assert.Equal(
            ["[ ] Launcher merge", "[ ] Flyout X -> just hide", " ", "# Fun stuff", "[ ] SQlite multi vault support?", "[ ] Skeleton"],
            TodoSelection.Apply(doc, TodoSelectionAction.Tasks, 0, 0, 5, 11, Now));
    }

    [Fact]
    public void PlainLinesWithoutBulletsAllBecomeTasks()
    {
        TodoDocument doc = TodoParser.Parse("Call the ISP\nRenew the domain");
        Assert.Equal(["[ ] Call the ISP", "[ ] Renew the domain"], TodoSelection.Apply(doc, TodoSelectionAction.Tasks, 0, 0, 1, 16, Now));
    }

    [Theory]
    [InlineData("* star", "[ ] star")]
    [InlineData("• dot", "[ ] dot")]
    [InlineData("1. first", "[ ] first")]
    [InlineData("12) twelfth", "[ ] twelfth")]
    [InlineData("- [x] already done", "[x] already done")]
    [InlineData("    - nested", "    [ ] nested")]
    public void BulletFormsLoseTheirBullet(string bullet, string task)
    {
        TodoDocument doc = TodoParser.Parse("- top\n" + bullet);
        Assert.Equal(["[ ] top", task], TodoSelection.Apply(doc, TodoSelectionAction.Tasks, 0, 0, 1, 1, Now));
    }

    [Fact]
    public void TitleWithAColonLosesIt()
    {
        TodoDocument doc = TodoParser.Parse("Fun stuff:\n- Skeleton");
        Assert.Equal(["# Fun stuff", "[ ] Skeleton"], TodoSelection.Apply(doc, TodoSelectionAction.Tasks, 0, 0, 1, 1, Now));
    }

    [Fact]
    public void AvailableOffersDueOnlyForADate()
    {
        TodoDocument doc = TodoParser.Parse("[ ] Ship friday");
        Assert.Contains(TodoSelectionAction.Due, TodoSelection.Available(doc, 0, 9, 15, 0, Now));
        Assert.DoesNotContain(TodoSelectionAction.Due, TodoSelection.Available(doc, 0, 4, 8, 0, Now));
    }
}

public sealed class TypedDateArrowTests
{
    [Fact]
    public void ArrowAlreadyTypedIsNotDoubled()
    {
        DateTime now = new(2026, 12, 14, 10, 0, 0);
        Assert.Equal("Ship -> 2026-12-18", TodoPlanning.WithTypedDate("Ship -> friday", now));
    }
}

public sealed class TodoLinkCompletionTests
{
    private static readonly TodoDocument Doc = TodoParser.Parse("# Work\n[ ] A\n# Later\n[ ] B\n");

    private static IReadOnlyList<string> Inserts(string line, int? caret = null) =>
        TodoCompletion.SuggestLink(Doc, line, caret ?? line.Length, ["notes", "work-q1"], f => f == "notes" ? ["Ideas", "Done"] : [])?.Items.Select(static i => i.Insert).ToList() ?? [];

    [Fact]
    public void SheetsAndHeadings() => Assert.Equal(["notes]]", "work-q1]]", "#Work]]", "#Later]]"], Inserts("[ ] Read [["));

    [Fact]
    public void FilterOnWhatFollows() => Assert.Equal(["work-q1]]", "#Work]]"], Inserts("[ ] Read [[wo"));

    [Fact]
    public void HeadingsOfAnotherSheet() => Assert.Equal(["notes#Ideas]]"], Inserts("[ ] Read [[notes#I"));

    [Fact]
    public void NoCloseWhenAlreadyClosed() => Assert.Equal(["#Later"], Inserts("[ ] Read [[#La]]", 14));

    [Fact]
    public void ClosedLinkOffersNothing() => Assert.Empty(Inserts("[ ] Read [[notes]] and "));

    [Fact]
    public void LinkActionUsesTheHeadingWhenOneMatches()
    {
        Assert.Equal("[ ] See [[#Later]] first", TodoSelection.Apply(TodoParser.Parse("# Later\n[ ] See later first"), TodoSelectionAction.Link, 1, 8, 13, 1, DateTime.Now)[1]);
        Assert.Equal("[ ] Read [[notes]]", TodoSelection.Apply(TodoParser.Parse("[ ] Read notes"), TodoSelectionAction.Link, 0, 9, 14, 0, DateTime.Now)[0]);
    }
}

public sealed class TitleInSentenceTests
{
    [Theory]
    [InlineData("Read about the @vendor licence terms @@work", "Read about the vendor licence terms")]
    [InlineData("Ask #marc about it", "Ask marc about it")]
    [InlineData("Ship it @review #ana", "Ship it")]
    [InlineData("Ship it @every=monday soon", "Ship it soon")]
    public void TagUsedAsAWordStays(string text, string title) => Assert.Equal(title, TaskRowText.Title(TodoParser.Parse("[ ] " + text).Tasks[0]));
}
