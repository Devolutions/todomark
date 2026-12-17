namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using System.Linq;

// Date validity and end boundaries, last-day comparison, scheduled, at, created, until,
// the recurrence forms, slash tags, long ids, and reserved tags with a value they cannot read.
public class TodoSpecDatesAndPlanningTagsTests
{
    // A Sunday.
    private static readonly DateTime Now = new(2026, 12, 13, 9, 0, 0);

    private static TodoTask One(string line) => TodoParser.Parse(line + "\n").AllTasks().Single();

    [Theory]
    [InlineData("[ ] a -> 2027-Q1", null)]
    [InlineData("[ ] a -> 2027-13-45", null)]
    [InlineData("[ ] a -> 2027-01-155", null)]
    [InlineData("[ ] a -> 2027-02-29", null)]
    [InlineData("[ ] a -> 2027-02-30", null)]
    [InlineData("[ ] a -> 2027-03-31x", null)]
    [InlineData("[ ] a -> 2027-W54", null)]
    [InlineData("[ ] a -> 2027-00", null)]
    [InlineData("[ ] a -> 2028-02-29", "2028-02-29")]
    [InlineData("[ ] a -> 2027", "2027")]
    [InlineData("[ ] a -> 2027-03", "2027-03")]
    [InlineData("[ ] a -> 2027-W05", "2027-W05")]
    [InlineData("[ ] a -> 2027-W53", "2027-W53")]
    [InlineData("[ ] a ->2027-03-04", "2027-03-04")]
    public void ADueMarkerNeedsARealDateAndAnEndBoundary(string line, string? due)
    {
        TodoTask task = One(line);
        Assert.Equal(due, task.Due);
        if (due == null)
        {
            Assert.Contains("->", task.Title, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("[ ] a <- 2027-06-31", null)]
    [InlineData("[ ] a <- 2027-Q1", null)]
    [InlineData("[ ] a <- 2027-06-30x", null)]
    [InlineData("[ ] a <- 2027-06-30", "2027-06-30")]
    [InlineData("[ ] a <- 2027-W10", null)]
    [InlineData("[ ] a <- 2027-06", null)]
    public void AStartMarkerNeedsARealDateAndAnEndBoundary(string line, string? start)
    {
        Assert.Equal(start, One(line).Start);
    }

    [Fact]
    public void AHeadingNeedsTextAfterASpaceOrALetterAndATaskBoxMayLackItsSpace()
    {
        Assert.Single(TodoParser.Parse("#Title\n").Sections);
        Assert.Empty(TodoParser.Parse("#+TITLE: Plans\n").Sections);
        Assert.Empty(TodoParser.Parse("#1 is the ticket\n").Sections);
        Assert.Empty(TodoParser.Parse("# \n").Sections);
        Assert.Empty(TodoParser.Parse("####### Deep\n").Sections);
        Assert.Single(TodoParser.Parse("###### Six\n").Sections);
        Assert.Single(TodoParser.Parse("#  Spaced\n").Sections);
        Assert.Single(TodoParser.Parse("[ ]x\n").AllTasks());
        Assert.Empty(TodoParser.Parse("[ ](x)\n").AllTasks());
        Assert.Single(TodoParser.Parse("[ ]\n").AllTasks());
        Assert.Equal("x", One("[ ] x").Title);
    }

    [Theory]
    [InlineData("2026-12-13", "2026-12-13", false)]
    [InlineData("2026-12", "2026-12-31", false)]
    [InlineData("2028-02", "2028-02-29", false)]
    [InlineData("2027-02", "2027-02-28", false)]
    [InlineData("2026", "2026-12-31", false)]
    [InlineData("2026-W50", "2026-12-13", false)]
    [InlineData("2026-W50", "2026-12-12", true)]
    [InlineData("2026-W01", "2026-01-04", false)]
    [InlineData("2026-W53", "2027-01-03", false)]
    [InlineData("2027-Q1", null, false)]
    [InlineData("2027-02-30", null, false)]
    [InlineData("", null, false)]
    [InlineData(null, null, false)]
    public void DueEndIsTheLastDayOfADayWeekMonthOrYear(string? value, string? expected, bool weekStartsSunday)
    {
        DateOnly? end = TodoPlanning.DueEnd(value, weekStartsSunday);
        Assert.Equal(expected, end == null ? null : end.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("[ ] a -> 2026-W50", "Today", true)]
    [InlineData("[ ] a -> 2026-W49", "Overdue", true)]
    [InlineData("[ ] a -> 2026-W51", "Next 7 days", false)]
    [InlineData("[ ] a -> 2026-12", "Later", false)]
    [InlineData("[ ] a -> 2026-11", "Overdue", true)]
    [InlineData("[ ] a -> 2026", "Later", false)]
    [InlineData("[ ] a -> 2025", "Overdue", true)]
    [InlineData("[ ] a -> 2026-12-13", "Today", true)]
    public void WeekMonthAndYearDueDatesCountFromTheirLastDay(string line, string bucket, bool inToday)
    {
        TodoTask task = One(line);
        Assert.Equal(bucket, TodoPlanning.PlannedBucket(task, Now));
        Assert.Equal(inToday, TodoPlanning.IsToday(task, Now));
    }

    [Fact]
    public void TheWeekStartSettingMovesTheEndOfAWeekDueDate()
    {
        TodoTask task = One("[ ] a -> 2026-W50");
        Assert.Equal("Today", TodoPlanning.PlannedBucket(task, Now, false));
        Assert.Equal("Overdue", TodoPlanning.PlannedBucket(task, Now, true));
    }

    [Fact]
    public void ADueFilterComparesTheLastDayOfAPeriod()
    {
        TodoTask month = One("[ ] a -> 2026-12");
        TodoTask week = One("[ ] b -> 2026-W50");
        Assert.False(TodoViews.CompileQuery("due<2026-12-31", Now)(month));
        Assert.True(TodoViews.CompileQuery("due<=2026-12-31", Now)(month));
        Assert.True(TodoViews.CompileQuery("due<2026-12-14", Now)(week));
        Assert.False(TodoViews.CompileQuery("due<2026-12-13", Now)(week));
    }

    [Fact]
    public void AScheduledTaskShowsInTodayFromItsDateAndIsNeverOverdue()
    {
        TodoTask past = One("[ ] a @scheduled=2026-12-10");
        Assert.True(TodoPlanning.IsToday(past, Now));
        Assert.Equal("Today", TodoPlanning.PlannedBucket(past, Now));

        TodoTask future = One("[ ] b @scheduled=2026-12-20");
        Assert.False(TodoPlanning.IsToday(future, Now));
        Assert.Equal("Next 7 days", TodoPlanning.PlannedBucket(future, Now));

        TodoTask later = One("[ ] c @scheduled=2027-02-01");
        Assert.Equal("Later", TodoPlanning.PlannedBucket(later, Now));
    }

    [Fact]
    public void AScheduledDateIsIndependentOfTheDueDate()
    {
        TodoTask pastScheduled = One("[ ] a @scheduled=2026-12-10 -> 2026-12-20");
        Assert.True(TodoPlanning.IsToday(pastScheduled, Now));
        Assert.Equal("Today", TodoPlanning.PlannedBucket(pastScheduled, Now));

        TodoTask dueFirst = One("[ ] b @scheduled=2026-12-20 -> 2026-12-14");
        Assert.False(TodoPlanning.IsToday(dueFirst, Now));
        Assert.Equal("Tomorrow", TodoPlanning.PlannedBucket(dueFirst, Now));

        TodoTask overdue = One("[ ] c @scheduled=2026-12-20 -> 2026-12-01");
        Assert.Equal("Overdue", TodoPlanning.PlannedBucket(overdue, Now));
    }

    [Fact]
    public void AStartDateStillHidesAScheduledTask()
    {
        TodoTask task = One("[ ] a <- 2027-01-01 @scheduled=2026-12-10");
        Assert.False(TodoPlanning.IsToday(task, Now));
        Assert.Null(TodoPlanning.PlannedBucket(task, Now));
    }

    [Fact]
    public void ATimeOfDayBelongsToTheDueDateThenTheScheduledDateThenTheStartDate()
    {
        Assert.Equal(new DateTime(2026, 12, 14, 9, 30, 0), TodoPlanning.AtDateTime(One("[ ] a -> 2026-12-14 @at=09:30")));
        Assert.Equal(new DateTime(2026, 12, 10, 9, 30, 0), TodoPlanning.AtDateTime(One("[ ] a @scheduled=2026-12-10 @at=09:30")));
        Assert.Equal(new DateTime(2026, 12, 10, 9, 30, 0), TodoPlanning.AtDateTime(One("[ ] a <- 2026-12-10 @at=09:30")));
        Assert.Equal(new DateTime(2026, 12, 14, 9, 30, 0), TodoPlanning.AtDateTime(One("[ ] a -> 2026-12-14 @scheduled=2026-12-10 @at=09:30")));
        Assert.Null(TodoPlanning.AtDateTime(One("[ ] a @at=09:30")));
        Assert.Null(TodoPlanning.AtDateTime(One("[ ] a -> 2026-12-14 @at=25:00")));
        Assert.Equal(new TimeOnly(9, 30), TodoPlanning.AtTime(One("[ ] a @at=09:30")));
    }

    [Fact]
    public void ADayOrDoneValueMayCarryATime()
    {
        TodoTask planned = One("[ ] a @day=2026-12-13T09:00");
        Assert.True(TodoPlanning.IsToday(planned, Now));
        Assert.Equal("2026-12-13", TodoPlanning.DayOf(TodoPlanning.Tag(planned, "day")));
        TodoTask done = One("[x] a @done=2026-12-13T14:30");
        Assert.Equal("2026-12-13T14:30", TodoPlanning.Tag(done, "done"));
        Assert.Equal("2026-12-13", TodoPlanning.DayOf("2026-12-13T14:30"));
        Assert.Null(TodoPlanning.DayOf("2026-12-13T25:00"));
    }

    [Theory]
    [InlineData("at", "23:59", true)]
    [InlineData("at", "24:00", false)]
    [InlineData("at", "9am", false)]
    [InlineData("scheduled", "2028-02-29", true)]
    [InlineData("scheduled", "2027-02-29", false)]
    [InlineData("scheduled", "soon", false)]
    [InlineData("created", "2027-01-01", true)]
    [InlineData("created", "2027-01-01T09:00", true)]
    [InlineData("created", "yesterday", false)]
    [InlineData("until", "2027-01-01", true)]
    [InlineData("until", "2027-01-01T10:00", false)]
    [InlineData("day", "2027-01-01T09:00", true)]
    [InlineData("done", "2027-01-01", true)]
    [InlineData("done", "", false)]
    [InlineData("every", "month:15", true)]
    [InlineData("every", "month:0", false)]
    [InlineData("every", "month:32", false)]
    [InlineData("every", "3rd:friday", true)]
    [InlineData("every", "last:friday", true)]
    [InlineData("every", "last:day", true)]
    [InlineData("every", "5th:friday", false)]
    [InlineData("every", "whenever", false)]
    [InlineData("priority", "1", true)]
    [InlineData("priority", "4", false)]
    [InlineData("remind", "2027-01-01T09:00", true)]
    public void AReservedValueIsValidOnlyInItsOwnForm(string name, string value, bool valid)
    {
        Assert.Equal(valid, TodoPlanning.IsValidReservedValue(name, value));
    }

    [Theory]
    [InlineData("[ ] a @due", "due")]
    [InlineData("[ ] a @every", "every")]
    [InlineData("[ ] a @every=whenever", "every")]
    [InlineData("[ ] a @until=soon", "until")]
    [InlineData("[ ] a @scheduled=2027-02-30", "scheduled")]
    [InlineData("[ ] a @at=25:00", "at")]
    [InlineData("[ ] a @created=yesterday", "created")]
    [InlineData("[ ] a @day=tomorrow", "day")]
    [InlineData("[ ] a @done", "done")]
    public void AReservedTagWithoutAValidValueIsAnOrdinaryTag(string line, string name)
    {
        TodoTask task = One(line);
        Assert.Contains(task.Tags, t => t.Name == name);
        Assert.Null(TodoPlanning.Tag(task, name));
        Assert.Null(TodoPlanning.TagMarker(task, name));
        Assert.False(task.IsClosed);
        Assert.False(TodoPlanning.IsToday(task, Now));
    }

    [Fact]
    public void AnInvalidReservedTagDoesNotHideAValidOneOfTheSameName()
    {
        TodoTask task = One("[ ] a @scheduled=soon @scheduled=2026-12-12");
        Assert.Equal("2026-12-12", TodoPlanning.Tag(task, "scheduled"));
        Assert.True(TodoPlanning.IsToday(task, Now));
    }

    [Theory]
    [InlineData("month:15", "2026-11-15", "2026-12-15")]
    [InlineData("month:15", "2026-12-15", "2027-01-15")]
    [InlineData("month:1", "2026-01-01", "2027-01-01")]
    [InlineData("3rd:friday", "2026-12-04", "2026-12-18")]
    [InlineData("3rd:friday", "2026-12-18", "2027-01-15")]
    [InlineData("1st:monday", "2026-11-02", "2027-01-04")]
    [InlineData("4th:thursday", "2026-11-26", "2026-12-24")]
    [InlineData("last:friday", "2026-11-27", "2026-12-25")]
    [InlineData("last:day", "2026-11-30", "2026-12-31")]
    public void TheMonthlyRulesPlaceTheNextOccurrenceAfterToday(string rule, string due, string expected)
    {
        Assert.Equal(expected, TodoPlanning.NextOccurrence(rule, due, Now));
    }

    [Fact]
    public void ADayOfTheMonthPastTheEndOfAShortMonthIsClamped()
    {
        DateTime jan31 = new(2027, 1, 31, 9, 0, 0);
        Assert.Equal("2027-02-28", TodoPlanning.NextOccurrence("month:31", "2027-01-31", jan31));
        Assert.Equal("2027-02-28", TodoPlanning.NextOccurrence("month:30", "2027-01-30", new DateTime(2027, 1, 30)));
        Assert.Equal("2028-02-29", TodoPlanning.NextOccurrence("month:31", "2028-01-31", new DateTime(2028, 1, 31)));
        Assert.Equal("2027-03-31", TodoPlanning.NextOccurrence("last:day", "2027-02-28", new DateTime(2027, 2, 28)));
    }

    [Fact]
    public void MissedOccurrencesAreAlwaysSkipped()
    {
        DateTime late = new(2026, 12, 13, 9, 0, 0);
        Assert.Equal("2026-12-15", TodoPlanning.NextOccurrence("month:15", "2026-01-15", late));
        Assert.Equal("2026-12-25", TodoPlanning.NextOccurrence("last:friday", "2026-01-30", late));
        Assert.Equal("2026-12-18", TodoPlanning.NextOccurrence("3rd:friday", "2026-02-20", late));
    }

    [Theory]
    [InlineData("month:15")]
    [InlineData("month:31")]
    [InlineData("1st:monday")]
    [InlineData("2nd:tuesday")]
    [InlineData("3rd:friday")]
    [InlineData("4th:sunday")]
    [InlineData("last:monday")]
    [InlineData("last:day")]
    public void TheNewRuleFormsAreRules(string rule)
    {
        Assert.NotNull(TodoPlanning.ParseRule(rule));
    }

    [Theory]
    [InlineData("month:0")]
    [InlineData("month:32")]
    [InlineData("month:")]
    [InlineData("5th:friday")]
    [InlineData("3rd:someday")]
    [InlineData("last:")]
    public void ImpossibleRuleFormsAreNotRules(string rule)
    {
        Assert.Null(TodoPlanning.ParseRule(rule));
    }

    [Fact]
    public void AnUntilDateStopsTheRecurrenceAndItsDayIsStillAllowed()
    {
        Assert.Null(TodoPlanning.NextOccurrence("week", "2026-12-13", Now, "2026-12-15"));
        Assert.Equal("2026-12-20", TodoPlanning.NextOccurrence("week", "2026-12-13", Now, "2026-12-20"));
        Assert.Equal("2026-12-20", TodoPlanning.NextOccurrence("week", "2026-12-13", Now, "2027-01-01"));
    }

    [Fact]
    public void ClosingAfterTheUntilDateClosesForGood()
    {
        TodoDocument doc = TodoParser.Parse("[ ] r @every=week @until=2026-12-15 -> 2026-12-13\n");
        List<string> lines = TodoPlanning.CloseTask(doc.Lines, doc.Tasks[0], 'x', "me", Now);
        Assert.StartsWith("[x] r", lines[0], StringComparison.Ordinal);
        Assert.DoesNotContain(lines, static l => l.TrimStart().StartsWith("> ", StringComparison.Ordinal));

        TodoDocument open = TodoParser.Parse("[ ] r @every=week @until=2027-01-31 -> 2026-12-13\n");
        List<string> reopened = TodoPlanning.CloseTask(open.Lines, open.Tasks[0], 'x', "me", Now);
        Assert.StartsWith("[ ] r", reopened[0], StringComparison.Ordinal);
        Assert.Contains("-> 2026-12-20", reopened[0], StringComparison.Ordinal);
    }

    [Fact]
    public void ClosingARecurringTaskMovesItsScheduledDayWithTheDueDate()
    {
        TodoDocument doc = TodoParser.Parse("[ ] r @every=week -> 2026-12-14 @scheduled=2026-12-12\n");
        List<string> lines = TodoPlanning.CloseTask(doc.Lines, doc.Tasks[0], 'x', "me", Now);
        Assert.Contains("-> 2026-12-21", lines[0], StringComparison.Ordinal);
        Assert.Contains("@scheduled=2026-12-19", lines[0], StringComparison.Ordinal);
    }

    [Fact]
    public void ARecurringTaskWithOnlyAScheduledDayMovesTheScheduledDayAndGetsNoDueDate()
    {
        TodoDocument doc = TodoParser.Parse("[ ] w @every=week @scheduled=2026-12-12\n");
        List<string> lines = TodoPlanning.CloseTask(doc.Lines, doc.Tasks[0], 'x', "me", Now);
        Assert.Contains("@scheduled=2026-12-19", lines[0], StringComparison.Ordinal);
        Assert.DoesNotContain("->", lines[0], StringComparison.Ordinal);
        Assert.StartsWith("[ ] w", lines[0], StringComparison.Ordinal);
    }

    [Fact]
    public void ARecurringTaskWithAMonthDayRuleReopensOnThatDay()
    {
        TodoDocument doc = TodoParser.Parse("[ ] pay @every=month:15 -> 2026-12-15\n");
        List<string> lines = TodoPlanning.CloseTask(doc.Lines, doc.Tasks[0], 'x', "me", Now);
        Assert.Contains("-> 2027-01-15", lines[0], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[ ] a @project/alpha", "project/alpha")]
    [InlineData("[ ] a @area/x/y", "area/x/y")]
    [InlineData("[ ] a @a/b-c_d", "a/b-c_d")]
    public void ATagNameMayContainSlashes(string line, string name)
    {
        TodoTask task = One(line);
        Assert.Equal([name], task.Tags.Select(static t => t.Name!).ToArray());
        Assert.Equal("a", task.Title);
    }

    [Fact]
    public void ASlashCannotStartATagName()
    {
        TodoTask task = One("[ ] a @/bad");
        Assert.Empty(task.Tags);
        Assert.Equal("a @/bad", task.Title);
    }

    [Theory]
    [InlineData("[ ] a ^ab", "ab")]
    [InlineData("[ ] a ^ab-c_d", "ab-c_d")]
    [InlineData("[ ] a ^abcdefghijklmnopqrstuvwxyz012345", "abcdefghijklmnopqrstuvwxyz012345")]
    [InlineData("[ ] a ^abcdefghijklmnopqrstuvwxyz0123456", null)]
    [InlineData("[ ] a ^a", null)]
    [InlineData("[ ] a ^-ab", null)]
    [InlineData("[ ] a ^_ab", null)]
    public void AnIdIsTwoToThirtyTwoCharacters(string line, string? id)
    {
        Assert.Equal(id, One(line).Id);
    }

    [Fact]
    public void ALongIdWorksInLinksAndDependencies()
    {
        TodoDocument doc = TodoParser.Parse("[ ] first ^release-notes_2027\n[ ] second << ^release-notes_2027 [[#^release-notes_2027|the notes]]\n");
        TodoTask second = doc.Tasks[1];
        Assert.Equal(["release-notes_2027"], second.After.ToArray());
        TodoMarker link = second.Markers.Single(static m => m.Type == TodoMarkerType.SheetLink);
        Assert.Equal("release-notes_2027", TodoLinks.Parse(link.Value!).Id);
        Assert.Equal("first", doc.TasksById()["release-notes_2027"].Title);
    }

    [Fact]
    public void PriorityOneIsTheLowestOfThree()
    {
        Assert.Equal(1, One("[ ] a @priority=1").Priority);
        Assert.Equal(3, One("[ ] a @priority=3").Priority);
        Assert.Equal(0, One("[ ] a @priority=4").Priority);
    }
}
