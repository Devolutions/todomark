namespace Devolutions.Todomark.Tests.Import;

using System.Linq;
using Devolutions.Todomark.Import;

public class ICalendarImporterTests
{
    private static readonly ICalendarImporter Importer = new();

    private static TodoTask One(string props) => TodoParser.Parse(Importer.Import("BEGIN:VCALENDAR\r\nBEGIN:VTODO\r\nUID:1\r\n" + props + "END:VTODO\r\nEND:VCALENDAR\r\n", PlanningImportSamples.Now).Text).AllTasks().Single();

    [Fact]
    public void TheSampleImportsAndMatchesTheCheckedInOutput()
    {
        TodoImportResult result = PlanningImportSamples.Run(Importer, "ical", "sample.ics");
        PlanningImportSamples.AssertNoteRules(result);
        TodoDocument doc = TodoParser.Parse(result.Text);
        Assert.Equal(["Personal"], doc.Sections.Select(static s => s.Name).ToArray());
        TodoTask passport = PlanningImportSamples.Single(doc, "Renew passport");
        Assert.Equal(3, passport.Priority);
        Assert.Equal("2027-01-15", passport.Due);
        Assert.Equal(["Admin", "Travel_plans"], passport.Tags.Select(static t => t.Name!).Where(static n => !TodoPlanning.IsReservedTag(n)).ToArray());
        Assert.Equal("Fill in the form", passport.Children.Single().Title);
        Assert.Equal('-', passport.Children[0].Char);
        Assert.Contains(passport.Description, static d => d.Text == "Form B, page 2; sign twice.");
        TodoTask bins = PlanningImportSamples.Single(doc, "Take the bins out");
        Assert.Equal("tuesday", TodoPlanning.Tag(bins, "every"));
        Assert.Equal("20:00", TodoPlanning.Tag(bins, "at"));
        TodoTask rent = PlanningImportSamples.Single(doc, "Pay rent");
        Assert.Equal("month:1", TodoPlanning.Tag(rent, "every"));
        Assert.Equal("2027-12-01", TodoPlanning.Tag(rent, "until"));
        Assert.Equal(1, rent.Priority);
        Assert.Equal('x', PlanningImportSamples.Single(doc, "Return the library books").Char);
        Assert.Equal('~', PlanningImportSamples.Single(doc, "Sell the old bike").Char);
        Assert.Equal("1st:saturday", TodoPlanning.Tag(PlanningImportSamples.Single(doc, "Check the smoke alarm"), "every"));
        Assert.DoesNotContain(doc.AllTasks(), static t => t.Title.Contains("Dinner", System.StringComparison.Ordinal));
    }

    [Fact]
    public void TheImporterIdentifiesItself()
    {
        Assert.Equal("ical", Importer.Id);
        Assert.Contains(".ics", Importer.Extensions);
        Assert.True(Importer.LooksLike("BEGIN:VCALENDAR\nBEGIN:VTODO\n"));
        Assert.False(Importer.LooksLike("BEGIN:VCALENDAR\nBEGIN:VEVENT\n"));
    }

    [Theory]
    [InlineData("NEEDS-ACTION", ' ')]
    [InlineData("IN-PROCESS", '-')]
    [InlineData("COMPLETED", 'x')]
    [InlineData("CANCELLED", '~')]
    public void StatusMapsToTheBox(string status, char box)
    {
        Assert.Equal(box, One("SUMMARY:A\r\nSTATUS:" + status + "\r\n").Char);
    }

    [Theory]
    [InlineData("1", 3)]
    [InlineData("4", 3)]
    [InlineData("5", 2)]
    [InlineData("6", 1)]
    [InlineData("9", 1)]
    [InlineData("0", 0)]
    public void PriorityMapsToBangs(string priority, int bangs)
    {
        Assert.Equal(bangs, One("SUMMARY:A\r\nPRIORITY:" + priority + "\r\n").Priority);
    }

    [Fact]
    public void FoldedLinesAreUnfoldedAndTextUnescaped()
    {
        TodoTask task = One("SUMMARY:Buy milk\\, eggs\r\n  and bread\r\n");
        Assert.Equal("Buy milk, eggs and bread", task.Title);
    }

    [Theory]
    [InlineData("FREQ=DAILY", "day")]
    [InlineData("FREQ=DAILY;INTERVAL=2", "2days")]
    [InlineData("FREQ=WEEKLY", "week")]
    [InlineData("FREQ=WEEKLY;BYDAY=MO,TH", "monday,thursday")]
    [InlineData("FREQ=WEEKLY;INTERVAL=2;BYDAY=FR", "2weeks")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=15", "month:15")]
    [InlineData("FREQ=MONTHLY;BYDAY=-1FR", "last:friday")]
    [InlineData("FREQ=MONTHLY;BYDAY=TU;BYSETPOS=2", "2nd:tuesday")]
    [InlineData("FREQ=MONTHLY;INTERVAL=3", "3months")]
    [InlineData("FREQ=YEARLY", "year")]
    public void ARepeatRuleBecomesEvery(string rrule, string every)
    {
        TodoTask task = One("SUMMARY:A\r\nDUE;VALUE=DATE:20270101\r\nRRULE:" + rrule + "\r\n");
        Assert.Equal(every, TodoPlanning.Tag(task, "every"));
    }

    [Fact]
    public void ARepeatTodomarkCannotSayIsKeptInATag()
    {
        TodoTask task = One("SUMMARY:A\r\nRRULE:FREQ=MINUTELY;INTERVAL=30\r\n");
        Assert.Null(TodoPlanning.Tag(task, "every"));
        Assert.Contains(task.NonTwinTags, static t => t.Name == "ical.repeat" && t.Value == "FREQ=MINUTELY;INTERVAL=30");
    }
}
