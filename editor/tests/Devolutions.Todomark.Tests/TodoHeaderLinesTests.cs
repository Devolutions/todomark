namespace Devolutions.Todomark.Tests;

using System.Collections.Generic;
using Xunit;

public class TodoHeaderLinesTests
{
    private static readonly List<string> Header = ["status ! blocked active", "set vim.fold = on", "lanes section", "view Ops = @@ops", "view Blocked = [!]", "set done = bottom"];

    [Fact]
    public void SettingAValueReplacesItsLineInPlace()
    {
        List<string> lines = TodoHeaderLines.Set(Header, "done", "in-place");

        Assert.Equal(["status ! blocked active", "set vim.fold = on", "lanes section", "view Ops = @@ops", "view Blocked = [!]", "set done = in-place"], lines);
    }

    [Fact]
    public void AnOldBareLineBecomesASetLine()
    {
        List<string> lines = TodoHeaderLines.Set(Header, "lanes", "category");

        Assert.Equal("set lanes = category", lines[2]);
        Assert.Equal("category", TodoHeaderLines.Value(lines, "lanes"));
    }

    [Fact]
    public void ANewSettingGoesAtTheEndAndAnEmptyValueRemovesIt()
    {
        List<string> added = TodoHeaderLines.Set(Header, "inbox", "Capture");
        Assert.Equal("set inbox = Capture", added[^1]);

        Assert.Equal(Header, TodoHeaderLines.Set(added, "inbox", null));
        Assert.Null(TodoHeaderLines.Value(TodoHeaderLines.Set(Header, "done", ""), "done"));
    }

    [Fact]
    public void DuplicateSettingLinesCollapseToOne()
    {
        List<string> lines = TodoHeaderLines.Set(["set inbox = A", "view X = y", "set inbox = B"], "inbox", "C");

        Assert.Equal(["set inbox = C", "view X = y"], lines);
    }

    [Fact]
    public void StatusesAreAddedAfterTheOthersAndReplacedByCharacter()
    {
        List<string> added = TodoHeaderLines.SetStatus(Header, 'r', "released", TodoStatusKind.Closed);
        Assert.Equal("status r released closed", added[1]);

        List<string> renamed = TodoHeaderLines.SetStatus(added, '!', "stuck", TodoStatusKind.Active);
        Assert.Equal("status ! stuck active", renamed[0]);

        Assert.DoesNotContain("status ! stuck active", TodoHeaderLines.RemoveStatus(renamed, '!'));
    }

    [Fact]
    public void ViewsAreAddedRenamedMovedAndRemoved()
    {
        List<string> added = TodoHeaderLines.SetView(Header, null, "Mine", "#me")!;
        Assert.Equal("view Mine = #me", added[5]);

        Assert.Null(TodoHeaderLines.SetView(added, null, "ops", "x"));
        Assert.Equal("view Team = @@ops", TodoHeaderLines.SetView(added, "Ops", "Team", "@@ops")![3]);

        List<string> moved = TodoHeaderLines.MoveView(added, "Mine", -1);
        Assert.Equal(["view Ops = @@ops", "view Mine = #me", "view Blocked = [!]"], moved.GetRange(3, 3));
        Assert.Equal(moved, TodoHeaderLines.MoveView(TodoHeaderLines.MoveView(moved, "Ops", -1), "Ops", 0));

        Assert.DoesNotContain("view Ops = @@ops", TodoHeaderLines.RemoveView(added, "Ops"));
    }

    [Fact]
    public void ForeignLinesAreTheUnknownSettingsAndKeys()
    {
        List<TodoForeignLine> foreign = TodoHeaderLines.Foreign([.. Header, "mobile.sort due", "todomark 0.4"]);

        Assert.Equal([new TodoForeignLine("vim.fold", "set vim.fold = on"), new TodoForeignLine("mobile.sort", "mobile.sort due")], foreign);
    }

    [Fact]
    public void ChangesCountLinesOnce()
    {
        Assert.Equal(0, TodoHeaderLines.Changes(Header, Header));
        Assert.Equal(1, TodoHeaderLines.Changes(Header, TodoHeaderLines.Set(Header, "done", "in-place")));
        Assert.Equal(2, TodoHeaderLines.Changes(Header, TodoHeaderLines.Set(TodoHeaderLines.Set(Header, "inbox", "A"), "enter", "newline")));
    }
}
