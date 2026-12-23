namespace Devolutions.Todomark.Tests;

using System;
using System.Linq;
using Xunit;

public class TodoCalendarTests
{
    private static readonly DateTime Now = new(2026, 12, 18, 10, 0, 0);

    private const string Sheet = """
        # Work
        [ ] Notes -> 2026-12-18 @at=09:00 ~1.5h
        [ ] Demo -> 2026-12-18 @at=10:00
        [ ] Proofread -> 2026-12-18
        [x] Closed -> 2026-12-18
        [ ] Later -> 2026-12-28
        [ ] Loose task !!
        # Ideas
        [ ] Café idea
        [ ] Planned one @scheduled=2026-12-17
        """;

    private static TodoDocument Doc(string text = Sheet) => TodoParser.Parse(text.Replace("\r\n", "\n"));

    [Fact]
    public void WeekShowsOpenTasksWithADay()
    {
        var items = TodoCalendar.Between(Doc(), new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 20));
        Assert.Equal(["Planned one", "Proofread", "Notes", "Demo"], items.Select(i => i.Task.Title));
        Assert.Null(items[1].At);
        Assert.Equal(new TimeOnly(9, 0), items[2].At);
        Assert.Equal(90, items[2].Minutes);
        Assert.Equal(TodoCalendar.DefaultMinutes, items[3].Minutes);
    }

    [Fact]
    public void UndatedAreGroupedBySectionAndSearched()
    {
        var all = TodoCalendar.Undated(Doc(), string.Empty, Now);
        Assert.Equal(["Work", "Ideas"], all.Select(g => g.Section));
        Assert.Equal(["Loose task"], all[0].Tasks.Select(t => t.Title));

        var found = TodoCalendar.Undated(Doc(), "cafe", Now);
        Assert.Equal("Café idea", Assert.Single(Assert.Single(found).Tasks).Title);
    }

    [Fact]
    public void ScheduleWritesTheDayAndTheTime()
    {
        TodoDocument doc = Doc();
        TodoTask loose = doc.Tasks.First(t => t.Title == "Loose task");
        var lines = TodoCalendar.Schedule(doc, loose, new DateOnly(2026, 12, 21), new TimeOnly(14, 30));
        Assert.Equal("[ ] Loose task !! -> 2026-12-21 @at=14:30", lines[loose.Line]);

        doc = TodoParser.Parse(string.Join("\n", lines));
        TodoTask moved = doc.Tasks.First(t => t.Title == "Loose task");
        lines = TodoCalendar.Schedule(doc, moved, new DateOnly(2026, 12, 22), null);
        Assert.Equal("[ ] Loose task !! -> 2026-12-22", lines[moved.Line]);

        doc = TodoParser.Parse(string.Join("\n", lines));
        lines = TodoCalendar.Schedule(doc, doc.Tasks.First(t => t.Title == "Loose task"), null, null);
        Assert.Equal("[ ] Loose task !!", lines[moved.Line]);
    }

    [Fact]
    public void ClearingADayRemovesAScheduledDayToo()
    {
        TodoDocument doc = Doc();
        TodoTask planned = doc.Tasks.First(t => t.Title == "Planned one");
        Assert.Equal("[ ] Planned one", TodoCalendar.Schedule(doc, planned, null, null)[planned.Line]);
    }

    [Fact]
    public void ADayReplacesTheScheduledDay()
    {
        TodoDocument doc = Doc("[ ] Report @scheduled=2026-12-15 -> 2026-12-31\n");
        Assert.Equal("[ ] Report -> 2026-12-21", TodoCalendar.Schedule(doc, doc.Tasks[0], new DateOnly(2026, 12, 21), null)[0]);
    }

    [Fact]
    public void BadgesReadAsPlainWords()
    {
        static string Plain(string text) => TodoLabels.Plain(TodoParser.Parse("[ ] " + text).Tasks[0]);
        Assert.Equal("Certificates · Generate", Plain("{Certificates} Generate"));
        Assert.Equal("Certificates · Generate", Plain("Generate {Certificates} @ops"));
        Assert.Equal("Plain", Plain("Plain"));
        Assert.Equal("{Only}", Plain("{Only}"));
    }

    [Fact]
    public void EstimateIsWrittenShort()
    {
        TodoDocument doc = Doc();
        TodoTask demo = doc.Tasks.First(t => t.Title == "Demo");
        Assert.EndsWith("~2h", TodoCalendar.SetEstimate(doc, demo, 120)[demo.Line]);
        Assert.EndsWith("~30m", TodoCalendar.SetEstimate(doc, demo, 30)[demo.Line]);
        TodoTask notes = doc.Tasks.First(t => t.Title == "Notes");
        Assert.DoesNotContain("~", TodoCalendar.SetEstimate(doc, notes, null)[notes.Line]);
        Assert.Equal("1.5h", TodoCalendar.EstimateText(90));
    }

    [Fact]
    public void OverlappingTasksShareTheWidth()
    {
        var items = TodoCalendar.Between(Doc(), new DateOnly(2026, 12, 18), new DateOnly(2026, 12, 18));
        var placed = TodoCalendar.Layout(items);
        Assert.Equal(2, placed.Count);
        Assert.Equal((0, 2), (placed[0].Lane, placed[0].Lanes));
        Assert.Equal((1, 2), (placed[1].Lane, placed[1].Lanes));
    }

    [Fact]
    public void WeekStartAndSnap()
    {
        Assert.Equal(new DateOnly(2026, 12, 14), TodoCalendar.WeekStart(new DateOnly(2026, 12, 18)));
        Assert.Equal(new DateOnly(2026, 12, 13), TodoCalendar.WeekStart(new DateOnly(2026, 12, 18), weekStartsSunday: true));
        Assert.Equal(new DateOnly(2026, 11, 30), TodoCalendar.MonthGridStart(new DateOnly(2026, 12, 18)));
        Assert.Equal(new TimeOnly(14, 30), TodoCalendar.Snap(14.7, 7, 20));
        Assert.Equal(new TimeOnly(19, 30), TodoCalendar.Snap(23, 7, 20));
        Assert.Equal(new TimeOnly(7, 0), TodoCalendar.Snap(3, 7, 20));
    }
}
