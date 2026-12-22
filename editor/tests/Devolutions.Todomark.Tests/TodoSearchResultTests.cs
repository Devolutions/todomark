namespace Devolutions.Todomark.Tests;

using System.Collections.Generic;
using System.Linq;
using Devolutions.Todomark.Views;
using Xunit;

public class TodoSearchResultTests
{
    private const string Sheet = "# TODO\n[ ] Buy milk\n[ ] !! Check the recording\n\n# DONE\n[x] Session recording\n";

    private static TodoWorkspaceViewModel Open(string text)
    {
        TodoWorkspaceViewModel sheet = new();
        sheet.SetText(text);
        return sheet;
    }

    [Fact]
    public void ASearchResultOpensItsLine()
    {
        TodoWorkspaceViewModel sheet = Open(Sheet);
        List<int> shown = [];
        sheet.RevealLineRequested += (_, line) => shown.Add(line);
        foreach (int at in (int[])[0, 1])
        {
            sheet.SearchText = "recording";
            List<TodoRowViewModel> rows = [.. sheet.Groups.SelectMany(static g => g.Rows)];
            Assert.Equal(2, rows.Count);
            Assert.All(rows, static r => Assert.True(r.IsSearchResult));
            sheet.OpenInListCommand.Execute(rows[at]);
            Assert.True(sheet.IsListView);
        }

        Assert.Equal([2, 5], shown);
    }

    [Fact]
    public void AResultOfAnotherSheetIsOneToo()
    {
        TodoWorkspaceViewModel other = Open("[ ] recording there\n");
        TodoWorkspaceViewModel sheet = Open(Sheet);
        sheet.OtherSheets = () => [other];
        sheet.SearchText = "recording";
        sheet.AllSheets = true;
        List<TodoRowViewModel> rows = [.. sheet.Groups.SelectMany(static g => g.Rows)];
        Assert.Equal(3, rows.Count);
        Assert.All(rows, static r => Assert.True(r.IsSearchResult));
    }

    [Fact]
    public void ARowOfAnotherViewIsStillEditedWhereItIs()
    {
        TodoWorkspaceViewModel sheet = Open(Sheet);
        sheet.CurrentView = TodoViews.Important;
        TodoRowViewModel row = Assert.Single(sheet.Groups.SelectMany(static g => g.Rows));
        Assert.False(row.IsSearchResult);
    }
}
