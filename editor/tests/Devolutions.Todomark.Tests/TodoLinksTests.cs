namespace Devolutions.Todomark.Tests;

using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

public sealed class TodoLinksTests
{
    [Theory]
    [InlineData("work", "work", null, null, null, "work")]
    [InlineData("#Next week", null, "Next week", null, null, "Next week")]
    [InlineData("work#Next week", "work", "Next week", null, null, "work › Next week")]
    [InlineData("^r4k", null, null, "r4k", null, "^r4k")]
    [InlineData("#^r4k", null, null, "r4k", null, "^r4k")]
    [InlineData("work#^r4k", "work", null, "r4k", null, "work")]
    [InlineData("work^r4k", "work", null, "r4k", null, "work")]
    [InlineData("../team/q1^r4k|the cert task", "../team/q1", null, "r4k", "the cert task", "the cert task")]
    [InlineData("work#^r4k|the cert task", "work", null, "r4k", "the cert task", "the cert task")]
    [InlineData("work#Plan | A|B", "work", "Plan", null, "A|B", "A|B")]
    [InlineData("work#Plan #2|x", "work", "Plan #2", null, "x", "x")]
    [InlineData("a b/c d#^ab12", "a b/c d", null, "ab12", null, "a b/c d")]
    public void ParsesTargets(string inner, string? file, string? heading, string? id, string? label, string display)
    {
        TodoSheetLink link = TodoLinks.Parse(inner);

        Assert.Equal(new TodoSheetLink(file, heading, id, label), link);
        Assert.Equal(display, link.DisplayLabel);
    }

    [Fact]
    public void LinkIsOneMarkerAndKeepsItsLabelInTheTitle()
    {
        TodoDocument doc = TodoParser.Parse("[ ] Renew per [[ops#Next week|the cert plan]] @@ops");
        TodoTask task = doc.Tasks[0];
        Assert.Single(task.Markers, static m => m.Type == TodoMarkerType.SheetLink);
        Assert.DoesNotContain(task.Markers, static m => m.Type == TodoMarkerType.Person);
        Assert.Equal("Renew per the cert plan", task.Title);
    }

    [Fact]
    public void ALinkWithoutTextReadsAsItsTargetInTheTitle()
    {
        Assert.Equal("Go work#^r4k now", TodoParser.Parse("[ ] Go [[work#^r4k]] now").Tasks[0].Title);
        Assert.Equal("Go #Next week now", TodoParser.Parse("[ ] Go [[#Next week]] now").Tasks[0].Title);
    }

    [Fact]
    public void FindsHeadingsAndIdsOnAnyLine()
    {
        TodoDocument doc = TodoParser.Parse("# Today\n[ ] A ^aa1\n\n## Notes ^nt\nSome text ^tx");
        Assert.Equal(0, TodoLinks.FindLine(doc, TodoLinks.Parse("#today")));
        Assert.Equal(1, TodoLinks.FindLine(doc, TodoLinks.Parse("^aa1")));
        Assert.Equal(3, TodoLinks.FindLine(doc, TodoLinks.Parse("^nt")));
        Assert.Equal(3, TodoLinks.FindLine(doc, TodoLinks.Parse("#Notes")));
        Assert.Equal(4, TodoLinks.FindLine(doc, TodoLinks.Parse("^tx")));
        Assert.Equal(-1, TodoLinks.FindLine(doc, TodoLinks.Parse("^zz")));
    }

    [Fact]
    public void LinkToHeadingAddsNothing()
    {
        TodoDocument doc = TodoParser.Parse("# Next week\n[ ] A");
        (string link, List<string> lines) = TodoLinks.LinkTo(doc, 0, null, null);
        Assert.Equal("[[#Next week]]", link);
        Assert.Equal(doc.Lines, lines);
    }

    [Fact]
    public void LinkToTaskAddsAnIdToThatLineOnly()
    {
        TodoDocument doc = TodoParser.Parse("# Work\n[ ] A\n[ ] B ^b1");
        (string link, List<string> lines) = TodoLinks.LinkTo(doc, 1, null, null, () => 0);
        Assert.Equal("[[#^aaa]]", link);
        Assert.Equal(["# Work", "[ ] A ^aaa", "[ ] B ^b1"], lines);

        (string again, List<string> unchanged) = TodoLinks.LinkTo(doc, 2, null, null);
        Assert.Equal("[[#^b1]]", again);
        Assert.Equal(doc.Lines, unchanged);
    }

    [Fact]
    public void LinkToWritesTheHashCaretFormForAnotherSheet()
    {
        string folder = Path.Combine(Path.GetTempPath(), "todomark-links-from");
        TodoDocument doc = TodoParser.Parse("[ ] A ^a1");

        (string link, List<string> _) = TodoLinks.LinkTo(doc, 0, Path.Combine(folder, "work.todomark"), Path.Combine(folder, "me.todomark"));

        Assert.Equal("[[work#^a1]]", link);
        Assert.Equal(TodoLinks.Parse("work#^a1"), TodoLinks.Parse(link[2..^2]));
    }

    [Fact]
    public void AHeadingWithAHashBarOrBracketsIsLinkedByAnIdAddedToThatLine()
    {
        TodoDocument doc = TodoParser.Parse("# Q1 #2 plan\n[ ] A");

        (string link, List<string> lines) = TodoLinks.LinkTo(doc, 0, null, null, () => 0);

        Assert.Equal("[[#^aaa]]", link);
        Assert.Equal(["# Q1 #2 plan ^aaa", "[ ] A"], lines);
        Assert.Equal("Q1 #2 plan", TodoParser.Parse(string.Join("\n", lines)).Sections[0].Name);
    }

    [Fact]
    public void FileNamesMatchWithoutCase()
    {
        string folder = Directory.CreateTempSubdirectory("todomark-links-case").FullName;
        try
        {
            string from = Path.Combine(folder, "me.todomark");
            File.WriteAllText(Path.Combine(folder, "Work Plan.todomark"), string.Empty);
            File.WriteAllText(Path.Combine(folder, "NOTES.TXT"), string.Empty);

            Assert.Equal(Path.Combine(folder, "Work Plan.todomark"), TodoLinks.ResolveFile("work plan", from), ignoreCase: true);
            Assert.Equal(Path.Combine(folder, "NOTES.TXT"), TodoLinks.ResolveFile("notes", from), ignoreCase: true);
            Assert.Equal(Path.Combine(folder, "NOTES.TXT"), TodoLinks.ResolveFile("Notes.txt", from), ignoreCase: true);
            Assert.Null(TodoLinks.ResolveFile("other", from));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void ResolvesFilesWithOrWithoutExtension()
    {
        string folder = Directory.CreateTempSubdirectory("todomark-links").FullName;
        try
        {
            string from = Path.Combine(folder, "me.todomark");
            File.WriteAllText(Path.Combine(folder, "work.todomark"), string.Empty);
            File.WriteAllText(Path.Combine(folder, "old.todo.txt"), string.Empty);
            Assert.Equal(Path.Combine(folder, "work.todomark"), TodoLinks.ResolveFile("work", from));
            Assert.Equal(Path.Combine(folder, "old.todo.txt"), TodoLinks.ResolveFile("old.todo.txt", from));
            Assert.Equal(Path.Combine(folder, "old.todo.txt"), TodoLinks.ResolveFile("old", from));
            Assert.Null(TodoLinks.ResolveFile("missing", from));
            Assert.Equal("work", TodoLinks.FileReference(Path.Combine(folder, "work.todomark"), from));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
