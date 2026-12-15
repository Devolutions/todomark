namespace Devolutions.Todomark.Tests.Import;

using System;
using System.Linq;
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
    public void ABulletedListBecomesTasksEvenWhenTheFirstLineLostItsIndent()
    {
        string text = "- Option override indicator RDP settings\n - Launcher merge\n - Native DHCP console (dhcpmgmt.msc) like we did for DNS manager\n - Flyout X -> just hide\n - copy yubikey -> visible false instead of enabled false\n";

        TodoPasteResult? result = TodoPasteConverter.Convert(text, Now);

        Assert.NotNull(result);
        Assert.Equal("a bulleted list", result.Source);
        TodoDocument doc = TodoParser.Parse(result.Text);
        Assert.Equal(
            ["Option override indicator RDP settings", "Launcher merge", "Native DHCP console (dhcpmgmt.msc) like we did for DNS manager", "Flyout X -> just hide", "copy yubikey -> visible false instead of enabled false"],
            doc.Tasks.Select(static t => t.Title));
        Assert.All(doc.Tasks, static t => Assert.Null(t.Parent));
        Assert.All(doc.Tasks, static t => Assert.False(t.IsClosed));
    }

    [Fact]
    public void ABulletIndentedTwoSpacesMoreIsASubtask()
    {
        TodoPasteResult? result = TodoPasteConverter.Convert("• Release\n  • Write the notes\n• Lunch\n", Now);

        Assert.NotNull(result);
        Assert.Equal(["[ ] Release", "    [ ] Write the notes", "[ ] Lunch"], result.Text.Split('\n'));
    }

    [Fact]
    public void BulletsMixedWithSentencesArePastedAsIs()
    {
        Assert.Null(TodoPasteConverter.Convert("We agreed on the plan.\n- Send the deck\n", Now));
    }

    [Theory]
    [InlineData("— Yes, we agreed")]
    [InlineData("• important")]
    public void OneDashOrStarLineIsPastedAsIs(string text)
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
