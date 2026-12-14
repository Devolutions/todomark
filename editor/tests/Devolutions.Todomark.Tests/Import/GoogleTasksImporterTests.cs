namespace Devolutions.Todomark.Tests.Import;

using System.Linq;
using Devolutions.Todomark.Import;

public class GoogleTasksImporterTests
{
    private static readonly GoogleTasksImporter Importer = new();

    private static TodoImportResult Run(string tasks) => Importer.Import("{\"kind\":\"tasks#taskLists\",\"items\":[{\"kind\":\"tasks#taskList\",\"id\":\"L1\",\"title\":\"Inbox\",\"items\":[" + tasks + "]}]}", PlanningImportSamples.Now);

    [Fact]
    public void TheSampleImportsAndMatchesTheCheckedInOutput()
    {
        TodoImportResult result = PlanningImportSamples.Run(Importer, "google-tasks", "Tasks.json");
        PlanningImportSamples.AssertNoteRules(result);
        TodoDocument doc = TodoParser.Parse(result.Text);
        Assert.Equal(["My Tasks", "Groceries"], doc.Sections.Select(static s => s.Name).ToArray());
        TodoTask insurance = PlanningImportSamples.Single(doc, "Renew the car insurance");
        Assert.Equal("2026-12-20", insurance.Due);
        Assert.Equal(["Get two quotes", "Call the broker #2 about it"], insurance.Children.Select(static c => c.Title).ToArray());
        Assert.Empty(insurance.Children[1].People);
        Assert.Equal(["Milk ~1L", "Coffee beans"], doc.Tasks.Where(static t => t.Section?.Name == "Groceries").Select(static t => t.Title).ToArray());
    }

    [Fact]
    public void TheImporterIdentifiesItself()
    {
        Assert.Equal("google-tasks", Importer.Id);
        Assert.True(Importer.LooksLike("{ \"kind\": \"tasks#taskLists\", \"items\": [] }"));
        Assert.False(Importer.LooksLike("{ \"cards\": [], \"lists\": [] }"));
        Assert.IsType<GoogleTasksImporter>(TodoImporters.Guess("Tasks.json", "{\"kind\":\"tasks#taskLists\",\"items\":[]}"));
    }

    [Fact]
    public void ACompletedTaskIsDoneWithItsDay()
    {
        TodoTask task = TodoParser.Parse(Run("{\"id\":\"t\",\"title\":\"Done thing\",\"status\":\"completed\",\"completed\":\"2026-12-11T15:30:00.000Z\"}").Text).AllTasks().Single();
        Assert.Equal('x', task.Char);
        Assert.Equal("2026-12-11", TodoPlanning.Tag(task, "done"));
    }

    [Fact]
    public void NotesBecomeDescriptionLines()
    {
        TodoTask task = TodoParser.Parse(Run("{\"id\":\"t\",\"title\":\"A\",\"notes\":\"one\\ntwo\\n> three\"}").Text).AllTasks().Single();
        Assert.Equal(3, task.Description.Count);
        Assert.Empty(task.Notes);
    }

    [Fact]
    public void AMissingParentLeavesTheTaskAtTheTop()
    {
        TodoImportResult result = Run("{\"id\":\"t\",\"title\":\"Orphan\",\"parent\":\"gone\"}");
        Assert.Single(TodoParser.Parse(result.Text).Tasks);
        Assert.Contains(result.Notes, static n => n.Feature == "nesting" && n.Fidelity == TodoImportFidelity.Approximated);
    }

    [Fact]
    public void InvalidJsonIsReportedNotThrown()
    {
        TodoImportResult result = Importer.Import("{ not json", PlanningImportSamples.Now);
        Assert.Empty(result.Lines);
        Assert.Contains(result.Notes, static n => n.Fidelity == TodoImportFidelity.Lost);
    }
}
