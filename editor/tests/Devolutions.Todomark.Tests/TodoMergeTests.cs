namespace Devolutions.Todomark.Tests;

using Xunit;

public sealed class TodoMergeTests
{
    private const string Base = "# Inbox\n[ ] One\n[ ] Two\n\n# Later\n[ ] Three\n";

    [Fact]
    public void EditsOnDifferentLinesCombine()
    {
        string ours = Base.Replace("[ ] One", "[x] One");
        string theirs = Base.Replace("[ ] Three", "[ ] Three -> 2026-12-20");
        Assert.Equal("# Inbox\n[x] One\n[ ] Two\n\n# Later\n[ ] Three -> 2026-12-20\n", TodoMerge.Merge(Base, ours, theirs));
    }

    [Fact]
    public void TwoTasksAddedAtTheSamePlaceAreBothKept()
    {
        string ours = Base.Replace("[ ] Two\n", "[ ] Two\n[ ] Mine\n");
        string theirs = Base.Replace("[ ] Two\n", "[ ] Two\n[ ] Agent's\n");
        Assert.Equal("# Inbox\n[ ] One\n[ ] Two\n[ ] Mine\n[ ] Agent's\n\n# Later\n[ ] Three\n", TodoMerge.Merge(Base, ours, theirs));
    }

    [Fact]
    public void SameLineChangedDifferentlyIsAConflict()
    {
        Assert.Null(TodoMerge.Merge(Base, Base.Replace("One", "Uno"), Base.Replace("One", "Un")));
    }

    [Fact]
    public void SameChangeOnBothSidesIsTakenOnce()
    {
        string both = Base.Replace("[ ] Two", "[x] Two");
        Assert.Equal(both, TodoMerge.Merge(Base, both, both));
    }

    [Fact]
    public void DeletionAndUnrelatedEditCombine()
    {
        string ours = Base.Replace("[ ] One\n", string.Empty);
        string theirs = Base.Replace("[ ] Three", "[-] Three");
        Assert.Equal("# Inbox\n[ ] Two\n\n# Later\n[-] Three\n", TodoMerge.Merge(Base, ours, theirs));
    }

    [Fact]
    public void KeepsWindowsLineEndings()
    {
        string b = Base.Replace("\n", "\r\n");
        string ours = b.Replace("[ ] One", "[x] One");
        string theirs = b.Replace("[ ] Three", "[x] Three");
        Assert.Equal(b.Replace("[ ] One", "[x] One").Replace("[ ] Three", "[x] Three"), TodoMerge.Merge(b, ours, theirs));
    }
}
