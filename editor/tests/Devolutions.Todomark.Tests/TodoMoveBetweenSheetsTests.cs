namespace Devolutions.Todomark.Tests;

using System;
using System.IO;
using System.Linq;
using Xunit;

public sealed class TodoMoveBetweenSheetsTests
{
    [Fact]
    public void ABlockFromAnotherSheetLandsInTheInboxAtTheTopLevel()
    {
        TodoDocument doc = TodoParser.Parse("# Inbox\n[ ] Existing\n\n# Later\n[ ] Other\n");

        (System.Collections.Generic.List<string> lines, int line) = TodoActions.ReceiveBlock(doc, ["    [ ] Moved", "        [ ] Its subtask"]);

        Assert.Equal(["# Inbox", "[ ] Existing", "[ ] Moved", "    [ ] Its subtask", "", "# Later", "[ ] Other", ""], lines);
        Assert.Equal(2, line);
    }

    [Fact]
    public void ASheetWithoutAnInboxGetsOne()
    {
        TodoDocument doc = TodoParser.Parse("# Work\n[ ] Existing\n");

        (System.Collections.Generic.List<string> lines, int line) = TodoActions.ReceiveBlock(doc, ["[x] Moved @done=2026-12-15"]);

        Assert.Equal("[x] Moved @done=2026-12-15", lines[line]);
        Assert.Equal("# Inbox", lines[line - 1]);
        Assert.Equal("[ ] Existing", lines[1]);
    }

    [Fact]
    public void ATabbedSubtaskStaysUnderASpaceIndentedParent()
    {
        TodoDocument doc = TodoParser.Parse("# Inbox\n");

        (System.Collections.Generic.List<string> lines, int line) = TodoActions.ReceiveBlock(doc, ["  [ ] Parent", "\t[ ] Child"]);

        Assert.Equal("[ ] Parent", lines[line]);
        Assert.Equal("  [ ] Child", lines[line + 1]);
        TodoDocument after = TodoParser.Parse(string.Join("\n", lines));
        Assert.Equal("Parent", after.AllTasks().Single(static t => t.Title == "Child").Parent?.Title);
    }

    [Fact]
    public void BlankLinesAloneMoveNothingAndMakeNoInbox()
    {
        TodoDocument doc = TodoParser.Parse("# Work\n[ ] Existing\n");

        (System.Collections.Generic.List<string> lines, int line) = TodoActions.ReceiveBlock(doc, ["", "   "]);

        Assert.Equal(-1, line);
        Assert.Equal(doc.Lines, lines);
    }

    [Fact]
    public void MergedGroupsFollowTheViewsOrderAndRowsSortByDate()
    {
        DateTime now = new(2026, 12, 15);
        TodoDocument a = TodoParser.Parse("[ ] A later -> 2027-03-01\n");
        TodoDocument b = TodoParser.Parse("[ ] B overdue -> 2026-12-01\n[ ] B sooner -> 2027-02-01\n");

        Assert.True(TodoViews.GroupOrder(TodoViews.Planned, "Overdue") < TodoViews.GroupOrder(TodoViews.Planned, "Later"));
        Assert.Equal(int.MaxValue, TodoViews.GroupOrder(TodoViews.Planned, "Something else"));

        var rows = new[] { (Task: a.Tasks[0], Doc: a), (Task: b.Tasks[1], Doc: b) };
        var ordered = TodoViews.OrderInGroup(TodoViews.Planned, rows, static r => r.Task, static r => r.Doc, now);
        Assert.Equal(["B sooner", "A later"], ordered.Select(static r => r.Task.Title));
    }

    [Fact]
    public void ArchivingEveryClosedTaskIgnoresArchiveAfterAndKeepsOpenOnes()
    {
        string folder = Path.Combine(Path.GetTempPath(), "todomark-archive-all-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string sheet = Path.Combine(folder, "Big.todomark");
            File.WriteAllText(sheet, "# Work\n[ ] Open\n[x] Old @done=2020-01-02\n[x] New @done=2026-12-14\n    [ ] Its subtask\n");

            int moved = TodoArchive.Run(sheet, new DateTime(2026, 12, 15), allClosed: true);

            Assert.Equal(2, moved);
            Assert.Equal("# Work\n[ ] Open\n", File.ReadAllText(sheet));
            string archive = File.ReadAllText(Path.Combine(folder, "Big.archive.todomark"));
            Assert.Contains("# 2020-01-02\n[x] Old @done=2020-01-02", archive, StringComparison.Ordinal);
            Assert.Contains("# 2026-12-14\n[x] New @done=2026-12-14\n    [ ] Its subtask", archive, StringComparison.Ordinal);

            // Without allClosed and no "archive-after", nothing is due.
            File.WriteAllText(sheet, "[x] Done @done=2020-01-02\n");
            Assert.Equal(0, TodoArchive.Run(sheet, new DateTime(2026, 12, 15)));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
