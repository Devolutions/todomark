namespace Devolutions.Todomark.Tests;

using System.Collections.Generic;
using System.Linq;
using Xunit;

public class TodoMoveSectionTests
{
    private const string Sheet = "---\nset done = bottom\n---\n# Work\n[ ] A\n    > note\n\n## Client\n[ ] B\n\n# Home\n[ ] C\n\n\n# Done\n[x] D\n";

    private const string TitleSheet = "DEVEX\n[ ] Build\n[ ] Ship\n\nDEVSEC\n[ ] Audit\n\nMISC\n[ ] Clean\n";

    private static (List<string> Lines, int Line) Move(string text, int section, int? before) =>
        TodoEdits.MoveSection(TodoParser.Parse(text), section, before);

    [Fact]
    public void ASectionMovesBeforeAnotherWithItsSubSections()
    {
        (List<string> lines, int line) = Move(Sheet, 3, 14);

        Assert.Equal(["---", "set done = bottom", "---", "# Home", "[ ] C", "", "# Work", "[ ] A", "    > note", "", "## Client", "[ ] B", "", "# Done", "[x] D", ""], lines);
        Assert.Equal("# Work", lines[line]);
    }

    [Fact]
    public void ASectionMovesUpBeforeTheFirstOne()
    {
        (List<string> lines, int line) = Move(Sheet, 10, 3);

        Assert.Equal(["---", "set done = bottom", "---", "# Home", "[ ] C", "", "# Work", "[ ] A", "    > note", "", "## Client", "[ ] B", "", "# Done", "[x] D", ""], lines);
        Assert.Equal("# Home", lines[line]);
    }

    [Fact]
    public void ASectionMovesToTheEnd()
    {
        (List<string> lines, int line) = Move(Sheet, 10, null);

        Assert.Equal(["---", "set done = bottom", "---", "# Work", "[ ] A", "    > note", "", "## Client", "[ ] B", "", "# Done", "[x] D", "", "# Home", "[ ] C", ""], lines);
        Assert.Equal("# Home", lines[line]);
    }

    [Fact]
    public void ASubSectionMovesAlone()
    {
        (List<string> lines, _) = Move(Sheet, 7, 3);

        Assert.Equal(["---", "set done = bottom", "---", "## Client", "[ ] B", "", "# Work", "[ ] A", "    > note", "", "# Home", "[ ] C", "", "", "# Done", "[x] D", ""], lines);
        (lines, _) = Move(Sheet, 7, 14);
        Assert.Equal(["---", "set done = bottom", "---", "# Work", "[ ] A", "    > note", "", "# Home", "[ ] C", "", "## Client", "[ ] B", "", "# Done", "[x] D", ""], lines);
    }

    [Fact]
    public void DroppingASectionInsideItselfOrInPlaceChangesNothing()
    {
        string[] before = TodoParser.Parse(Sheet).Lines.ToArray();

        Assert.Equal(before, Move(Sheet, 3, 7).Lines);
        Assert.Equal(before, Move(Sheet, 3, 3).Lines);
        Assert.Equal(before, Move(Sheet, 3, 10).Lines);
        Assert.Equal(before, Move(Sheet, 14, null).Lines);
        Assert.Equal(before, Move(Sheet, 5, 10).Lines);
    }

    [Fact]
    public void TitleLineSectionsMoveLikeHeadings()
    {
        (List<string> lines, int line) = Move(TitleSheet, 7, 0);

        Assert.Equal(["MISC", "[ ] Clean", "", "DEVEX", "[ ] Build", "[ ] Ship", "", "DEVSEC", "[ ] Audit", ""], lines);
        Assert.Equal(0, line);
    }

    [Theory]
    [InlineData(Sheet)]
    [InlineData(TitleSheet)]
    [InlineData("loose task line\n\n# A\n[ ] 1\n# B\n[ ] 2\n\n\n\n# C\n[ ] 3")]
    public void EveryMoveKeepsEachLineExactlyOnceWithOneBlankBetweenSections(string text)
    {
        TodoDocument doc = TodoParser.Parse(text);
        List<string> expected = doc.Lines.Where(static l => !TodoParser.IsBlank(l)).Order().ToList();
        List<TodoOutlineEntry> outline = TodoOutline.Build(doc);
        foreach (TodoOutlineEntry source in outline)
        {
            foreach (int? target in outline.Select(static e => (int?)e.Line).Append(null))
            {
                (List<string> lines, int line) = TodoEdits.MoveSection(doc, source.Line, target);

                Assert.Equal(expected, lines.Where(static l => !TodoParser.IsBlank(l)).Order().ToList());
                Assert.Equal(doc.Lines[source.Line], lines[line]);
                Assert.True(DoubleBlanks(lines) <= DoubleBlanks(doc.Lines), "a double blank line appeared moving " + source.Name + " before " + target);

                // The moved section's own lines stay together and in order.
                (int start, int end) = TodoEdits.SectionSpan(doc, outline, source.Line)!.Value;
                Assert.Equal(doc.Lines.Skip(start).Take(end - start), lines.Skip(line).Take(end - start));
            }
        }
    }

    private static int DoubleBlanks(IReadOnlyList<string> lines) =>
        Enumerable.Range(1, System.Math.Max(0, lines.Count - 1)).Count(j => TodoParser.IsBlank(lines[j]) && TodoParser.IsBlank(lines[j - 1]));
}
