namespace Devolutions.Todomark.Tests.Import;

using System.Linq;
using Devolutions.Todomark.Import;

public class TrelloImporterTests
{
    private static readonly TrelloImporter Importer = new();

    [Fact]
    public void TheSampleImportsAndMatchesTheCheckedInOutput()
    {
        TodoImportResult result = PlanningImportSamples.Run(Importer, "trello", "board.json");
        PlanningImportSamples.AssertNoteRules(result);
        TodoDocument doc = TodoParser.Parse(result.Text);
        Assert.Equal(["Website relaunch", "To do", "Doing", "Done", "Parking lot"], doc.Sections.Select(static s => s.Name).ToArray());
        TodoTask home = PlanningImportSamples.Single(doc, "Draft the new home page");
        Assert.Equal("2026-12-18", home.Due);
        Assert.Equal("2026-12-14", home.Start);
        Assert.Equal(["ana-lopez"], home.People.Select(static p => p.Name!).ToArray());
        Assert.Contains(home.Tags, static t => t.Name == "design");
        Assert.Contains(home.Description, static d => d.Text == "https://trello.com/c/Hx1yZ2ab");
        Assert.Equal(2, home.Notes.Count);
        TodoTask sections = home.Children.Single();
        Assert.Equal("Sections", sections.Title);
        Assert.Equal(["Hero", "Features", "Pricing teaser"], sections.Children.Select(static c => c.Title).ToArray());
        Assert.Equal('x', sections.Children[0].Char);
        Assert.Equal('x', PlanningImportSamples.Single(doc, "Set up analytics").Char);
        Assert.Equal(0, PlanningImportSamples.Single(doc, "Pick the hosting plan").Priority);
        Assert.Contains(PlanningImportSamples.Single(doc, "Old banner").NonTwinTags, static t => t.Name == "trello.archived");
        Assert.Contains(PlanningImportSamples.Single(doc, "Video background").NonTwinTags, static t => t.Name == "trello.archived");
    }

    [Fact]
    public void TheImporterIdentifiesItself()
    {
        Assert.Equal("trello", Importer.Id);
        Assert.True(Importer.LooksLike("{\"name\":\"b\",\"lists\":[],\"cards\":[]}"));
        Assert.False(Importer.LooksLike("{\"kind\":\"tasks#taskLists\"}"));
        Assert.IsType<TrelloImporter>(TodoImporters.Guess("board.json", "{\"name\":\"b\",\"lists\":[],\"cards\":[]}"));
    }

    [Fact]
    public void ACardWhoseListIsMissingIsStillImported()
    {
        TodoImportResult result = Importer.Import("{\"name\":\"B\",\"lists\":[],\"cards\":[{\"id\":\"c\",\"name\":\"Lost card\",\"idList\":\"x\"}]}", PlanningImportSamples.Now);
        Assert.Equal("Lost card", TodoParser.Parse(result.Text).AllTasks().Single().Title);
    }
}
