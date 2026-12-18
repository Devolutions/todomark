namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using System.Linq;

// Recurrence and saved views of draft 0.1.
public class TodoSpecPlanningAndViewsTests
{
    // A Sunday.
    private static readonly DateTime Now = new(2026, 12, 13, 9, 0, 0);

    private const string Sheet = "---\nview Mixed = open foo:1 @x\n---\n# Work\n[ ] a @x ~1h\n[ ] b @y\n[x] c @x\n\n# Next week\n[ ] d @x -> 2026-12-14\n[ ] e text with two words\n[ ] f @note=\"two words\" ^ff\n";

    private static string[] Match(string query)
    {
        TodoDocument doc = TodoParser.Parse(Sheet);
        Func<TodoTask, bool> matches = TodoViews.CompileQuery(query, Now);
        return doc.AllTasks().Where(matches).Select(static t => t.Title.Split(' ')[0]).ToArray();
    }

    [Theory]
    [InlineData("after:2weeks", "2026-12-01", "2026-12-27")]
    [InlineData("after:3days", null, "2026-12-16")]
    [InlineData("after:1month", "2026-12-20", "2027-01-13")]
    [InlineData("after:1year", null, "2027-12-13")]
    public void AfterCountsFromTheCloseDay(string rule, string? due, string expected)
    {
        Assert.Equal(expected, TodoPlanning.NextOccurrence(rule, due, Now));
    }

    [Fact]
    public void AfterClampsToTheLastDayOfTheMonth()
    {
        Assert.Equal("2027-02-28", TodoPlanning.NextOccurrence("after:1month", null, new DateTime(2027, 1, 31)));
        Assert.Equal("2028-02-29", TodoPlanning.NextOccurrence("after:1month", null, new DateTime(2028, 1, 31)));
        Assert.True(TodoPlanning.ParseRule("after:2weeks")!.After);
        Assert.Null(TodoPlanning.ParseRule("after:soon"));
        Assert.Null(TodoPlanning.ParseRule("after:"));
    }

    [Fact]
    public void AMonthlyScheduleClampsWithoutDriftingLater()
    {
        Assert.Equal("2026-02-28", TodoPlanning.NextOccurrence("monthly", "2026-01-31", new DateTime(2026, 2, 10)));
        Assert.Equal("2026-03-31", TodoPlanning.NextOccurrence("monthly", "2026-01-31", new DateTime(2026, 3, 1)));
        Assert.Equal("2028-02-29", TodoPlanning.NextOccurrence("year", "2024-02-29", new DateTime(2027, 6, 1)));
    }

    [Fact]
    public void AScheduleSkipsMissedOccurrencesAndAnEarlyCloseMovesOnePast()
    {
        Assert.Equal("2026-12-20", TodoPlanning.NextOccurrence("week", "2026-11-01", Now));
        Assert.Equal("2027-01-20", TodoPlanning.NextOccurrence("monthly", "2026-12-20", Now));
        Assert.Equal("2026-12-14", TodoPlanning.NextOccurrence("monday", null, Now));
    }

    [Fact]
    public void ClosingATaskWithAnAfterRuleMovesItFromToday()
    {
        TodoDocument doc = TodoParser.Parse("[ ] Water @every=after:2weeks -> 2026-11-01");
        List<string> lines = TodoPlanning.CloseTask(doc.Lines, doc.Tasks[0], 'x', "me", Now);

        Assert.Equal("[ ] Water @every=after:2weeks -> 2026-12-27", lines[0]);
        Assert.Equal("    > 2026-12-13 me: done, next 2026-12-27", lines[1]);
    }

    [Fact]
    public void GroupsSeparatedBySpacesAllMatchAndTermsSeparatedByBarsAnyMatch()
    {
        Assert.Equal(["a", "b", "d"], Match("open @x | @y"));
        Assert.Equal(["a", "c", "d"], Match("@x"));
        Assert.Equal(["a", "d"], Match("open @x"));
        Assert.Equal(["b", "c"], Match("[x] | @y"));
        Assert.Equal(["a", "b", "c", "d", "e", "f"], Match(string.Empty));
    }

    [Fact]
    public void QuotedValuesKeepTheirSpaces()
    {
        Assert.Equal(["d", "e", "f"], Match("in:\"Next week\""));
        Assert.Equal(["f"], Match("@note=\"two words\""));
        Assert.Equal(["e", "f"], Match("\"two words\""));
        Assert.Equal(["d", "e"], Match("in:\"next week\" -@note"));
    }

    [Fact]
    public void DueComparesWithAllFiveOperators()
    {
        Assert.Equal(["d"], Match("due>today"));
        Assert.Equal(["d"], Match("due>=+1"));
        Assert.Equal(["d"], Match("due=2026-12-14"));
        Assert.Empty(Match("due<=today"));
        Assert.Equal(["d"], Match("due<=2026-12-14"));
        Assert.Equal(["d"], Match("due<+2 due>-3"));
        Assert.Equal(["a", "b", "c", "e", "f"], Match("-due=2026-12-14"));
    }

    [Theory]
    [InlineData("due<=+999999999999999999999")]
    [InlineData("due>=-999999999999999999999")]
    [InlineData("due<=+2147483647")]
    [InlineData("due>=-2147483648")]
    public void OutOfRangeDueOffsetsAreUnsupported(string filter)
    {
        TodoViewQuery query = TodoViews.Compile("open " + filter + " @x", Now);
        TodoDocument doc = TodoParser.Parse(Sheet);

        Assert.Equal([filter], query.Unsupported);
        Assert.Equal(["a", "d"], doc.AllTasks().Where(query.Matches).Select(static t => t.Title));
    }

    [Fact]
    public void DueOffsetsAtDateBoundsRemainSupported()
    {
        Assert.Empty(TodoViews.Compile("due=+1", new DateTime(9999, 12, 30)).Unsupported);
        Assert.Empty(TodoViews.Compile("due=-1", new DateTime(1, 1, 2)).Unsupported);
        Assert.Equal(["due=+1"], TodoViews.Compile("due=+1", DateTime.MaxValue).Unsupported);
        Assert.Equal(["due=-1"], TodoViews.Compile("due=-1", DateTime.MinValue).Unsupported);
    }

    [Fact]
    public void AnUnknownFilterIsUnsupportedAndNeverATextSearch()
    {
        TodoViewQuery query = TodoViews.Compile("open est>2h color:red @x", Now);
        TodoDocument doc = TodoParser.Parse(Sheet);

        Assert.Equal(["est>2h", "color:red"], query.Unsupported);
        Assert.Equal(["a", "d"], doc.AllTasks().Where(query.Matches).Select(static t => t.Title));
        Assert.Equal(["b"], doc.AllTasks().Where(TodoViews.Compile("est>2h | @y", Now).Matches).Select(static t => t.Title));
        Assert.Equal(6, doc.AllTasks().Count(TodoViews.Compile("foo:bar", Now).Matches));
        Assert.Equal(["-est>=3"], TodoViews.Compile("-est>=3", Now).Unsupported);
        Assert.Empty(TodoViews.Compile("open in:Work due<=+7 @a=\"b c\" \"x:y\" word", Now).Unsupported);
    }

    [Fact]
    public void ASavedViewMatchesOnItsOtherTermsAndExposesTheUnsupportedOnes()
    {
        TodoDocument doc = TodoParser.Parse(Sheet);

        Assert.Equal(["a", "d"], TodoViews.Build(doc, "Mixed", Now).Single().Tasks.Select(static t => t.Title));
        Assert.Equal(["foo:1"], TodoViews.UnsupportedTerms(doc, "Mixed", Now));
        Assert.Empty(TodoViews.UnsupportedTerms(doc, "Today", Now));
    }
}
