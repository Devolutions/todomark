namespace Devolutions.Todomark.Tests;

using System.Collections.Generic;
using Xunit;

public class TodoMoveToSectionTests
{
    private static (List<string> Lines, int Line) Move(string text, int from, int to, int? section, string? name = null) =>
        TodoEdits.MoveToSection(TodoParser.Parse(text), from, to, section, name);

    [Fact]
    public void ATaskGoesToTheTopOfTheSectionWithItsSubtasksAndNotes()
    {
        (List<string> lines, int line) = Move("# Work\n[ ] A\n    [ ] A1\n    > note\n[ ] B\n\n# Later\n[ ] C", 1, 2, 6);

        Assert.Equal(["# Work", "[ ] B", "", "# Later", "[ ] A", "    [ ] A1", "    > note", "[ ] C"], lines);
        Assert.Equal(4, line);
    }

    [Fact]
    public void SeveralSelectedTasksMoveInOrder()
    {
        (List<string> lines, _) = Move("# Work\n[ ] A\n[ ] B\n[ ] C\n\n# Later\n[ ] D", 1, 3, 5);

        Assert.Equal(["# Work", "[ ] C", "", "# Later", "[ ] A", "[ ] B", "[ ] D"], lines);
    }

    [Fact]
    public void TheMoveLandsAfterTheBlankLineUnderTheHeading()
    {
        (List<string> lines, _) = Move("# Work\n[ ] A\n\n# Later\n\n[ ] D", 1, 2, 3);

        Assert.Equal(["# Work", "", "# Later", "", "[ ] A", "[ ] D"], lines);
    }

    [Fact]
    public void AnEmptySectionGetsTheTaskRightUnderItsHeading()
    {
        (List<string> lines, _) = Move("# Later\n\n# Work\n[ ] A", 3, 4, 0);

        Assert.Equal(["# Later", "[ ] A", "", "# Work"], lines);
    }

    [Fact]
    public void ASubtaskMovedAloneBecomesATaskOfTheSection()
    {
        (List<string> lines, _) = Move("# Work\n[ ] A\n    [ ] A1\n        > why\n# Later", 2, 3, 4);

        Assert.Equal(["# Work", "[ ] A", "# Later", "[ ] A1", "    > why"], lines);
    }

    [Fact]
    public void ANewSectionIsAddedBeforeTheDoneSection()
    {
        (List<string> lines, int line) = Move("---\nset done = bottom\n---\n# Work\n[ ] A\n\n# Done\n[x] Old", 4, 5, null, "Waiting");

        Assert.Equal(["---", "set done = bottom", "---", "# Work", "", "# Waiting", "[ ] A", "", "# Done", "[x] Old"], lines);
        Assert.Equal(6, line);
    }

    [Fact]
    public void ANewSectionGoesAtTheEndWithoutADoneSection()
    {
        (List<string> lines, int line) = Move("# Work\n[ ] A\n[ ] B\n", 1, 2, null, "Someday");

        Assert.Equal(["# Work", "[ ] B", "", "# Someday", "[ ] A"], lines);
        Assert.Equal(4, line);
    }

    [Fact]
    public void ATitleLineSectionWorksLikeAHeading()
    {
        (List<string> lines, _) = Move("DEVEX\n[ ] A\n\nMISC\n[ ] B", 4, 5, 0);

        Assert.Equal(["DEVEX", "[ ] B", "[ ] A", "", "MISC"], lines);
    }

    [Fact]
    public void ASelectionWithoutTasksChangesNothing()
    {
        (List<string> lines, _) = Move("# Work\nplain\n# Later", 1, 2, 2);

        Assert.Equal(["# Work", "plain", "# Later"], lines);
    }
}
