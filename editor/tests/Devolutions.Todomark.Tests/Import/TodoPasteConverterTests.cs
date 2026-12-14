namespace Devolutions.Todomark.Tests.Import;

using System;
using Devolutions.Todomark.Import;
using Xunit;

public sealed class TodoPasteConverterTests
{
    private static readonly DateTime Now = new(2027, 1, 12, 9, 0, 0);

    [Fact]
    public void MarkdownTaskLinesBecomeTodomarkLines()
    {
        TodoPasteResult? result = TodoPasteConverter.Convert("- [ ] Call Bob 📅 2027-01-15\n- [x] Pay rent\n", Now);

        Assert.NotNull(result);
        Assert.Equal("markdown", result.Importer.Id);
        Assert.Equal(["[ ] Call Bob -> 2027-01-15", "[x] Pay rent"], result.Text.Split('\n'));
    }

    [Fact]
    public void TodoTxtLinesBecomeTodomarkLines()
    {
        TodoPasteResult? result = TodoPasteConverter.Convert("(A) Call Mom +Family @phone due:2027-01-15\nx 2027-01-10 Pay rent\n", Now);

        Assert.NotNull(result);
        Assert.Equal("todotxt", result.Importer.Id);
        TodoDocument doc = TodoParser.Parse(result.Text);
        Assert.Equal(2, doc.Tasks.Count);
        Assert.Equal("2027-01-15", doc.Tasks[0].Due);
        Assert.True(doc.Tasks[1].IsClosed);
    }

    [Theory]
    [InlineData("[ ] Already Todomark -> 2027-01-15")]
    [InlineData("Just a sentence someone copied.")]
    [InlineData("")]
    public void TodomarkAndPlainTextArePastedAsIs(string text)
    {
        Assert.Null(TodoPasteConverter.Convert(text, Now));
    }

    [Fact]
    public void AHeaderFromTheImporterIsDropped()
    {
        TodoPasteResult? result = TodoPasteConverter.Convert("* NEXT Draft plan\n#+TODO: TODO NEXT | DONE\n* TODO Write\n  DEADLINE: <2027-01-20 Wed>\n", Now);

        Assert.NotNull(result);
        Assert.DoesNotContain("---", result.Text);
    }
}
