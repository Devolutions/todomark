namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using Xunit;

// The add box adds to the section being looked at; with no section given, to the default section as the phone does: the
// inbox when the sheet has or sets one, else its first section other than Done.
public class TodoQuickAddSectionTests
{
    private const string Sheet = "# Work\n[ ] A\n\n## Client\n[ ] B\n\n# Home\n[ ] C\n";

    private static readonly DateTime Now = new(2026, 12, 14, 9, 0, 0);

    private static List<string> Add(string text, int? section) => TodoActions.QuickAdd(TodoParser.Parse(Sheet), text, Now, section);

    [Fact]
    public void ATaskGoesToTheEndOfTheGivenSection()
    {
        List<string> lines = Add("New", 6);

        Assert.Equal("[ ] New", lines[lines.IndexOf("[ ] C") + 1]);
        Assert.DoesNotContain("# Inbox", lines);
    }

    [Fact]
    public void ASubSectionIsItsOwnTarget()
    {
        List<string> lines = Add("New", 3);

        Assert.Equal("[ ] New", lines[lines.IndexOf("[ ] B") + 1]);
        Assert.True(lines.IndexOf("[ ] New") < lines.IndexOf("# Home"));
    }

    [Fact]
    public void AParentSectionTakesTheTaskAfterItsSubSections()
    {
        List<string> lines = Add("New", 0);

        int added = lines.IndexOf("[ ] New");
        Assert.True(added > lines.IndexOf("[ ] A") && added < lines.IndexOf("# Home"));
    }

    [Fact]
    public void NoSectionOrALineThatIsNotAHeadingAddsToTheFirstSection()
    {
        foreach (int? section in new int?[] { null, 1 })
        {
            List<string> lines = Add("New", section);

            Assert.Equal("[ ] New", lines[lines.IndexOf("[ ] A") + 1]);
            Assert.DoesNotContain("# Inbox", lines);
        }
    }

    [Theory]
    [InlineData("# Work\n[ ] A\n# Inbox\n[ ] B\n", "[ ] B")]
    [InlineData("---\nset inbox = Later\n---\n# Work\n[ ] A\n# Later\n[ ] B\n", "[ ] B")]
    public void TheSheetsInboxStillTakesIt(string text, string after)
    {
        List<string> lines = TodoActions.QuickAdd(TodoParser.Parse(text), "New", Now);

        Assert.Equal("[ ] New", lines[lines.IndexOf(after) + 1]);
    }

    // Plain title lines over their tasks, no #: the side panel lists them as sections, so the add box targets them too.
    private const string Titled = "Section\n[ ] aaa\n[ ] bbb\n\nOther\n[ ] ccc\n";

    [Fact]
    public void APlainTitleTakesTheTaskAfterItsLastTask()
    {
        List<string> lines = TodoActions.QuickAdd(TodoParser.Parse(Titled), "New", Now, 0);

        Assert.Equal(["Section", "[ ] aaa", "[ ] bbb", "[ ] New", "", "Other", "[ ] ccc"], lines.GetRange(0, 7));
    }

    [Fact]
    public void ASheetOfPlainTitlesAddsToItsFirstTitle()
    {
        List<string> lines = TodoActions.QuickAdd(TodoParser.Parse(Titled), "New", Now);

        Assert.Equal(["Section", "[ ] aaa", "[ ] bbb", "[ ] New", ""], lines.GetRange(0, 5));
        Assert.DoesNotContain("# Inbox", lines);
    }

    // The CLI and agents go by the spec: only a heading names a section, so a title of that name gets a "# Groceries".
    [Fact]
    public void AddToSectionWithoutTitlesKeepsToHeadings()
    {
        (List<string> lines, _) = TodoActions.AddToSection(TodoParser.Parse("Groceries\n[ ] milk\n"), "Groceries", "eggs");

        Assert.Equal("[ ] eggs", lines[lines.IndexOf("# Groceries") + 1]);
    }

    [Fact]
    public void APlainInboxTitleIsTheInbox()
    {
        List<string> lines = TodoActions.QuickAdd(TodoParser.Parse("Inbox\n[ ] aaa\n\nOther\n[ ] ccc\n"), "New", Now);

        Assert.DoesNotContain("# Inbox", lines);
        Assert.Equal(["Inbox", "[ ] aaa", "[ ] New", ""], lines.GetRange(0, 4));
    }
}
