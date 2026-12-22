namespace Devolutions.Todomark.Tests;

using System;
using System.IO;
using System.Text;
using Devolutions.Todomark.Cli;
using Devolutions.Todomark.Sync;
using Devolutions.Todomark.Views;

// A sheet keeps its line ending; one that mixes them opens, can be edited, and is saved with the one most lines use.
public sealed class TodoLineEndingsTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("todomark-eol").FullName;

    public void Dispose() => Directory.Delete(this.folder, true);

    [Theory]
    [InlineData("a\nb\n", "a\nb\n")]
    [InlineData("a\r\nb\r\n", "a\r\nb\r\n")]
    [InlineData("a\r\nb\r\nc\n", "a\r\nb\r\nc\r\n")]
    [InlineData("a\nb\nc\r\n", "a\nb\nc\n")]
    [InlineData("a\r\nb\n", "a\nb\n")]
    [InlineData("a\rb\r\nc\r\n", "a\r\nb\r\nc\r\n")]
    [InlineData("a\rb", "a\nb")]
    [InlineData("a\r\nb\nc", "a\nb\nc")]
    [InlineData("one line", "one line")]
    [InlineData("", "")]
    public void AMixIsReadWithTheEndingMostLinesUse(string text, string expected)
    {
        Assert.Equal(expected, TodoLineEndings.Normalize(text));
        Assert.Equal(expected, TodoParser.Parse(text).Text);
    }

    [Fact]
    public void AMixedFileIsLeftAloneUntilItIsEdited()
    {
        string path = this.Write("[ ] A\r\n[ ] B\r\n[ ] C\n");
        using TodoFileStore store = new(path);

        string text = store.Load();
        Assert.True(store.Save(text));
        Assert.Equal("[ ] A\r\n[ ] B\r\n[ ] C\n", File.ReadAllText(path));

        Assert.True(store.Save(text.Replace("[ ] B", "[x] B", StringComparison.Ordinal)));
        Assert.Equal("[ ] A\r\n[x] B\r\n[ ] C\r\n", File.ReadAllText(path));
    }

    [Fact]
    public void AnotherProgramMixingTheEndingsIsNotAnEditToMerge()
    {
        string path = this.Write("[ ] A\r\n[ ] B\r\n[ ] C\r\n");
        using TodoFileStore store = new(path);
        string text = store.Load();

        File.WriteAllText(path, "[ ] A\r\n[ ] B\n[ ] C\r\n");

        Assert.Equal(text, store.ReadDisk());
        Assert.True(store.Save(text.Replace("[ ] C", "[x] C", StringComparison.Ordinal)));
        Assert.Equal("[ ] A\r\n[ ] B\r\n[x] C\r\n", File.ReadAllText(path));
    }

    [Fact]
    public void TheCommandLineSavesAMixWithOneEnding()
    {
        string path = this.Write("[ ] Call Bob\r\n[ ] Buy milk\r\n[ ] Rest\n");
        Assert.Equal(0, TodoCli.Run(["done", "buy milk", "--file", path], new StringWriter(), new StringWriter(), new DateTime(2026, 12, 22)));

        string saved = File.ReadAllText(path);
        Assert.Contains("[x] Buy milk", saved, StringComparison.Ordinal);
        Assert.Equal(saved.Split('\n').Length, saved.Split("\r\n").Length);
    }

    // What the editor compares before it changes lines: the parsed sheet against its text with one ending.
    [Fact]
    public void TheParsedSheetMatchesTheMixedTextItCameFrom()
    {
        const string Mixed = "# Home\r\n[ ] A\n[ ] B\r\n";
        TodoWorkspaceViewModel vm = new();
        vm.SetText(Mixed);

        Assert.Equal(vm.Document.Text, TodoLineEndings.Normalize(Mixed));
        Assert.Equal("# Home\r\n[ ] A\r\n[ ] B\r\n", vm.Text);
    }

    [Fact]
    public void ALongPasteTakesTheEndingOfTheSheet()
    {
        TodoWorkspaceViewModel vm = new();
        vm.SetText("[ ] A\r\n[ ] B\r\n");
        vm.SetText("[ ] A\r\n[ ] 1\n[ ] 2\n[ ] 3\n[ ] B\r\n");

        Assert.Equal("[ ] A\r\n[ ] 1\r\n[ ] 2\r\n[ ] 3\r\n[ ] B\r\n", vm.Text);
    }

    [Fact]
    public void APasteOverTheWholeSheetKeepsItsEnding()
    {
        TodoWorkspaceViewModel vm = new();
        vm.SetText("[ ] A\r\n[ ] B");
        vm.SetText(string.Empty);
        vm.SetText("[ ] C\n[ ] D");

        Assert.Equal("[ ] C\r\n[ ] D", vm.Text);
    }

    // The file another program converted, taken in place of the open one, is not converted back.
    [Fact]
    public void AVersionFromDiskBringsItsOwnEnding()
    {
        TodoWorkspaceViewModel vm = new();
        vm.SetText("[ ] A\r\n[ ] B\r\n");
        vm.TakeEndingOf("[ ] A\n[ ] B\n");
        vm.SetText("[ ] A\n[ ] B\n");

        Assert.Equal("[ ] A\n[ ] B\n", vm.Text);
        Assert.Equal("[ ] A\n[x] B\n", TodoMerge.Merge("[ ] A\r\n[ ] B\r\n", "[ ] A\r\n[ ] B\r\n", "[ ] A\n[x] B\n"));
    }

    [Fact]
    public void ASheetOfOneLineMergesWithTheEndingOfTheOtherVersion() =>
        Assert.Equal("new\r\na", TodoMerge.Merge("a\r\nb\r\nc", "a", "new\r\na\r\nb\r\nc"));

    [Fact]
    public void MergesKeepTheEndingOfTheSheetHere()
    {
        Assert.Equal("a\r\nx\r\nc\r\nd\r\n", TodoMerge.Merge("a\nb\nc\n", "a\r\nx\r\nc\r\n", "a\nb\nc\nd\n"));

        MergeResult synced = TextMerge.Merge(Encoding.UTF8.GetBytes("a\nb\nc\n"), Encoding.UTF8.GetBytes("a\nx\nc\r\n"), Encoding.UTF8.GetBytes("a\r\nb\r\nc\r\nd\r\n"), "Laptop");
        Assert.Equal("a\nx\nc\nd\n", Encoding.UTF8.GetString(synced.Content));
        Assert.Equal(0, synced.Conflicts);
    }

    private string Write(string text)
    {
        string path = Path.Combine(this.folder, "sheet.todomark");
        File.WriteAllText(path, text);
        return path;
    }
}
