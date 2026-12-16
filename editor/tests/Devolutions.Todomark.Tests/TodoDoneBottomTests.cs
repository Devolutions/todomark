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
        string text = "---\nset done = bottom\n---\n# Today\n[ ] Parent\n    [ ] Child\n[ ] Water plants @every=1day -> 2026-12-13\n";

        Assert.Contains("[ ] Parent\n    [x] Child", Toggle(text, "Child"));
        Assert.DoesNotContain("# Done", Toggle(text, "Water"));
    }

    [Fact]
    public void MovingAllClosedCreatesDoneAndKeepsOrderAndStamps()
    {
        TodoDocument doc = Doc("# Work\n[x] First @done=2026-12-01T09:00\n    > note\n[ ] Open\n[x] Second\n\n# Home\n[x] Third\n");

        (List<string> lines, int count) = TodoActions.MoveClosedToDone(doc, Now);

        Assert.Equal(3, count);
        Assert.Equal(
            "# Work\n[ ] Open\n\n# Home\n\n# Done\n[x] First @done=2026-12-01T09:00 @from=Work\n    > note\n[x] Second @done=2026-12-13T14:05 @from=Work\n[x] Third @done=2026-12-13T14:05 @from=Home\n",
            string.Join("\n", lines));
    }

    [Fact]
    public void MovingAllClosedGoesToTheTopOfTheNamedDoneSection()
    {
        TodoDocument doc = Doc("---\nset done-section = Archive\n---\n# Work\n[x] New one\n\n# Archive\n[x] Old one @done=2026-11-01T08:00 @from=Work\n");

        (List<string> lines, int count) = TodoActions.MoveClosedToDone(doc, Now);

        Assert.Equal(1, count);
        Assert.EndsWith("# Archive\n[x] New one @done=2026-12-13T14:05 @from=Work\n[x] Old one @done=2026-11-01T08:00 @from=Work\n", string.Join("\n", lines));
    }

    [Fact]
    public void MovingSelectedClosedLeavesTheOthersAndOpenTasks()
    {
        TodoDocument doc = Doc("# Work\n[x] A\n[x] B\n[ ] C\n");

        (List<string> lines, int count) = TodoActions.MoveClosedToDone(doc, Now, [2, 3]);

        Assert.Equal(1, count);
        Assert.StartsWith("# Work\n[x] A\n[ ] C\n\n# Done\n[x] B ", string.Join("\n", lines));
        Assert.Equal(0, TodoActions.MoveClosedToDone(Doc("# Work\n[ ] C\n"), Now).Count);
    }

    [Fact]
    public void AMovedTaskReopensBackInItsSectionWithDefaultSettings()
    {
        (List<string> moved, _) = TodoActions.MoveClosedToDone(Doc("# Work\n[x] A\n[ ] B\n"), Now);

        string reopened = Toggle(string.Join("\n", moved), "A");

        Assert.StartsWith("# Work\n[ ] B\n[ ] A\n", reopened);
        Assert.DoesNotContain("@from", reopened);
        Assert.DoesNotContain("@done", reopened);
    }

    [Fact]
    public void TasksUnderASubheadingOfDoneStayThere()
    {
        TodoDocument doc = Doc("# Work\n[x] New\n\n# Done\n## November\n[x] Old @done=2026-11-01T08:00\n");

        (List<string> lines, int count) = TodoActions.MoveClosedToDone(doc, Now);

        Assert.Equal(1, count);
        Assert.EndsWith("## November\n[x] Old @done=2026-11-01T08:00\n", string.Join("\n", lines));
    }
}
