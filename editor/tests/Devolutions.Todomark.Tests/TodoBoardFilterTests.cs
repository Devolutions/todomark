namespace Devolutions.Todomark.Tests;

using System;
using System.Linq;
using Devolutions.Todomark.Views;
using Xunit;

public sealed class TodoBoardFilterTests
{
    private static TodoWorkspaceViewModel Sheet()
    {
        TodoWorkspaceViewModel sheet = new(() => new DateTime(2026, 12, 13));
        sheet.SetText("---\nset lanes = section\n---\n# Work\n[ ] Report @work -> 2026-12-15\n[x] Done @work\n# Home\n[ ] Garden -> 2026-12-20\n");
        return sheet;
    }

    [Fact]
    public void FilterKeepsBoardAndClearingRestoresLanesAndCards()
    {
        TodoWorkspaceViewModel sheet = Sheet();
        sheet.CurrentView = TodoWorkspaceViewModel.BoardKey;
        sheet.SearchText = "open @work";

        Assert.True(sheet.IsBoardView);
        Assert.Equal(["Work"], sheet.Lanes.Select(static lane => lane.Name));
        Assert.Equal(["Report"], sheet.Lanes.SelectMany(static lane => lane.Columns).SelectMany(static column => column.Rows).Select(static row => row.Task.Title));

        sheet.SearchText = string.Empty;
        Assert.True(sheet.IsBoardView);
        Assert.Equal(["Work", "Home"], sheet.Lanes.Select(static lane => lane.Name));
        Assert.Equal(3, sheet.Lanes.SelectMany(static lane => lane.Columns).Sum(static column => column.Total));
    }

    [Fact]
    public void EmptyBoardLanesRemainWhenUnfilteredAndAreOmittedWhenUnmatched()
    {
        TodoWorkspaceViewModel sheet = new(() => new DateTime(2026, 12, 13));
        sheet.SetText("---\nset lanes = section\n---\n# Work\n[ ] Report @work\n# Empty\n");
        sheet.CurrentView = TodoWorkspaceViewModel.BoardKey;

        Assert.Equal(["Work", "Empty"], sheet.Lanes.Select(static lane => lane.Name));
        Assert.All(sheet.Lanes.Single(static lane => lane.Name == "Empty").Columns, static column => Assert.Empty(column.Rows));

        sheet.SearchText = "@work";
        Assert.Equal(["Work"], sheet.Lanes.Select(static lane => lane.Name));
        Assert.Equal(["Report"], sheet.Lanes.SelectMany(static lane => lane.Columns).SelectMany(static column => column.Rows).Select(static row => row.Task.Title));

        sheet.SearchText = string.Empty;
        Assert.Equal(["Work", "Empty"], sheet.Lanes.Select(static lane => lane.Name));
    }

    [Fact]
    public void NKeyDraftStaysVisibleUntilItsEditorCloses()
    {
        TodoWorkspaceViewModel sheet = Sheet();
        sheet.CurrentView = TodoWorkspaceViewModel.BoardKey;
        sheet.SearchText = "@work";
        TodoRowViewModel source = sheet.Lanes.SelectMany(static lane => lane.Columns).SelectMany(static column => column.Rows).First();

        int draftLine = Assert.IsType<int>(sheet.AddBoardDraftAfter(source));
        TodoRowViewModel draft = sheet.Lanes.SelectMany(static lane => lane.Columns)
            .SelectMany(static column => column.Rows).Single(row => row.Line == draftLine);

        sheet.StartEdit(draft);
        Assert.True(draft.IsEditing);
        draft.EditText = "New home task";
        sheet.CommitEdit(draft);

        Assert.DoesNotContain(sheet.Lanes.SelectMany(static lane => lane.Columns)
            .SelectMany(static column => column.Rows), row => row.Task.Title == "New home task");
        Assert.Contains("[ ] New home task", sheet.Document.Lines);
    }

    [Fact]
    public void UnsupportedFilterIsVisibleAndOtherTermsStillApply()
    {
        TodoWorkspaceViewModel sheet = Sheet();
        sheet.CurrentView = TodoWorkspaceViewModel.BoardKey;
        sheet.SearchText = "open color:red";

        Assert.Contains("color:red", sheet.ViewDescription);
        Assert.Equal(2, sheet.Lanes.SelectMany(static lane => lane.Columns).Sum(static column => column.Total));
        sheet.SearchText = string.Empty;
        Assert.DoesNotContain("color:red", sheet.ViewDescription);
    }

    [Theory]
    [InlineData("open", new[] { "Report", "Garden" })]
    [InlineData("open due>=today due<+7", new[] { "Report" })]
    [InlineData("@work", new[] { "Report", "Done" })]
    public void SuggestedFiltersFindMatchingCards(string filter, string[] expected)
    {
        TodoWorkspaceViewModel sheet = Sheet();
        sheet.CurrentView = TodoWorkspaceViewModel.BoardKey;
        sheet.SearchText = filter;

        Assert.Equal(expected, sheet.Lanes.SelectMany(static lane => lane.Columns).SelectMany(static column => column.Rows).Select(static row => row.Task.Title));
    }

    [Fact]
    public void ReselectingBoardClearsItsFilterAndRefreshesCards()
    {
        TodoWorkspaceViewModel sheet = Sheet();
        sheet.CurrentView = TodoWorkspaceViewModel.BoardKey;
        sheet.SearchText = "@work";
        sheet.CurrentView = TodoWorkspaceViewModel.BoardKey;

        Assert.Empty(sheet.SearchText);
        Assert.Equal(3, sheet.Lanes.SelectMany(static lane => lane.Columns).Sum(static column => column.Total));
    }

    [Fact]
    public void FilteringOtherViewsStillUsesSearchAndReturnsOnClear()
    {
        TodoWorkspaceViewModel sheet = Sheet();
        sheet.CurrentView = TodoViews.Today;
        sheet.SearchText = "open color:red";

        Assert.Equal(TodoWorkspaceViewModel.SearchKey, sheet.CurrentView);
        Assert.Contains("color:red", sheet.ViewDescription);
        sheet.SearchText = string.Empty;
        Assert.Equal(TodoViews.Today, sheet.CurrentView);
    }

    [Fact]
    public void DueFilterUsesTheSheetsSundayWeekStart()
    {
        TodoWorkspaceViewModel sheet = new(() => new DateTime(2026, 12, 19));
        sheet.SetText("---\nset weekstart = sunday\n---\n# Work\n[ ] Weekly report -> 2026-W51\n");
        sheet.CurrentView = TodoWorkspaceViewModel.BoardKey;
        sheet.SearchText = "due=today";

        Assert.True(sheet.IsBoardView);
        Assert.Equal(["Weekly report"], sheet.Lanes.SelectMany(static lane => lane.Columns).SelectMany(static column => column.Rows).Select(static row => row.Task.Title));

        sheet.CurrentView = TodoViews.Today;
        sheet.SearchText = "due=today";
        Assert.Equal(["Weekly report"], sheet.Groups.SelectMany(static group => group.Rows).Select(static row => row.Task.Title));
    }
}
