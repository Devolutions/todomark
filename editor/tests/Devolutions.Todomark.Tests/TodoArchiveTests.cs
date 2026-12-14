namespace Devolutions.Todomark.Tests;

using System;
using System.IO;
using System.Linq;

public sealed class TodoArchiveTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 13, 14, 5, 0);

    private const string Sheet = "---\nset done = bottom\nset archive-after = 7d\n---\n# Work\n[ ] Open one\n\n# Done\n[x] Old @done=2026-12-01T09:00 @from=Work\n    > a note\n[x] Fresh @done=2026-12-12T09:00 @from=Work\n[x] No stamp\n";

    private readonly string folder = Path.Combine(Path.GetTempPath(), "todomark-archive-" + Guid.NewGuid().ToString("N"));

    public TodoArchiveTests()
    {
        Directory.CreateDirectory(this.folder);
    }

    public void Dispose()
    {
        Directory.Delete(this.folder, true);
    }

    [Theory]
    [InlineData("7d", 7 * 24)]
    [InlineData("2w", 14 * 24)]
    [InlineData("12h", 12)]
    public void ArchiveAfterReadsADuration(string value, int hours)
    {
        TodoDocument doc = TodoParser.Parse("---\nset archive-after = " + value + "\n---\n");

        Assert.Equal(TimeSpan.FromHours(hours), TodoArchive.ArchiveAfter(doc));
    }

    [Theory]
    [InlineData("off")]
    [InlineData("soon")]
    [InlineData("")]
    public void ArchiveAfterIsNullWhenOffOrNotADuration(string value)
    {
        TodoDocument doc = TodoParser.Parse("---\nset archive-after = " + value + "\n---\n");

        Assert.Null(TodoArchive.ArchiveAfter(doc));
        Assert.Empty(TodoArchive.Due(doc, Now));
    }

    [Fact]
    public void DueIsTheClosedTopLevelTasksClosedLongEnoughAndNeverOneWithoutDone()
    {
        TodoDocument doc = TodoParser.Parse(Sheet + "[ ] Reopened @done=2026-11-01\n[x] Parent @done=2026-11-01\n    [x] Child @done=2026-11-01\n");

        Assert.Equal(["Old", "Parent"], TodoArchive.Due(doc, Now).Select(static t => t.Title.Split(' ')[0]).ToList());
    }

    [Fact]
    public void ADateOnlyDoneCountsFromMidnight()
    {
        TodoDocument doc = TodoParser.Parse("---\nset archive-after = 7d\n---\n[x] A @done=2026-12-06\n[x] B @done=2026-12-07\n");

        Assert.Equal(["A"], TodoArchive.Due(doc, new DateTime(2026, 12, 13, 0, 0, 0)).Select(static t => t.Title).ToList());
    }

    [Fact]
    public void MoveAppendsTheBlockUnderTheDayItWasClosedAndTidiesTheDoneSection()
    {
        TodoDocument doc = TodoParser.Parse(Sheet);

        TodoArchiveResult result = TodoArchive.Move(doc, string.Empty, TodoArchive.Due(doc, Now), Now);

        Assert.Equal(1, result.Count);
        Assert.Equal("---\nset done = bottom\nset archive-after = 7d\n---\n# Work\n[ ] Open one\n\n# Done\n[x] Fresh @done=2026-12-12T09:00 @from=Work\n[x] No stamp\n", result.SheetText);
        Assert.Equal("# 2026-12-01\n[x] Old @done=2026-12-01T09:00 @from=Work\n    > a note\n", result.ArchiveText);
    }

    [Fact]
    public void MoveJoinsAnExistingDayHeadingAndAddsNewDaysAtTheEnd()
    {
        TodoDocument doc = TodoParser.Parse("[x] A @done=2026-12-01T09:00\n[x] B @done=2026-11-30\n[x] C @done=2026-12-01T18:30\n");
        const string Archive = "# 2026-12-01\n[x] Earlier\n\n# Later heading\ntext\n";

        TodoArchiveResult result = TodoArchive.Move(doc, Archive, doc.Tasks, Now);

        Assert.Equal(3, result.Count);
        Assert.Equal(string.Empty, result.SheetText);
        Assert.Equal("# 2026-12-01\n[x] Earlier\n[x] A @done=2026-12-01T09:00\n[x] C @done=2026-12-01T18:30\n\n# Later heading\ntext\n\n# 2026-11-30\n[x] B @done=2026-11-30\n", result.ArchiveText);
    }

    [Fact]
    public void MoveUsesTheDayOfTheMoveWhenThereIsNoDoneAndKeepsTags()
    {
        TodoDocument doc = TodoParser.Parse("# Work\n[x] Plain @@ops @waiting\n[ ] Open\n");

        TodoArchiveResult result = TodoArchive.Move(doc, "# Old\n", doc.Tasks, Now);

        Assert.Equal(1, result.Count);
        Assert.Equal("# Work\n[ ] Open\n", result.SheetText);
        Assert.Equal("# Old\n\n# 2026-12-13\n[x] Plain @@ops @waiting\n", result.ArchiveText);
    }

    [Fact]
    public void MoveKeepsTheLineEndingsAndSkipsOpenTasksAndSubtasks()
    {
        TodoDocument doc = TodoParser.Parse("[ ] Open\r\n    [x] Child\r\n[x] Closed @done=2026-12-01\r\n");

        TodoArchiveResult result = TodoArchive.Move(doc, string.Empty, doc.AllTasks(), Now);

        Assert.Equal("[ ] Open\r\n    [x] Child\r\n", result.SheetText);
        Assert.Equal("# 2026-12-01\r\n[x] Closed @done=2026-12-01\r\n", result.ArchiveText);
    }

    [Fact]
    public void MovingTheLastTaskOutOfDoneRemovesTheHeadingAndTheBlankLineBeforeIt()
    {
        TodoDocument doc = TodoParser.Parse("---\nset done = bottom\n---\n# Work\n[ ] Open one\n\n# Done\n[x] Old @done=2026-12-01 @from=Work\n");

        TodoArchiveResult result = TodoArchive.Move(doc, string.Empty, doc.Tasks.Where(static t => t.IsClosed), Now);

        Assert.Equal("---\nset done = bottom\n---\n# Work\n[ ] Open one\n", result.SheetText);
    }

    [Fact]
    public void TheArchiveFileComesFromTheSettingOrTheSheetName()
    {
        string sheet = Path.Combine(this.folder, "work.todomark");

        Assert.Equal(Path.Combine(this.folder, "work.archive.todomark"), TodoArchive.ArchivePath(TodoParser.Parse("[ ] A\n"), sheet));
        Assert.Equal(Path.Combine(this.folder, "notes.archive"), TodoArchive.ArchivePath(TodoParser.Parse("[ ] A\n"), Path.Combine(this.folder, "notes")));
        Assert.Equal(Path.Combine(this.folder, "old file.todomark"), TodoArchive.ArchivePath(TodoParser.Parse("---\nset archive = old file.todomark\n---\n"), sheet));
        Assert.Equal(Path.Combine(this.folder, "older.todomark"), TodoArchive.ArchivePath(TodoParser.Parse("---\narchive older.todomark\n---\n"), sheet));
        Assert.Equal(Path.Combine(this.folder, "sub", "a.todomark"), TodoArchive.ArchivePath(TodoParser.Parse("---\nset archive = sub/a.todomark\n---\n"), sheet));
        Assert.Null(TodoArchive.ArchivePath(TodoParser.Parse("---\nset archive = ../elsewhere.todomark\n---\n"), sheet));
    }

    [Fact]
    public void RunMovesDueTasksThroughBothFilesAndASecondRunDoesNothing()
    {
        string sheet = Path.Combine(this.folder, "work.todomark");
        File.WriteAllText(sheet, Sheet);
        File.WriteAllText(Path.Combine(this.folder, "work.archive.todomark"), "# 2026-12-01\n[x] Earlier\n");

        Assert.Equal(1, TodoArchive.Run(sheet, Now));

        Assert.Equal("---\nset done = bottom\nset archive-after = 7d\n---\n# Work\n[ ] Open one\n\n# Done\n[x] Fresh @done=2026-12-12T09:00 @from=Work\n[x] No stamp\n", File.ReadAllText(sheet));
        Assert.Equal("# 2026-12-01\n[x] Earlier\n[x] Old @done=2026-12-01T09:00 @from=Work\n    > a note\n", File.ReadAllText(Path.Combine(this.folder, "work.archive.todomark")));
        Assert.Equal(0, TodoArchive.Run(sheet, Now));
    }

    [Fact]
    public void RunDoesNothingWithoutTheSettingAndCreatesNoFile()
    {
        string sheet = Path.Combine(this.folder, "work.todomark");
        File.WriteAllText(sheet, "[x] Old @done=2020-01-01\n");

        Assert.Equal(0, TodoArchive.Run(sheet, Now));

        Assert.Equal("[x] Old @done=2020-01-01\n", File.ReadAllText(sheet));
        Assert.False(File.Exists(Path.Combine(this.folder, "work.archive.todomark")));
    }

    [Fact]
    public void ARetryAfterAHalfFinishedRunDoesNotDuplicateTheArchivedBlock()
    {
        string sheet = Path.Combine(this.folder, "work.todomark");
        File.WriteAllText(sheet, "---\nset archive-after = 1d\n---\n[x] Old @done=2026-12-01\n");
        File.WriteAllText(Path.Combine(this.folder, "work.archive.todomark"), "# 2026-12-01\n[x] Old @done=2026-12-01\n");

        Assert.Equal(1, TodoArchive.Run(sheet, Now));

        Assert.Equal("# 2026-12-01\n[x] Old @done=2026-12-01\n", File.ReadAllText(Path.Combine(this.folder, "work.archive.todomark")));
        Assert.Equal("---\nset archive-after = 1d\n---\n", File.ReadAllText(sheet));
    }
}
