namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

public class TodoDoneBottomTests
{
    private static readonly DateTime Now = new(2026, 12, 13, 14, 5, 0);

    private static TodoDocument Doc(string text) => TodoParser.Parse(text);

    private static string Toggle(string text, string taskText)
    {
        TodoDocument doc = Doc(text);
        TodoTask task = System.Linq.Enumerable.First(doc.AllTasks(), t => t.Text.StartsWith(taskText, StringComparison.Ordinal));
        return string.Join("\n", TodoActions.ToggleDone(doc, task, "me", Now));
    }

    private const string Sheet = "---\nset done = bottom\n---\n# Next week\n[ ] Renew the cert @@ops\n    > note\n[ ] Patch SQL01\n";

    [Fact]
    public void ClosingMovesTheTaskToADoneSectionWithStamps()
    {
        string result = Toggle(Sheet, "Renew");

        Assert.Equal("---\nset done = bottom\n---\n# Next week\n[ ] Patch SQL01\n\n# Done\n[x] Renew the cert @@ops @done=2026-12-13T14:05 @from=\"Next week\"\n    > note\n", result);
    }

    [Fact]
    public void NewestClosedGoesFirstInDone()
    {
        string result = Toggle(Toggle(Sheet, "Renew"), "Patch");

        Assert.Contains("# Done\n[x] Patch SQL01 @done=2026-12-13T14:05 @from=\"Next week\"\n[x] Renew the cert", result);
    }

    [Fact]
    public void ReopeningPutsItBackAndDropsTheStamps()
    {
        string result = Toggle(Toggle(Sheet, "Renew"), "Renew");

        Assert.StartsWith("---\nset done = bottom\n---\n# Next week\n[ ] Patch SQL01\n[ ] Renew the cert @@ops\n    > note\n", result);
        Assert.DoesNotContain("@done", result);
    }

    [Fact]
    public void ReopeningRecreatesAMissingSectionBeforeDone()
    {
        string text = "---\nset done = bottom\n---\n# Today\n[ ] A\n\n# Done\n[x] B @done=2026-12-01T09:00 @from=\"Gone away\"\n";

        string result = Toggle(text, "B");

        Assert.Equal("---\nset done = bottom\n---\n# Today\n[ ] A\n\n# Gone away\n[ ] B\n", result);
    }

    [Fact]
    public void ReopeningTheLastTaskRemovesTheEmptyDoneSectionAndTheBlankLineBeforeIt()
    {
        string closed = Toggle(Sheet, "Renew");

        string result = Toggle(closed, "Renew");

        Assert.Equal("---\nset done = bottom\n---\n# Next week\n[ ] Patch SQL01\n[ ] Renew the cert @@ops\n    > note\n", result);
    }

    [Fact]
    public void ReopeningKeepsTheDoneSectionWhileOtherTasksAreInIt()
    {
        string both = Toggle(Toggle(Sheet, "Renew"), "Patch");

        string result = Toggle(both, "Patch");

        Assert.Contains("\n\n# Done\n[x] Renew the cert", result);
    }

    [Fact]
    public void ADoneHeadingWithoutABlankLineBeforeItLosesOnlyItsOwnLine()
    {
        List<string> lines = TodoActions.DropEmptyDoneSection(["---", "set done = bottom", "---", "[ ] A", "# Done", string.Empty]);

        Assert.Equal(["---", "set done = bottom", "---", "[ ] A", string.Empty], lines);
    }

    [Fact]
    public void WithoutTheSettingAnEmptyDoneSectionStays()
    {
        List<string> lines = TodoActions.DropEmptyDoneSection(["[ ] A", string.Empty, "# Done", string.Empty]);

        Assert.Equal(["[ ] A", string.Empty, "# Done", string.Empty], lines);
    }

    [Fact]
    public void TheDoneSectionNameComesFromTheSetting()
    {
        const string Text = "---\nset done = bottom\nset done-section = Finished\n---\n# Today\n[ ] A\n[ ] B\n";

        string closed = Toggle(Text, "A");

        Assert.Equal("---\nset done = bottom\nset done-section = Finished\n---\n# Today\n[ ] B\n\n# Finished\n[x] A @done=2026-12-13T14:05 @from=Today\n", closed);
        Assert.StartsWith("---\nset done = bottom\nset done-section = Finished\n---\n# Today\n[ ] B\n[ ] A\n", Toggle(closed, "A"));
    }

    [Fact]
    public void ReadingAcceptsAQuotedFromAndWritingNeverUsesUnderscores()
    {
        string result = Toggle("---\nset done = bottom\n---\n# Next week\n[ ] A\n", "A");

        Assert.Contains("@from=\"Next week\"", result, StringComparison.Ordinal);
        Assert.DoesNotContain("Next_week", result, StringComparison.Ordinal);
        Assert.Equal("Next week", TodoPlanning.Tag(TodoParser.Parse(result).Tasks.Single(static t => t.Char == 'x'), "from"));
    }

    [Fact]
    public void WithoutTheSettingNothingMoves()
    {
        string result = Toggle("# Today\n[ ] A\n[ ] B\n", "A");

        Assert.Equal("# Today\n[x] A\n[ ] B\n", result);
    }

    [Fact]
    public void SubtasksAndRecurringTasksStayInPlace()
    {
        string text = "---\nset done = bottom\n---\n# Today\n[ ] Parent\n    [ ] Child\n[ ] Water plants @every=1d -> 2026-12-13\n";

        Assert.Contains("[ ] Parent\n    [x] Child", Toggle(text, "Child"));
        Assert.DoesNotContain("# Done", Toggle(text, "Water"));
    }
}
