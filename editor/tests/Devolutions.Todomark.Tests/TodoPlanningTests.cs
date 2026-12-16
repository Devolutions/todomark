namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using System.Linq;

public class TodoPlanningTests
{
    // A Sunday.
    private static readonly DateTime Now = new(2026, 12, 13, 9, 0, 0);

    [Theory]
    [InlineData("Call the ISP friday", "Call the ISP -> 2026-12-18")]
    [InlineData("Call tomorrow", "Call -> 2026-12-14")]
    [InlineData("Renew in 2 weeks", "Renew -> 2026-12-27")]
    [InlineData("Taxes 30 apr", "Taxes -> 2027-04-30")]
    [InlineData("Party dec 20", "Party -> 2026-12-20")]
    [InlineData("Call the ISP friday @@ops !", "Call the ISP -> 2026-12-18 @@ops !")]
    public void TypedDatesBecomeDueMarkers(string typed, string expected)
    {
        Assert.Equal(expected, TodoPlanning.WithTypedDate(typed, Now));
    }

    [Theory]
    [InlineData("friday")]
    [InlineData("Buy a monday.com licence")]
    [InlineData("Already due -> 2026-12-20 friday")]
    public void TextWithoutATrailingDatePhraseIsKept(string typed)
    {
        Assert.Null(TodoPlanning.WithTypedDate(typed, Now));
    }

    [Theory]
    [InlineData("monday", null, "2026-12-14")]
    [InlineData("weekdays", "2026-12-18", "2026-12-21")]
    [InlineData("2weeks", "2026-12-01", "2026-12-15")]
    [InlineData("monthly", "2026-01-15", "2026-12-15")]
    public void NextOccurrence(string rule, string? due, string expected)
    {
        Assert.Equal(expected, TodoPlanning.NextOccurrence(rule, due, Now));
    }

    [Fact]
    public void ClosingARecurringTaskReopensItLeavesTodayAndAddsANote()
    {
        TodoDocument doc = TodoParser.Parse("[ ] Review @every=monday -> 2026-12-14 @day=2026-12-13\n    [x] sub");
        List<string> lines = TodoPlanning.CloseTask(doc.Lines, doc.Tasks[0], 'x', "me", Now);

        Assert.Equal("[ ] Review @every=monday -> 2026-12-21", lines[0]);
        Assert.Equal("    [ ] sub", lines[1]);
        Assert.Equal("    > 2026-12-13 me: done, next 2026-12-21", lines[2]);
    }

    [Fact]
    public void BlockedTasksAndStartDates()
    {
        TodoDocument doc = TodoParser.Parse(TodoSample.Create(Now));
        Dictionary<string, TodoTask> byId = doc.TasksById();
        TodoTask patch = doc.AllTasks().Single(static t => t.Title == "Publish the new pricing page");
        TodoTask bugBash = doc.AllTasks().Single(static t => t.Title.StartsWith("Plan the", StringComparison.Ordinal));

        Assert.Single(TodoPlanning.BlockedBy(patch, byId));
        Assert.True(TodoPlanning.NotStarted(bugBash, Now));
        Assert.Null(TodoPlanning.PlannedBucket(bugBash, Now));
    }

    [Theory]
    [InlineData(150, "2h30")]
    [InlineData(45, "45m")]
    [InlineData(480, "8h")]
    [InlineData(0, "")]
    public void FormatMinutes(int minutes, string expected)
    {
        Assert.Equal(expected, TodoPlanning.FormatMinutes(minutes));
    }

    [Fact]
    public void TodayViewTotalsOpenEstimatesAndSuggestsUnblockedTasks()
    {
        TodoDocument doc = TodoParser.Parse(TodoSample.Create(Now));
        List<TodoViewGroup> groups = TodoViews.Build(doc, TodoViews.Today, Now);
        TodoViewGroup today = groups.Single(static g => g.Name == "Today");
        TodoViewGroup plan = groups.Single(static g => g.IsSuggestion);

        Assert.Equal(135, today.Total);
        Assert.Contains(plan.Tasks, static t => t.Id == "copy");
        Assert.DoesNotContain(plan.Tasks, static t => t.Title == "Publish the new pricing page");
    }

    [Fact]
    public void SavedViewQueries()
    {
        TodoDocument doc = TodoParser.Parse(TodoSample.Create(Now));

        Assert.Single(TodoViews.Build(doc, "Waiting", Now).Single().Tasks);
        Assert.Equal(4, TodoViews.Build(doc, "Website", Now).Single().Tasks.Count);
        Assert.True(TodoViews.CompileQuery("due<=+3 @@website", Now)(doc.AllTasks().Single(static t => t.Id == "copy")));
    }
}
