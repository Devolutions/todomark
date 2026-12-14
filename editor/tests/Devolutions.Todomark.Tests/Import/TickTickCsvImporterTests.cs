namespace Devolutions.Todomark.Tests.Import;

using System.Linq;
using Devolutions.Todomark.Import;

public class TickTickCsvImporterTests
{
    private const string Header = "\"Folder Name\",\"List Name\",\"Title\",\"Kind\",\"Tags\",\"Content\",\"Is Check list\",\"Start Date\",\"Due Date\",\"Reminder\",\"Repeat\",\"Priority\",\"Status\",\"Created Time\",\"Completed Time\",\"Order\",\"Timezone\",\"Is All Day\",\"Is Floating\",\"Column Name\",\"Column Order\",\"View Mode\",\"taskId\",\"parentId\"\n";

    private static readonly TickTickCsvImporter Importer = new();

    private static TodoTask One(string row) => TodoParser.Parse(Importer.Import(Header + row, PlanningImportSamples.Now).Text).AllTasks().First();

    [Fact]
    public void TheSampleImportsAndMatchesTheCheckedInOutput()
    {
        TodoImportResult result = PlanningImportSamples.Run(Importer, "ticktick-csv", "sample.csv");
        PlanningImportSamples.AssertNoteRules(result);
        TodoDocument doc = TodoParser.Parse(result.Text);
        Assert.Equal(["Work", "Projects", "Inbox"], doc.Sections.Select(static s => s.Name).ToArray());
        TodoTask report = PlanningImportSamples.Single(doc, "Write the Q1 report");
        Assert.Equal(3, report.Priority);
        Assert.Equal("2027-01-15", report.Due);
        Assert.Equal("Collect the numbers", report.Children.Single().Title);
        TodoTask standup = PlanningImportSamples.Single(doc, "Team standup");
        Assert.Equal("weekday", TodoPlanning.Tag(standup, "every"));
        Assert.Equal("09:30", TodoPlanning.Tag(standup, "at"));
        Assert.Equal("last:day", TodoPlanning.Tag(PlanningImportSamples.Single(doc, "Pay the contractors"), "every"));
        Assert.Equal("3days", TodoPlanning.Tag(PlanningImportSamples.Single(doc, "Water the plants"), "every"));
        TodoTask packing = PlanningImportSamples.Single(doc, "Packing list");
        Assert.Equal("2026-12-19", packing.Due);
        Assert.Equal(["Passport", "Chargers", "Book #3"], packing.Children.Select(static c => c.Title).ToArray());
        Assert.Equal('x', packing.Children[1].Char);
        TodoTask mom = PlanningImportSamples.Single(doc, "Call mom");
        Assert.Null(TodoPlanning.Tag(mom, "every"));
        Assert.Contains(mom.NonTwinTags, static t => t.Name == "ticktick.repeat");
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("1", 1)]
    [InlineData("3", 2)]
    [InlineData("5", 3)]
    public void PrioritiesMapToBangs(string priority, int bangs)
    {
        TodoTask task = One("\"\",\"Inbox\",\"Task\",\"TEXT\",\"\",\"\",\"N\",\"\",\"\",\"\",\"\",\"" + priority + "\",\"0\",\"\",\"\",\"0\",\"\",\"true\",\"false\",\"\",\"\",\"list\",\"t1\",\"\"\n");
        Assert.Equal(bangs, task.Priority);
    }

    [Theory]
    [InlineData("0", ' ')]
    [InlineData("1", 'x')]
    [InlineData("2", 'x')]
    public void StatusMapsToTheBox(string status, char box)
    {
        TodoTask task = One("\"\",\"Inbox\",\"Task\",\"TEXT\",\"\",\"\",\"N\",\"\",\"\",\"\",\"\",\"0\",\"" + status + "\",\"\",\"\",\"0\",\"\",\"true\",\"false\",\"\",\"\",\"list\",\"t1\",\"\"\n");
        Assert.Equal(box, task.Char);
    }

    [Fact]
    public void TheImporterIdentifiesItself()
    {
        Assert.Equal("ticktick-csv", Importer.Id);
        Assert.True(Importer.LooksLike("\"Date: x\"\n" + Header));
        Assert.False(Importer.LooksLike("TYPE,CONTENT,DESCRIPTION\n"));
        Assert.IsType<TickTickCsvImporter>(TodoImporters.Guess("backup.csv", "\"Date: x\"\n" + Header));
        Assert.IsType<TodoistCsvImporter>(TodoImporters.Guess("project.csv", "TYPE,CONTENT,DESCRIPTION\ntask,a,\n"));
    }
}
