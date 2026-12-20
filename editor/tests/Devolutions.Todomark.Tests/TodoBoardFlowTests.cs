namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using System.Linq;
using Devolutions.Todomark.Views;
using Devolutions.Todomark.Views.Resources;
using Xunit;

// The board after each edit must be the board a fresh open of the same text shows, card for card, whether the edit
// swapped cards in place or rebuilt it; and every card must hold the task of the sheet's current version.
public class TodoBoardFlowTests
{
    private static readonly DateTime Now = new(2027, 1, 12, 9, 0, 0);

    private const string Sheet = "---\nset week-starts = monday\n---\n# Work\n[ ] Plan ^plan @due=2027-01-12\n  Notes about the plan\n[ ] Build << ^plan\n[-] Write #docs\n  [x] Outline\n  [ ] Draft\n[x] Old one @done=2027-01-10\n[x] Older one @done=2027-01-09\n\n# Home\n[ ] Paint @color=red\n[ ] Garden !!\n";

    private static TodoWorkspaceViewModel Board(string text, string? lanes = null)
    {
        TodoWorkspaceViewModel sheet = new(() => Now);
        sheet.SetText(lanes == null ? text : text.Replace("set week-starts = monday", "set week-starts = monday\nset lanes = " + lanes, StringComparison.Ordinal));
        sheet.CurrentView = TodoWorkspaceViewModel.BoardKey;
        return sheet;
    }

    private static IEnumerable<TodoRowViewModel> Cards(TodoWorkspaceViewModel sheet) => sheet.Lanes.SelectMany(static l => l.Columns).SelectMany(static c => c.Rows);

    private static string Shown(TodoWorkspaceViewModel sheet) => string.Join("\n", sheet.Lanes.SelectMany(l => l.Columns.Select(c =>
        l.Name + " | " + c.Name + " " + c.CountText + (c.HasMore ? " +" : string.Empty) + "\n" + string.Join("\n", c.Rows.Select(static r =>
            "  " + r.Line + " " + r.Box + " " + r.Title + " [" + string.Join(",", r.Badges) + "] [" + string.Join(",", r.Tags.Select(static t => t.Text)) + "] ["
            + string.Join(",", r.Chips.Select(static c => c.Text)) + "] colors " + r.ColorBrushList.Count + " progress " + (r.HasProgress ? r.ProgressText : "-")
            + (r.IsBlocked ? " blocked by " + r.BlockedBy : string.Empty))))));

    private static void AssertLikeAFreshOpen(TodoWorkspaceViewModel sheet)
    {
        TodoWorkspaceViewModel fresh = new(() => Now);
        fresh.SetText(sheet.Text);
        foreach (string hidden in sheet.HiddenBoardSections)
        {
            fresh.ShowBoardSection(hidden, false);
        }

        fresh.CurrentView = TodoWorkspaceViewModel.BoardKey;
        fresh.SearchText = sheet.SearchText;
        Assert.Equal(Shown(fresh), Shown(sheet));
        foreach (TodoRowViewModel card in Cards(sheet))
        {
            Assert.Same(sheet.Document.LineInfo[card.Line].Task, card.Task);
        }
    }

    private static void Bulk(TodoWorkspaceViewModel sheet, TodoBulkAction action, string value, params string[] titles)
    {
        List<int> lines = [.. titles.Select(t => sheet.Document.AllTasks().Single(x => x.Title == t).Line)];
        sheet.SetText(string.Join("\n", TodoBulk.Apply(sheet.Document, lines, action, value, "me", Now)!));
    }

    private static TodoRowViewModel Card(TodoWorkspaceViewModel sheet, string title) => Cards(sheet).Single(r => r.Task.Title == title);

    [Theory]
    [InlineData(TodoBulkAction.Color, "blue")]
    [InlineData(TodoBulkAction.Tag, "urgent")]
    [InlineData(TodoBulkAction.Due, "2027-01-20")]
    [InlineData(TodoBulkAction.Priority, "3")]
    [InlineData(TodoBulkAction.Progress, "50")]
    [InlineData(TodoBulkAction.Person, "dana")]
    public void APanelEditOfOneCardChangesThatCardAlone(TodoBulkAction action, string value)
    {
        TodoWorkspaceViewModel sheet = Board(Sheet);
        TodoRowViewModel other = Card(sheet, "Garden");

        Bulk(sheet, action, value, "Paint");

        AssertLikeAFreshOpen(sheet);
        Assert.Same(other, Card(sheet, "Garden"));
    }

    [Fact]
    public void AColourOnSeveralCardsInSeveralColumns()
    {
        TodoWorkspaceViewModel sheet = Board(Sheet);

        Bulk(sheet, TodoBulkAction.Color, "green", "Plan", "Write", "Old one");
        AssertLikeAFreshOpen(sheet);

        Bulk(sheet, TodoBulkAction.Color, TodoUpdate.None, "Plan", "Write", "Old one");
        AssertLikeAFreshOpen(sheet);
    }

    [Fact]
    public void ANoteOrASubtaskChangesItsCard()
    {
        TodoWorkspaceViewModel sheet = Board(Sheet);

        sheet.SetText(sheet.Text.Replace("Notes about the plan", "Notes about the new plan", StringComparison.Ordinal));
        AssertLikeAFreshOpen(sheet);

        // The parent's progress counts its subtasks.
        sheet.SetText(sheet.Text.Replace("  [ ] Draft", "  [x] Draft", StringComparison.Ordinal));
        AssertLikeAFreshOpen(sheet);
    }

    [Fact]
    public void ClosingABlockerFreesTheCardWaitingForIt()
    {
        TodoWorkspaceViewModel sheet = Board(Sheet);
        Assert.True(Card(sheet, "Build").IsBlocked);

        sheet.SetTaskStatus(Card(sheet, "Plan").Task, 'x');

        AssertLikeAFreshOpen(sheet);
        Assert.False(Card(sheet, "Build").IsBlocked);
    }

    [Fact]
    public void AStatusChangeMovesTheCardToItsColumn()
    {
        TodoWorkspaceViewModel sheet = Board(Sheet);

        sheet.SetRowStatus(Card(sheet, "Garden"), '-');

        AssertLikeAFreshOpen(sheet);
        Assert.Equal('-', sheet.Lanes.SelectMany(static l => l.Columns).Single(c => c.Rows.Any(r => r.Task.Title == "Garden")).Status);
    }

    [Fact]
    public void ADragToAnotherColumnAndBackWorksOnTheCurrentSheet()
    {
        TodoWorkspaceViewModel sheet = Board(Sheet);
        Bulk(sheet, TodoBulkAction.Color, "blue", "Paint");

        // Garden was kept through the colour edit: its drag must still find its task.
        TodoBoardColumnViewModel doing = sheet.Lanes.SelectMany(static l => l.Columns).First(static c => c.Status == '-');
        Assert.True(sheet.MoveCard(Card(sheet, "Garden"), string.Empty, doing, null, after: true));
        AssertLikeAFreshOpen(sheet);

        TodoBoardColumnViewModel todo = sheet.Lanes.SelectMany(static l => l.Columns).First(static c => c.Status == ' ');
        Assert.True(sheet.MoveCard(Card(sheet, "Garden"), string.Empty, todo, Card(sheet, "Plan").Task, after: false));
        AssertLikeAFreshOpen(sheet);
        Assert.Equal("Garden", todo.Rows.Count > 0 ? sheet.Lanes.SelectMany(static l => l.Columns).First(static c => c.Status == ' ').Rows[0].Task.Title : null);
    }

    [Fact]
    public void EditingACardsTitleInPlace()
    {
        TodoWorkspaceViewModel sheet = Board(Sheet);
        Bulk(sheet, TodoBulkAction.Tag, "x", "Paint");

        TodoRowViewModel garden = Card(sheet, "Garden");
        sheet.StartEdit(garden);
        garden.EditText = "Garden and lawn !!";
        sheet.CommitEdit(garden);

        AssertLikeAFreshOpen(sheet);
        Assert.Contains(Cards(sheet), static r => r.Task.Title == "Garden and lawn");
    }

    [Fact]
    public void AddingACardToAColumn()
    {
        TodoWorkspaceViewModel sheet = Board(Sheet);
        TodoBoardColumnViewModel todo = sheet.Lanes.SelectMany(static l => l.Columns).First(static c => c.Status == ' ');

        sheet.AddCards(todo, ["Fresh card"]);

        AssertLikeAFreshOpen(sheet);
        Assert.Contains(Cards(sheet), static r => r.Task.Title == "Fresh card");
    }

    [Fact]
    public void AClosedCardsDateReordersTheDoneColumn()
    {
        TodoWorkspaceViewModel sheet = Board(Sheet);

        sheet.SetText(sheet.Text.Replace("@done=2027-01-09", "@done=2027-01-11", StringComparison.Ordinal));

        AssertLikeAFreshOpen(sheet);
        Assert.Equal("Older one", sheet.Lanes.SelectMany(static l => l.Columns).First(static c => c.Status == 'x').Rows[0].Task.Title);
    }

    [Fact]
    public void ABigDoneColumnShowsItsLatestAndMoreOnAsk()
    {
        string many = string.Concat(Enumerable.Range(1, 45).Select(static i => "[x] Done " + i + " @done=2026-12-" + (i % 28 + 1).ToString("00", System.Globalization.CultureInfo.InvariantCulture) + "\n"));
        TodoWorkspaceViewModel sheet = Board("# Work\n[ ] Open\n" + many);
        TodoBoardColumnViewModel done = sheet.Lanes.Single().Columns.Single(static c => c.Status == 'x');
        Assert.Equal(45, done.Total);
        Assert.Equal(TodoBoardColumnViewModel.ClosedLimit, done.Rows.Count);
        Assert.True(done.HasMore);

        done.ShowMoreCommand.Execute(null);
        done = sheet.Lanes.Single().Columns.Single(static c => c.Status == 'x');
        Assert.Equal(45, done.Rows.Count);

        // An edit keeps the column opened.
        Bulk(sheet, TodoBulkAction.Color, "red", "Done 3");
        Assert.Equal(45, sheet.Lanes.Single().Columns.Single(static c => c.Status == 'x').Rows.Count);
    }

    [Fact]
    public void UppercaseXIsDone()
    {
        TodoWorkspaceViewModel sheet = Board("# Work\n[ ] Open\n[X] Shipped\n[x] Also\n");

        Assert.Equal(2, sheet.Lanes.Single().Columns.Single(static c => c.Status == 'x').Total);
    }

    [Fact]
    public void ASearchedBoardStaysFilteredThroughAnEdit()
    {
        TodoWorkspaceViewModel sheet = Board(Sheet);
        sheet.SearchText = "Paint";

        Bulk(sheet, TodoBulkAction.Color, "blue", "Paint");
        AssertLikeAFreshOpen(sheet);

        // An edit that makes a card match the search shows it.
        sheet.SetText(sheet.Text.Replace("[ ] Garden !!", "[ ] Garden Paint !!", StringComparison.Ordinal));
        AssertLikeAFreshOpen(sheet);
        Assert.Equal(2, Cards(sheet).Count());
    }

    [Fact]
    public void LanesBySectionFollowARenamedHeadingAndAHiddenSection()
    {
        TodoWorkspaceViewModel sheet = Board(Sheet, "section");
        Bulk(sheet, TodoBulkAction.Color, "blue", "Plan");
        AssertLikeAFreshOpen(sheet);

        sheet.SetText(sheet.Text.Replace("# Home", "# House", StringComparison.Ordinal));
        AssertLikeAFreshOpen(sheet);
        Assert.Contains(sheet.Lanes, static l => l.Name == "House");

        sheet.ShowBoardSection("House", false);
        Bulk(sheet, TodoBulkAction.Color, "red", "Build");
        AssertLikeAFreshOpen(sheet);
        Assert.DoesNotContain(sheet.Lanes, static l => l.Name == "House");
    }

    [Fact]
    public void AHeaderChangeRebuildsTheBoard()
    {
        TodoWorkspaceViewModel sheet = Board(Sheet);

        sheet.SetText(sheet.Text.Replace("set week-starts = monday", "set week-starts = monday\nstatus = ! blocked active\nstatus = r ready active", StringComparison.Ordinal));

        AssertLikeAFreshOpen(sheet);
    }

    [Fact]
    public void ALineAddedOrRemovedRebuildsTheBoard()
    {
        TodoWorkspaceViewModel sheet = Board(Sheet);

        sheet.SetText(sheet.Text.Replace("[ ] Garden !!\n", "[ ] Garden !!\n[ ] Fence\n", StringComparison.Ordinal));
        AssertLikeAFreshOpen(sheet);

        sheet.SetText(sheet.Text.Replace("  Notes about the plan\n", string.Empty, StringComparison.Ordinal));
        AssertLikeAFreshOpen(sheet);
    }

    [Fact]
    public void TheRawButtonSaysWhyOutsideTheList()
    {
        TodoWorkspaceViewModel sheet = Board(Sheet);
        Assert.Equal(WorkspaceStrings.Toolbar_Raw_ListOnly, sheet.RawTip);

        sheet.CurrentView = TodoWorkspaceViewModel.ListKey;
        Assert.Equal(WorkspaceStrings.Toolbar_Raw_Tip, sheet.RawTip);
    }
}
