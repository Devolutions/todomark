namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using System.Linq;
using Devolutions.Todomark.Views;
using Xunit;

// The desktop's add box and the phone's capture line write the same sheet: a section picked on either side gets the line
// at the same place, so a sheet edited on both reads the same.
public sealed class TodoDesktopMobileTests
{
    private const string Sheet = "# Project\n[ ] Plan\n## Subtasks\n[ ] Buy paint\n\nKitchen\n[ ] Cupboards\n\n# Later\n[ ] Garden\n\n# Done\n[x] Old\n";

    public static TheoryData<int> Sections()
    {
        TheoryData<int> data = [];
        for (int i = 0; i < TodoOutline.Build(TodoParser.Parse(Sheet)).Count; i++)
        {
            data.Add(i);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Sections))]
    public void TheAddBoxAndTheCaptureLineAddAtTheSamePlace(int index)
    {
        TodoDocument doc = TodoParser.Parse(Sheet);
        TodoOutlineEntry section = TodoOutline.Build(doc)[index];
        (List<string> phone, int phoneLine) = TodoActions.AddTo(doc, section.Name, "Milk", new DateTime(2026, 12, 20));

        TodoWorkspaceViewModel desk = new(() => new DateTime(2026, 12, 20));
        desk.SetText(Sheet);
        desk.QuickAddCaretLine = section.Line;
        desk.QuickAddText = "Milk";
        desk.QuickAddCommand.Execute(null);

        List<string> lines = [.. desk.Text.Split('\n')];
        Assert.Equal(phoneLine, lines.IndexOf("[ ] Milk"));
        Assert.Equal(string.Join('\n', phone), desk.Text);
    }

    [Fact]
    public void AHeadingKeepsTheLineAboveItsSubheading()
    {
        TodoWorkspaceViewModel desk = new(() => new DateTime(2026, 12, 20));
        desk.SetText(Sheet);
        desk.QuickAddCaretLine = 0;
        desk.QuickAddText = "Milk";
        desk.QuickAddCommand.Execute(null);

        Assert.StartsWith("# Project\n[ ] Plan\n[ ] Milk\n## Subtasks\n", desk.Text, StringComparison.Ordinal);
    }

    // With no section picked, the desktop adds where the phone's capture line says it will: here the first section, no
    // "# Inbox" made by surprise.
    [Fact]
    public void NoSectionPickedGoesWhereThePhoneShows()
    {
        TodoDocument doc = TodoParser.Parse(Sheet);
        string? phone = TodoOutline.DefaultAddSection(doc, TodoOutline.Build(doc));

        Assert.Equal("Project", phone);
        Assert.Equal(TodoActions.AddTo(doc, phone, "Milk", new DateTime(2026, 12, 20)).Lines, TodoActions.QuickAdd(doc, "Milk", new DateTime(2026, 12, 20)));
    }

    // Two sections of one name, a title line first: both apps pick the first in the sheet's order.
    [Fact]
    public void ANameSharedByATitleAndAHeadingTakesTheFirst()
    {
        TodoDocument doc = TodoParser.Parse("Work\n[ ] A\n\n# Work\n[ ] B\n");

        (List<string> lines, int line) = TodoActions.AddTo(doc, "Work", "Milk", new DateTime(2026, 12, 20));

        Assert.Equal(2, line);
        Assert.Equal(lines, TodoActions.QuickAdd(doc, "Milk", new DateTime(2026, 12, 20)));
    }

    // A sheet without sections that sets its inbox: the tray box makes it, as the phone does, rather than adding at the top.
    [Fact]
    public void TheTrayBoxMakesTheInboxASectionlessSheetSets()
    {
        TodoWorkspaceViewModel desk = new(() => new DateTime(2026, 12, 20));
        desk.SetText("---\nset inbox = Later\n---\n[ ] A\n");

        string target = desk.AddFromOutside("Milk", null);

        Assert.Equal("Later", target);
        Assert.EndsWith("# Later\n[ ] Milk\n", desk.Text, StringComparison.Ordinal);
    }

    // Today on the phone (Home's badge, the list's Today chip) is the desktop's Today view: a scheduled day reached and a
    // week due in its last day count; a task not started yet does not.
    [Theory]
    [InlineData("[ ] Call @scheduled=2026-12-18", true)]
    [InlineData("[ ] Report -> 2026-W51", true)]
    [InlineData("[ ] Report -> 2026-W52", false)]
    [InlineData("[ ] Later @start=2026-12-25 -> 2026-12-19", false)]
    [InlineData("[ ] Picked @day=2026-12-20", true)]
    [InlineData("[x] Done -> 2026-12-19", false)]
    public void TodayMatchesTheDesktopView(string line, bool today)
    {
        DateTime now = new(2026, 12, 20, 9, 0, 0);
        TodoDocument doc = TodoParser.Parse("# Tasks\n" + line + "\n");
        TodoTask task = doc.AllTasks().Single();

        bool inView = TodoViews.Build(doc, TodoViews.Today, now).Where(g => g.Name != "Plan my day").SelectMany(g => g.Tasks).Contains(task);

        Assert.Equal(today, TodoPlanning.IsToday(task, now, TodoPlanning.WeekStartsSunday(doc)));
        Assert.Equal(today, inView);
    }
}
