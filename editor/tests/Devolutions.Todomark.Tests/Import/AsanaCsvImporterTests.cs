namespace Devolutions.Todomark.Tests.Import;

using System.Linq;
using Devolutions.Todomark.Import;

public class AsanaCsvImporterTests
{
    private const string Header = "Task ID,Created At,Completed At,Last Modified,Name,Section/Column,Assignee,Assignee Email,Start Date,Due Date,Tags,Notes,Projects,Parent task\n";

    private static readonly AsanaCsvImporter Importer = new();

    [Fact]
    public void TheSampleImportsAndMatchesTheCheckedInOutput()
    {
        TodoImportResult result = PlanningImportSamples.Run(Importer, "asana-csv", "sample.csv");
        PlanningImportSamples.AssertNoteRules(result);
        TodoDocument doc = TodoParser.Parse(result.Text);
        Assert.Equal(["Marketing launch", "Planning", "Content", "Untitled section"], doc.Sections.Select(static s => s.Name).ToArray());
        TodoTask plan = PlanningImportSamples.Single(doc, "Plan the launch event");
        Assert.Equal(["ana-lopez"], plan.People.Select(static p => p.Name!).ToArray());
        Assert.Equal("2027-01-20", plan.Due);
        Assert.Equal("2026-12-14", plan.Start);
        Assert.Equal(["Shortlist venues", "Send invitations"], plan.Children.Select(static c => c.Title).ToArray());
        Assert.Equal('x', plan.Children[0].Char);
        Assert.Contains(plan.Properties, static p => p.Name == "asana.effort" && p.Value == "High");
        Assert.Equal(["jean-pierre-tremblay"], PlanningImportSamples.Single(doc, "Write the press release").People.Select(static p => p.Name!).ToArray());
    }

    [Fact]
    public void TheImporterIdentifiesItself()
    {
        Assert.Equal("asana-csv", Importer.Id);
        Assert.True(Importer.LooksLike(Header));
        Assert.False(Importer.LooksLike("TYPE,CONTENT\n"));
        Assert.IsType<AsanaCsvImporter>(TodoImporters.Guess("export.csv", Header + "1,2026-12-01,,,A,S,,,,,,,P,\n"));
    }

    [Fact]
    public void SeveralProjectsAreKeptAsTags()
    {
        TodoImportResult result = Importer.Import(Header + "1,,,,A,S,,,,,,,P1,\n2,,,,B,S,,,,,,,P2,\n", PlanningImportSamples.Now);
        TodoTask a = TodoParser.Parse(result.Text).AllTasks().First();
        Assert.Contains(a.NonTwinTags, static t => t.Name == "asana.project" && t.Value == "P1");
    }
}
