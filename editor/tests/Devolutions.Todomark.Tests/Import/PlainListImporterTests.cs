namespace Devolutions.Todomark.Tests.Import;

using System.Linq;
using Devolutions.Todomark.Import;

public class PlainListImporterTests
{
    private static readonly PlainListImporter Importer = new();

    private static TodoDocument Read(string text) => TodoParser.Parse(Importer.Import(text, PlanningImportSamples.Now).Text);

    [Fact]
    public void TheSampleImportsAndMatchesTheCheckedInOutput()
    {
        TodoImportResult result = PlanningImportSamples.Run(Importer, "plain", "sample.txt");
        PlanningImportSamples.AssertNoteRules(result);
        TodoDocument doc = TodoParser.Parse(result.Text);
        Assert.Equal(["Groceries", "Work"], doc.Sections.Select(static s => s.Name).ToArray());
        Assert.Equal('x', PlanningImportSamples.Single(doc, "Bread").Char);
        Assert.Empty(PlanningImportSamples.Single(doc, "Coffee").People);
        Assert.Equal("Ask facilities about the projector", PlanningImportSamples.Single(doc, "Book the meeting room").Children.Single().Title);
        Assert.Equal('x', PlanningImportSamples.Single(doc, "Reply to Ana").Char);
        Assert.Null(PlanningImportSamples.Single(doc, "Renew the car insurance").Due);
    }

    [Theory]
    [InlineData("- Milk", ' ')]
    [InlineData("* Milk", ' ')]
    [InlineData("• Milk", ' ')]
    [InlineData("◦ Milk", ' ')]
    [InlineData("○ Milk", ' ')]
    [InlineData("☐ Milk", ' ')]
    [InlineData("12. Milk", ' ')]
    [InlineData("Milk", ' ')]
    [InlineData("☑ Milk", 'x')]
    [InlineData("✓ Milk", 'x')]
    [InlineData("✔ Milk", 'x')]
    [InlineData("- [x] Milk", 'x')]
    public void BulletsAndCheckGlyphsAreStripped(string line, char box)
    {
        TodoTask task = Read(line).AllTasks().Single();
        Assert.Equal("Milk", task.Title);
        Assert.Equal(box, task.Char);
    }

    [Fact]
    public void AColonLineWithNothingAfterItIsATask()
    {
        TodoDocument doc = Read("Remember:");
        Assert.Empty(doc.Sections);
        Assert.Equal("Remember:", doc.AllTasks().Single().Title);
    }

    [Fact]
    public void ItIsOnlyAFallbackAndNeverBeatsAnotherFormat()
    {
        Assert.Empty(Importer.Extensions);
        Assert.IsType<PlainListImporter>(TodoImporters.Guess("pasted", "Milk\nEggs\n"));
        Assert.IsType<MarkdownImporter>(TodoImporters.Guess("notes.md", "- milk\n"));
        Assert.IsNotType<PlainListImporter>(TodoImporters.Guess("pasted", "- [ ] Milk\n"));
        Assert.Null(TodoImporters.Guess("empty", "  \n"));
    }
}
