namespace Devolutions.Todomark.Tests;

using System.Collections.Generic;
using System.Linq;
using Devolutions.Todomark.Views;
using Xunit;

// Subsections and section colours: the "section" header line, Tab and Shift+Tab on a heading, parents that add up their
// subsections, paths, and the board's lanes.
public class TodoSectionsTests
{
    private const string Sheet = "---\nsection Q1 launch = @color=blue\n---\n# Q1 launch\n## Design\n[x] Pick the palette\n[ ] Landing page\n## Build\n[ ] Sign-up form\n\n# Home\n## Repairs\n[ ] Call the plumber\n\n# Later\n[ ] Renew the passport\n";

    private static TodoDocument Parse(string text) => TodoParser.Parse(text);

    [Fact]
    public void SectionLineGivesAColourAndSubsectionsTakeTheirParents()
    {
        TodoDocument doc = Parse(Sheet);
        TodoHeading launch = doc.Sections.Single(s => s.Name == "Q1 launch");
        TodoHeading design = doc.Sections.Single(s => s.Name == "Design");
        TodoHeading home = doc.Sections.Single(s => s.Name == "Home");

        Assert.Equal(("blue", false), TodoSections.ColorOf(doc.Header, launch));
        Assert.Equal(("blue", true), TodoSections.ColorOf(doc.Header, design));
        Assert.Equal((null, false), TodoSections.ColorOf(doc.Header, home));
        Assert.Equal("Q1 launch › Design", TodoSections.PathText(design));
        Assert.Equal("Home", TodoSections.PathText(home));
    }

    [Fact]
    public void SectionLineIsNotAnUnknownLineAndHeadingsKeepTheirNames()
    {
        TodoDocument doc = Parse(Sheet);
        Assert.Empty(TodoHeaderLines.Foreign(["section Q1 launch = @color=blue"]));
        Assert.Equal("Q1 launch", doc.Sections[0].Name);
        Assert.Equal("Q1 launch", TodoOutline.DefaultAddSection(doc, TodoOutline.Build(doc)));
    }

    [Fact]
    public void SetColorAddsAHeaderToASheetWithoutOne()
    {
        TodoDocument doc = Parse("# Home\n[ ] Fix the gate\n");
        List<string> lines = TodoSections.SetColor(doc, "Home", "green");
        Assert.Equal(["---", "section Home = @color=green", "---", "# Home", "[ ] Fix the gate", string.Empty], lines);
        Assert.Equal("green", TodoSections.OwnColor(Parse(string.Join("\n", lines)).Header, "Home"));
    }

    [Fact]
    public void SetColorReplacesThenRemovesTheLineAndKeepsOtherMarkers()
    {
        TodoDocument doc = Parse("---\nset lanes = section\nsection Home = @color=green @icon=house\n---\n# Home\n");
        List<string> red = TodoSections.SetColor(doc, "home", "red");
        Assert.Equal("section home = @icon=house @color=red", red[2]);

        List<string> none = TodoSections.SetColor(Parse(string.Join("\n", red)), "Home", null);
        Assert.Equal("section Home = @icon=house", none[2]);

        TodoDocument plain = Parse("---\nset lanes = section\nsection Home = @color=green\n---\n# Home\n");
        Assert.Equal(["---", "set lanes = section", "---", "# Home", string.Empty], TodoSections.SetColor(plain, "Home", null));
    }

    [Fact]
    public void NewSectionLineGoesAfterTheOtherSectionLines()
    {
        TodoDocument doc = Parse("---\nsection A = @color=red\nset lanes = section\n---\n# A\n# B\n");
        List<string> lines = TodoSections.SetColor(doc, "B", "blue");
        Assert.Equal(["---", "section A = @color=red", "section B = @color=blue", "set lanes = section", "---"], lines.Take(5));
    }

    [Fact]
    public void ColouringOneOfTwoSameNamedSectionsLeavesTheOtherAlone()
    {
        TodoDocument doc = Parse("# Q1 launch\n## Design\n[ ] Landing\n# Home\n## Design\n[ ] Kitchen\n");
        TodoHeading first = doc.Sections[1];
        Assert.Equal("Q1 launch › Design", TodoSections.KeyOf(doc, first));

        TodoDocument coloured = Parse(string.Join("\n", TodoSections.SetColor(doc, first, "blue")));
        Assert.Equal("section Q1 launch › Design = @color=blue", coloured.Lines[1]);
        Assert.Equal(("blue", false), TodoSections.ColorOf(coloured.Header, coloured.Sections[1]));
        Assert.Equal((null, false), TodoSections.ColorOf(coloured.Header, coloured.Sections[3]));

        // A unique name is written as the name alone.
        Assert.Equal("Q1 launch", TodoSections.KeyOf(doc, doc.Sections[0]));
    }

    [Fact]
    public void TitleLinesUnderAHeadingAreNotSubsections()
    {
        List<TodoOutlineEntry> outline = TodoOutline.Build(Parse("# Tools\n\nOUTILS INTERNES\n[ ] Build\n[ ] Ship\n"));
        TodoOutlineEntry tools = outline.Single(e => e.Name == "Tools");
        Assert.False(tools.HasChildren);
        Assert.Equal(0, tools.Open);
    }

    [Fact]
    public void PathLineStaysTheKeyOnceTheNameNoLongerRepeats()
    {
        TodoDocument doc = Parse("---\nsection Q1 launch › Design = @color=blue\n---\n# Q1 launch\n## Design\n");
        Assert.Equal("Q1 launch › Design", TodoSections.KeyOf(doc, doc.Sections[1]));
        TodoDocument red = Parse(string.Join("\n", TodoSections.SetColor(doc, doc.Sections[1], "red")));
        Assert.Equal(("red", false), TodoSections.ColorOf(red.Header, red.Sections[1]));
    }

    [Fact]
    public void ChangingLevelMovesPathLinesWithTheSection()
    {
        TodoDocument doc = Parse("---\nsection Q1 launch › Design = @color=blue\n---\n# Q1 launch\n## Design\n# Home\n## Design\n");
        List<string> lines = TodoSections.ChangeLevel(doc, 4, -1)!;
        Assert.DoesNotContain(lines, static l => l.StartsWith("section Q1 launch › Design", System.StringComparison.Ordinal));
        Assert.Contains("# Design", lines);
    }

    [Fact]
    public void NoSectionLaneStaysWhenAHeadingOfThatNameOnlyHasSubsections()
    {
        TodoDocument doc = Parse("---\nset lanes = section\n---\n[ ] Loose task\n# No section\n## Inner\n[ ] Inside\n");
        Assert.Contains("No section", TodoBoard.Build(doc).Select(static l => l.Name));
    }

    [Fact]
    public void HeadingWithAnEqualsSignCanBeColoured()
    {
        TodoDocument doc = Parse("# Budget = 2027\n[ ] Plan\n");
        TodoDocument coloured = Parse(string.Join("\n", TodoSections.SetColor(doc, doc.Sections[0], "blue")));
        Assert.Equal(("blue", false), TodoSections.ColorOf(coloured.Header, coloured.Sections[0]));
    }

    [Fact]
    public void ClearingOneOfTwoSectionsColouredByNameKeepsTheOther()
    {
        TodoDocument doc = Parse("---\nsection Design = @color=blue\n---\n# Q1 launch\n## Design\n# Home\n## Design\n");
        TodoDocument cleared = Parse(string.Join("\n", TodoSections.SetColor(doc, doc.Sections[1], null)));
        Assert.Equal((null, false), TodoSections.ColorOf(cleared.Header, cleared.Sections[1]));
        Assert.Equal(("blue", false), TodoSections.ColorOf(cleared.Header, cleared.Sections[3]));
    }

    [Fact]
    public void MovingOutToASharedNameKeepsTheOtherSectionUncoloured()
    {
        TodoDocument doc = Parse("---\nsection Q1 launch › Design = @color=blue\n---\n# Q1 launch\n## Design\n# Home\n## Design\n");
        TodoDocument moved = Parse(string.Join("\n", TodoSections.ChangeLevel(doc, 4, -1)!));
        Assert.Equal(("blue", false), TodoSections.ColorOf(moved.Header, moved.Sections.Single(s => s.Level == 1 && s.Name == "Design")));
        Assert.Equal((null, false), TodoSections.ColorOf(moved.Header, moved.Sections.Single(s => s.Path.Count == 2 && s.Name == "Design")));
    }

    [Fact]
    public void MovingOutASectionCarriesTheColourOfTheSectionsAfterIt()
    {
        TodoDocument doc = Parse("---\nsection A › C = @color=blue\n---\n# A\n## B\n## C\n");
        TodoDocument moved = Parse(string.Join("\n", TodoSections.ChangeLevel(doc, 4, -1)!));
        TodoHeading c = moved.Sections.Single(s => s.Name == "C");
        Assert.Equal("B › C", TodoSections.PathText(c));
        Assert.Equal(("blue", false), TodoSections.ColorOf(moved.Header, c));
    }

    [Fact]
    public void RenameMovesTheColourLine()
    {
        TodoDocument doc = Parse(Sheet);
        List<string> lines = TodoSections.Rename(doc, "Q1 launch", "Q2 launch");
        Assert.Equal("section Q2 launch = @color=blue", lines[1]);
    }

    [Fact]
    public void TabMakesASubsectionWithItsOwnSubsectionsAndShiftTabUndoesIt()
    {
        TodoDocument doc = Parse("# Q1 launch\n[ ] Plan\n# Design\n## Mock-ups\n[ ] Landing\n# Home\n");
        int design = 2;
        Assert.True(TodoSections.CanChangeLevel(doc, design, 1));
        Assert.Equal("Q1 launch", TodoSections.NewParent(doc, design)!.Name);

        List<string> nested = TodoSections.ChangeLevel(doc, design, 1)!;
        Assert.Equal(["# Q1 launch", "[ ] Plan", "## Design", "### Mock-ups", "[ ] Landing", "# Home", string.Empty], nested);

        List<string> back = TodoSections.ChangeLevel(Parse(string.Join("\n", nested)), design, -1)!;
        Assert.Equal(doc.Lines, back);
    }

    [Fact]
    public void FirstHeadingAndTopSectionsCannotMove()
    {
        TodoDocument doc = Parse("# Q1 launch\n# Home\n");
        Assert.False(TodoSections.CanChangeLevel(doc, 0, 1));
        Assert.Null(TodoSections.ChangeLevel(doc, 0, 1));
        Assert.False(TodoSections.CanChangeLevel(doc, 1, -1));
        Assert.Null(TodoSections.ChangeLevel(doc, 5, 1));
    }

    [Fact]
    public void NoHeadingGoesPastSixLevels()
    {
        TodoDocument doc = Parse("# A\n# B\n###### Deep\n");
        Assert.False(TodoSections.CanChangeLevel(doc, 1, 1));
    }

    [Fact]
    public void OutlineParentsAddUpTheirSubsections()
    {
        List<TodoOutlineEntry> outline = TodoOutline.Build(Parse(Sheet));
        TodoOutlineEntry launch = outline.Single(e => e.Name == "Q1 launch");
        TodoOutlineEntry design = outline.Single(e => e.Name == "Design");
        TodoOutlineEntry later = outline.Single(e => e.Name == "Later");

        Assert.Equal((0, 2, 1, true), (launch.Open, launch.TotalOpen, launch.TotalClosed, launch.HasChildren));
        Assert.Equal((1, 1, false, "blue", true), (design.Open, design.Closed, design.HasChildren, design.Color, design.Inherited));
        Assert.Equal("Q1 launch › Design", design.Path);
        Assert.Equal((1, false, null), (later.TotalOpen, later.HasChildren, later.Color));
    }

    [Fact]
    public void SheetWithoutSubsectionsOrColoursAddsNothing()
    {
        List<TodoOutlineEntry> outline = TodoOutline.Build(Parse("# A\n[ ] One\n# B\n[ ] Two\n"));
        Assert.All(outline, e => Assert.False(e.HasChildren));
        Assert.All(outline, e => Assert.Null(e.Color));
        Assert.All(outline, e => Assert.Equal(e.Open, e.TotalOpen));
    }

    [Fact]
    public void BoardGivesNoLaneToAParentWithOnlySubsections()
    {
        TodoDocument doc = Parse("---\nset lanes = section\n---\n# Q1 launch\n## Design\n[ ] Landing\n# Home\n[ ] Fix the gate\n## Repairs\n[ ] Plumber\n");
        List<string> lanes = TodoBoard.Build(doc).Select(static l => l.Name).ToList();
        Assert.Equal(["Design", "Home", "Repairs"], lanes);
    }

    [Fact]
    public void EmptySectionWithoutSubsectionsKeepsItsLane()
    {
        TodoDocument doc = Parse("---\nset lanes = section\n---\n# Inbox\n# Home\n[ ] Fix the gate\n");
        Assert.Equal(["Inbox", "Home"], TodoBoard.Build(doc).Select(static l => l.Name));
    }

    [Fact]
    public void SidePanelFoldsASectionAndCountsItsSubsections()
    {
        // Folding refreshes the panel at once, without waiting for the idle refresh.
        TodoWorkspaceViewModel vm = new(() => new System.DateTime(2026, 12, 21));
        vm.SetText(Sheet);
        TodoOutlineEntry entry = TodoOutline.Build(vm.Document).Single(e => e.Name == "Q1 launch");
        vm.ToggleSection(new TodoSectionItem(entry));

        TodoSectionItem launch = vm.Sections.Single(s => s.Name == "Q1 launch");
        Assert.True(launch.Collapsed);
        Assert.Equal("2", launch.CountText);
        Assert.True(launch.HasChevron && launch.ShowChevronRoom && launch.ShowDotRoom);
        Assert.DoesNotContain(vm.Sections, s => s.Name == "Design");
        Assert.Contains(vm.Sections, s => s.Name == "Repairs");

        vm.ToggleSection(launch);
        Assert.False(vm.Sections.Single(s => s.Name == "Q1 launch").Collapsed);
        Assert.Contains(vm.Sections, s => s.Name == "Design");
    }

    [Fact]
    public void RowsNameTheSectionPathAndColourItsChip()
    {
        TodoDocument doc = Parse(Sheet);
        TodoTask landing = doc.AllTasks().Single(t => t.Title == "Landing page");
        TodoTask plumber = doc.AllTasks().Single(t => t.Title == "Call the plumber");

        TodoRowViewModel coloured = new(landing, null, false, null) { Header = doc.Header };
        Assert.True(coloured.HasSectionChip);
        Assert.Equal("Q1 launch › Design", coloured.SectionChipText);
        Assert.DoesNotContain("Design", coloured.Details);

        TodoRowViewModel plain = new(plumber, null, false, null) { Header = doc.Header };
        Assert.False(plain.HasSectionChip);
        Assert.Contains("Home › Repairs", plain.Details);
    }
}
