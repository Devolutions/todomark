namespace Devolutions.Todomark.Tests;

using System;
using System.Linq;
using Xunit;

// Touches the app's defaults, which are shared by every sheet: nothing else runs while these do.
[CollectionDefinition("AppDefaults", DisableParallelization = true)]
public sealed class AppDefaultsCollection;

[Collection("AppDefaults")]
public sealed class TodoDoneMarkTests
{
    private static readonly DateTime Now = new(2027, 1, 6, 14, 30, 0);

    private static string Close(string sheet, char c = 'x') => Set(sheet, c);

    private static string Set(string sheet, char c)
    {
        TodoDocument doc = TodoParser.Parse(sheet);
        return string.Join("\n", TodoActions.SetStatus(doc, doc.AllTasks().First(), c, "me", Now));
    }

    [Theory]
    [InlineData("date", "[x] A @done=2027-01-06")]
    [InlineData("datetime", "[x] A @done=2027-01-06T14:30")]
    [InlineData("off", "[x] A")]
    [InlineData("default", "[x] A")]
    public void ClosingStampsAsTheSheetAsks(string mark, string expected) =>
        Assert.Equal("---\nset done-mark = " + mark + "\n---\n" + expected, Close("---\nset done-mark = " + mark + "\n---\n[ ] A"));

    [Fact]
    public void ASheetWithNoSettingDoesNotStamp() => Assert.Equal("[x] A", Close("[ ] A"));

    [Theory]
    [InlineData("date")]
    [InlineData("datetime")]
    public void ReopeningTakesTheStampOff(string mark)
    {
        string open = "---\nset done-mark = " + mark + "\n---\n[ ] A @due=2027-02-01";
        string closed = Close(open);

        Assert.Contains("@done=", closed);
        Assert.Equal(open, Set(closed, ' '));
    }

    [Fact]
    public void ReopeningDropsAStampTheSheetNoLongerWrites() => Assert.Equal("[ ] A", Set("[x] A @done=2027-01-01", ' '));

    [Fact]
    public void ARecurringTaskIsNotStamped() =>
        Assert.DoesNotContain("@done=", Close("---\nset done-mark = date\n---\n[ ] A @every=monday -> 2027-01-06"), StringComparison.Ordinal);

    [Fact]
    public void TheAppChoosesWhenTheSheetDoesNotAndDefaultFollowsIt()
    {
        try
        {
            TodoSettings.AppDefaults = new System.Collections.Generic.Dictionary<string, string> { ["done-mark"] = "date" };

            Assert.Equal("[x] A @done=2027-01-06", Close("[ ] A"));
            Assert.Equal("---\nset done-mark = default\n---\n[x] A @done=2027-01-06", Close("---\nset done-mark = default\n---\n[ ] A"));
            Assert.Equal("---\nset done-mark = off\n---\n[x] A", Close("---\nset done-mark = off\n---\n[ ] A"));
        }
        finally
        {
            TodoSettings.AppDefaults = new System.Collections.Generic.Dictionary<string, string>();
        }
    }

    [Fact]
    public void TheDoneSectionStampsTheDateWhenTheSheetWantsTheDateAndTheTimeOtherwise()
    {
        string head = "---\nset done = bottom\n";

        Assert.Contains("@done=2027-01-06 @from=Work", Close(head + "set done-mark = date\n---\n# Work\n[ ] A"));
        Assert.Contains("@done=2027-01-06T14:30 @from=Work", Close(head + "---\n# Work\n[ ] A"));
    }
}
