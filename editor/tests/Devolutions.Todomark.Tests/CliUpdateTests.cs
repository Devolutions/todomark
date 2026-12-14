namespace Devolutions.Todomark.Tests;

using System;
using System.IO;
using Devolutions.Todomark.Cli;

public sealed class CliUpdateTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 14, 10, 0, 0); // a Monday

    private const string Sheet = "# Work\r\n[ ] Write report -> 2026-12-20 ! @@ops #ana ^rep https://example.com/x\r\n    > 2026-12-01 me: started\r\n[ ] Call Bob\r\n\r\n# Inbox\r\n[ ] Buy milk\r\n";

    private readonly string path = Path.Combine(Path.GetTempPath(), "todomark-update-" + Guid.NewGuid().ToString("N") + ".todo");

    public CliUpdateTests()
    {
        File.WriteAllText(this.path, Sheet);
    }

    public void Dispose()
    {
        File.Delete(this.path);
    }

    private string Text => File.ReadAllText(this.path);

    private int Run(params string[] args) => TodoCli.Run([.. args, "--file", this.path], new StringWriter(), new StringWriter(), Now);

    [Fact]
    public void TitleChangesTheWordsAndKeepsEveryMarker()
    {
        Assert.Equal(0, this.Run("update", "^rep", "--title", "Write the Q1 report"));
        Assert.Contains("[ ] Write the Q1 report -> 2026-12-20 ! @@ops #ana ^rep https://example.com/x\r\n    > 2026-12-01 me: started", this.Text);
    }

    [Fact]
    public void FieldsChangeInPlaceAndOtherLinesStayByteForByte()
    {
        Assert.Equal(0, this.Run("update", "^rep", "--due", "friday", "--priority", "3", "--category", "work", "--tag", "env=prod", "--tag", "urgent", "--person", "claude", "--unperson", "ana"));
        Assert.Equal(Sheet.Replace("[ ] Write report -> 2026-12-20 ! @@ops #ana ^rep https://example.com/x", "[ ] Write report -> 2026-12-18 ^rep https://example.com/x !!! @@work @env=prod @urgent #claude"), this.Text);
    }

    [Fact]
    public void NoneRemovesAField()
    {
        Assert.Equal(0, this.Run("update", "^rep", "--due", "none", "--priority", "none", "--category", "none"));
        Assert.Contains("[ ] Write report #ana ^rep https://example.com/x\r\n", this.Text);
    }

    [Fact]
    public void UpdateWithSectionMovesTheWholeBlock()
    {
        Assert.Equal(0, this.Run("update", "^rep", "--section", "Inbox", "--status", "-"));
        Assert.Equal("# Work\r\n[ ] Call Bob\r\n\r\n# Inbox\r\n[ ] Buy milk\r\n[-] Write report -> 2026-12-20 ! @@ops #ana ^rep https://example.com/x\r\n    > 2026-12-01 me: started\r\n", this.Text);
    }

    [Fact]
    public void MoveCreatesAMissingSection()
    {
        Assert.Equal(0, this.Run("move", "Call Bob", "--section", "Later"));
        Assert.EndsWith("[ ] Buy milk\r\n\r\n# Later\r\n[ ] Call Bob\r\n", this.Text);
    }

    [Fact]
    public void MovedSubtaskBecomesTopLevel()
    {
        File.WriteAllText(this.path, "# Work\n[ ] Parent\n    [ ] Child\n        > note\n\n# Later\n[ ] Other\n");
        Assert.Equal(0, this.Run("move", "Child", "--section", "Later"));
        Assert.Equal("# Work\n[ ] Parent\n\n# Later\n[ ] Other\n[ ] Child\n    > note\n", this.Text);
    }

    [Fact]
    public void BadPriorityIsAUsageError()
    {
        Assert.Equal(TodoCli.UsageError, this.Run("update", "^rep", "--priority", "high"));
        Assert.Equal(Sheet, this.Text);
    }
}
