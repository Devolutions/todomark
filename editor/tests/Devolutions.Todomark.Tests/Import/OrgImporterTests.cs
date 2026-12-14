namespace Devolutions.Todomark.Tests.Import;

using System;
using System.Collections.Generic;
using System.Linq;
using Devolutions.Todomark.Import;

public class OrgImporterTests
{
    private static readonly OrgImporter Importer = new();

    private static TodoImportResult Run(string org) => Importer.Import(org, PlanningImportSamples.Now);

    private static TodoDocument Read(string org) => TodoParser.Parse(Run(org).Text);

    private static TodoTask One(string org) => Read(org).AllTasks().First();

    private static List<string> TagNames(TodoTask task) => task.NonTwinTags.Select(static t => t.Name!).ToList();

    [Fact]
    public void TheSampleImportsAndMatchesTheCheckedInOutput()
    {
        TodoImportResult result = PlanningImportSamples.Run(Importer, "org", "sample.org");
        PlanningImportSamples.AssertNoteRules(result);
        TodoDocument doc = TodoParser.Parse(result.Text);
        TodoTask report = PlanningImportSamples.Single(doc, "Write the Q1 report");
        Assert.Equal(3, report.Priority);
        Assert.Equal(TodoStatusKind.Active, PlanningImportSamples.Single(doc, "Order the new laptop").Status.Kind);
        Assert.Equal(report.Id, "7d3f9a10");
        Assert.Contains("[[#^7d3f9a10|the report]]", PlanningImportSamples.Single(doc, "Order the new laptop").Notes.Single().Text);
        Assert.Equal(["Projects :work:", "Home"], doc.Sections.Select(static s => s.Name).ToArray());
    }

    [Fact]
    public void TheImporterIdentifiesItself()
    {
        Assert.Equal("org", Importer.Id);
        Assert.Contains(".org", Importer.Extensions);
        Assert.True(Importer.LooksLike("#+TITLE: x\n* TODO a\n"));
        Assert.False(Importer.LooksLike("# Heading\n[ ] a\n"));
    }

    [Fact]
    public void TodoAndDoneAreOpenAndClosed()
    {
        List<TodoTask> tasks = Read("* TODO a\n* DONE b\n").AllTasks().ToList();
        Assert.Equal(' ', tasks[0].Char);
        Assert.Equal('x', tasks[1].Char);
    }

    [Fact]
    public void ACustomSequenceBecomesHeaderStatusesWithTheirKinds()
    {
        TodoImportResult result = Run("#+TODO: TODO NEXT WAITING | DONE CANCELLED\n* NEXT a\n* WAITING b\n* CANCELLED c\n* TODO d\n");
        TodoDocument doc = TodoParser.Parse(result.Text);
        List<TodoTask> tasks = doc.AllTasks().ToList();
        Assert.Equal(TodoStatusKind.Active, tasks[0].Status.Kind);
        Assert.Equal("next", tasks[0].Status.Name);
        Assert.Equal('>', tasks[1].Char);
        Assert.Equal('~', tasks[2].Char);
        Assert.Equal(TodoStatusKind.Closed, tasks[2].Status.Kind);
        Assert.Equal(TodoStatusKind.Open, tasks[3].Status.Kind);
        Assert.Single(doc.Header.Statuses);
    }

    [Fact]
    public void ACustomClosedKeywordIsClosed()
    {
        TodoDocument doc = Read("#+TODO: TODO | DONE ABANDONED\n* ABANDONED a\n");
        TodoTask task = doc.AllTasks().Single();
        Assert.Equal(TodoStatusKind.Closed, task.Status.Kind);
        Assert.Equal("abandoned", task.Status.Name);
    }

    [Fact]
    public void FastSelectionKeysAreRemovedAndNoted()
    {
        TodoImportResult result = Run("#+TODO: TODO(t) NEXT(n@/!) | DONE(d)\n* NEXT a\n");
        Assert.Equal("next", TodoParser.Parse(result.Text).AllTasks().Single().Status.Name);
        Assert.Contains(result.Notes, static n => n.Feature == "status-custom" && n.Fidelity == TodoImportFidelity.Lost);
    }

    [Fact]
    public void AHeadlineWithoutAKeywordIsAHeadingAndKeepsDeepTasksInItsSection()
    {
        TodoDocument doc = Read("* Projects\n** Sub\n*** TODO a\n* Home\n** TODO b\n");
        Assert.Equal(["Projects", "Sub", "Home"], doc.Sections.Select(static s => s.Name).ToArray());
        Assert.Equal(2, doc.Sections[1].Level);
        Assert.Equal("Sub", PlanningImportSamples.Single(doc, "a").Section!.Name);
        Assert.Equal("Home", PlanningImportSamples.Single(doc, "b").Section!.Name);
    }

    [Fact]
    public void ATodoUnderATodoIsASubtaskAtAnyDepth()
    {
        TodoDocument doc = Read("* TODO a\n** TODO b\n*** TODO c\n** TODO d\n* TODO e\n");
        Assert.Equal(2, doc.Tasks.Count);
        Assert.Equal(["b", "d"], doc.Tasks[0].Children.Select(static t => t.Title).ToArray());
        Assert.Equal("c", doc.Tasks[0].Children[0].Children.Single().Title);
    }

    [Fact]
    public void AHeadingWithoutAKeywordUnderATaskStaysAsText()
    {
        TodoImportResult result = Run("* TODO a\n** Notes\n*** TODO b\n");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();
        Assert.Equal("b", task.Children.Single().Title);
        Assert.Equal(["** Notes"], task.Description.Select(static d => d.Text).ToArray());
        Assert.Contains(result.Notes, static n => n.Feature == "nesting" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Theory]
    [InlineData("A", 3)]
    [InlineData("B", 2)]
    [InlineData("C", 1)]
    [InlineData("D", 0)]
    [InlineData("0", 0)]
    public void PrioritiesMapToBangsAndOthersKeepTheLetter(string letter, int bangs)
    {
        TodoTask task = One("* TODO [#" + letter + "] Task\n");
        Assert.Equal(bangs, task.Priority);
        Assert.Equal("Task", task.Title);
        if (bangs == 0)
        {
            Assert.Contains(task.NonTwinTags, t => t.Name == "org.priority" && t.Value == letter);
        }
    }

    [Fact]
    public void TagsBecomeTagsAndSymbolsInNamesAreReplaced()
    {
        TodoImportResult result = Run("* TODO Task :work:@home:a%b:done:Every:\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Equal(["work", "home", "a_b", "done", "Every"], TagNames(task));
        Assert.Equal("Task", task.Title);
        Assert.Null(task.Category);
        Assert.Equal(2, result.Notes.Count(static n => n.Feature == "tag" && n.Fidelity == TodoImportFidelity.Approximated));
    }

    [Fact]
    public void TagsDifferingOnlyByCaseAreNoted()
    {
        TodoImportResult result = Run("* TODO a :Work:\n* TODO b :work:\n");
        Assert.Equal(2, result.Notes.Count(static n => n.Why.Contains("differ only by case", StringComparison.Ordinal)));
    }

    [Fact]
    public void InheritedTagsAreNotCopiedAndThatIsNotedOnTheParentHeading()
    {
        TodoImportResult result = Run("* Projects :work:\n** TODO a\n");
        TodoDocument doc = TodoParser.Parse(result.Text);
        Assert.Empty(doc.AllTasks().Single().Tags);
        Assert.Contains(result.Notes, static n => n.Feature == "tag" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void DeadlineIsDueAndScheduledWithItIsScheduled()
    {
        TodoTask task = One("* TODO a\n  SCHEDULED: <2027-01-10 Sun> DEADLINE: <2027-01-15 Fri>\n");
        Assert.Equal("2027-01-15", task.Due);
        Assert.Equal("2027-01-10", TodoPlanning.Tag(task, "scheduled"));
        Assert.Null(task.Start);
    }

    [Fact]
    public void ScheduledAloneIsScheduledAndNeverDue()
    {
        TodoImportResult result = Run("* TODO a\n  SCHEDULED: <2027-01-10 Sun>\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Null(task.Due);
        Assert.Equal("2027-01-10", TodoPlanning.Tag(task, "scheduled"));
        Assert.Contains(result.Notes, static n => n.Feature == "scheduled" && n.Fidelity == TodoImportFidelity.Exact);
    }

    [Fact]
    public void ClosedBecomesTheDoneTagWithItsTime()
    {
        TodoTask task = One("* DONE a\n  CLOSED: [2027-01-10 Sun 14:22]\n");
        Assert.Equal("2027-01-10T14:22", TodoPlanning.Tag(task, "done"));
        TodoTask dateOnly = One("* DONE a\n  CLOSED: [2027-01-10 Sun]\n");
        Assert.Equal("2027-01-10", TodoPlanning.Tag(dateOnly, "done"));
    }

    [Fact]
    public void ATimeOfDayIsAtAndAWarningPeriodIsKeptInATag()
    {
        TodoImportResult result = Run("* TODO a\n  DEADLINE: <2027-01-15 Fri 17:00 -3d>\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Equal("2027-01-15", task.Due);
        Assert.Equal("17:00", TodoPlanning.Tag(task, "at"));
        Assert.Contains(task.NonTwinTags, static t => t.Name == "org.deadline-warning" && t.Value == "-3d");
        Assert.Contains(result.Notes, static n => n.Feature == "due-time" && n.Fidelity == TodoImportFidelity.Exact);
        Assert.Contains(result.Notes, static n => n.Feature == "deadline-warning");
    }

    [Fact]
    public void AScheduledRangeKeepsItsEndInATag()
    {
        TodoTask task = One("* TODO a\n  SCHEDULED: <2027-01-10 Sun>--<2027-01-12 Tue>\n");
        Assert.Equal("2027-01-10", TodoPlanning.Tag(task, "scheduled"));
        Assert.Null(task.Start);
        Assert.Null(task.Due);
        Assert.Contains(task.NonTwinTags, static t => t.Name == "org.scheduled-end" && t.Value == "2027-01-12");
    }

    [Theory]
    [InlineData("+1d", "day", TodoImportFidelity.Approximated)]
    [InlineData("+1w", "week", TodoImportFidelity.Approximated)]
    [InlineData("+2w", "2weeks", TodoImportFidelity.Approximated)]
    [InlineData("++1m", "month", TodoImportFidelity.Exact)]
    [InlineData("++1y", "year", TodoImportFidelity.Exact)]
    [InlineData(".+1d", "after:1day", TodoImportFidelity.Exact)]
    [InlineData(".+2w", "after:2weeks", TodoImportFidelity.Exact)]
    public void RepeatersBecomeEveryRules(string repeater, string rule, TodoImportFidelity fidelity)
    {
        TodoImportResult result = Run("* TODO a\n  DEADLINE: <2027-01-15 Fri " + repeater + ">\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Equal(rule, TodoPlanning.Tag(task, "every"));
        Assert.NotNull(TodoPlanning.ParseRule(rule));
        Assert.Contains(result.Notes, n => n.Feature.StartsWith("recurrence", StringComparison.Ordinal) && n.Fidelity == fidelity);
    }

    [Fact]
    public void AnHourlyRepeaterIsKeptInATagOnly()
    {
        TodoImportResult result = Run("* TODO a\n  DEADLINE: <2027-01-15 Fri +4h>\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Null(TodoPlanning.Tag(task, "every"));
        Assert.Contains(task.NonTwinTags, static t => t.Name == "org.repeat" && t.Value == "+4h");
    }

    [Fact]
    public void ARecurringScheduledOnlyTaskRepeatsFromItsScheduledDay()
    {
        TodoTask task = One("* TODO a\n  SCHEDULED: <2027-01-15 Fri +1w>\n");
        Assert.Null(task.Due);
        Assert.Equal("2027-01-15", TodoPlanning.Tag(task, "scheduled"));
        Assert.Equal("week", TodoPlanning.Tag(task, "every"));
        Assert.Equal("2027-01-22", TodoPlanning.NextOccurrence("week", task.Due, new DateTime(2027, 1, 15)));
    }

    [Theory]
    [InlineData("1:30", "~90m")]
    [InlineData("2:00", "~2h")]
    [InlineData("30min", "~30m")]
    [InlineData("2h", "~2h")]
    [InlineData("1d 3h", "~27h")]
    [InlineData("45", "~45m")]
    [InlineData("1.5h", "~90m")]
    public void EffortBecomesAnEstimate(string effort, string token)
    {
        TodoTask task = One("* TODO a\n  :PROPERTIES:\n  :EFFORT: " + effort + "\n  :END:\n");
        Assert.Contains(token, task.Markers.Select(static m => m.Raw));
        Assert.True(task.Estimate > 0);
    }

    [Fact]
    public void AnOrgDayEffortIsTwentyFourHoursAndSaysSo()
    {
        TodoImportResult result = Run("* TODO a\n  :PROPERTIES:\n  :EFFORT: 1d\n  :END:\n");
        Assert.Equal(24 * 60, TodoParser.Parse(result.Text).AllTasks().Single().Estimate);
        Assert.Contains(result.Notes, static n => n.Feature == "duration" && n.Fidelity == TodoImportFidelity.Approximated);
    }

    [Fact]
    public void AnEffortThatIsNotADurationIsKept()
    {
        TodoTask task = One("* TODO a\n  :PROPERTIES:\n  :EFFORT: big\n  :END:\n");
        Assert.Equal(0, task.Estimate);
        Assert.Contains(task.NonTwinTags, static t => t.Name == "org.effort" && t.Value == "big");
    }

    [Fact]
    public void CategoryAndOtherPropertiesAreMappedOrKept()
    {
        TodoTask task = One("* TODO a\n  :PROPERTIES:\n  :CATEGORY: Home care\n  :STYLE: habit\n  :CREATED: [2026-12-01 Tue]\n  :ORDERED: t\n  :END:\n");
        Assert.Equal("Home_care", task.Category);
        Assert.Equal(["org.style", "org.ordered"], task.Properties.Select(static p => p.Name).ToArray());
        Assert.Equal("habit", task.Properties[0].Value);
        Assert.Equal("2026-12-01", TodoPlanning.Tag(task, "created"));
    }

    [Fact]
    public void AnIdIsKeptAsAPropertyAndOnlyBecomesAnIdWhenLinkedTo()
    {
        TodoTask unlinked = One("* TODO a\n  :PROPERTIES:\n  :ID: 1234-abcd-5678\n  :END:\n");
        Assert.Null(unlinked.Id);
        Assert.Equal("1234-abcd-5678", unlinked.Properties.Single().Value);
        TodoDocument linked = Read("* TODO a\n  :PROPERTIES:\n  :ID: 1234-abcd-5678\n  :END:\n* TODO b see [[id:1234-abcd-5678]]\n");
        Assert.Equal("1234-abcd-5678", linked.Tasks[0].Id);
        Assert.Equal("b see a", linked.Tasks[1].Title);
        Assert.Equal("1234-abcd-5678", TodoLinks.Parse(linked.Tasks[1].Markers.Single(static m => m.Type == TodoMarkerType.SheetLink).Value!).Id);
    }

    [Fact]
    public void LinksBetweenHeadlinesBecomeSheetLinks()
    {
        TodoDocument doc = Read("* Notes\n* TODO a\n  :PROPERTIES:\n  :CUSTOM_ID: my-task\n  :END:\n* TODO b [[#my-task][the a]] and [[*Notes]] and [[*a]]\n");
        TodoTask b = PlanningImportSamples.Single(doc, "b");
        List<TodoMarker> links = b.Markers.Where(static m => m.Type == TodoMarkerType.SheetLink).ToList();
        Assert.Equal(3, links.Count);
        Assert.Equal("#^my-task|the a", links[0].Value);
        Assert.Equal("#Notes", links[1].Value);
        Assert.Equal("#^my-task|a", links[2].Value);
        Assert.Equal("my-task", doc.Tasks[0].Id);
    }

    [Fact]
    public void WebLinksKeepTheirAddressAndTextOutsideTheBrackets()
    {
        TodoImportResult result = Run("* TODO See [[https://example.com/a][the page]] and [[mailto:a@b.com]]\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Equal(["https://example.com/a", "mailto:a@b.com"], task.Links.Select(static l => l.Value!).ToArray());
        Assert.Equal("See the page and", task.Title.Replace("mailto:a@b.com", string.Empty, StringComparison.Ordinal).Trim().Replace("  ", " ", StringComparison.Ordinal).Replace("the page", "the page", StringComparison.Ordinal));
        Assert.Contains(result.Notes, static n => n.Feature == "link" && n.Fidelity == TodoImportFidelity.Approximated);
        Assert.Contains(result.Notes, static n => n.Feature == "link" && n.Fidelity == TodoImportFidelity.Exact);
    }

    [Fact]
    public void AFileLinkBecomesALinkBetweenSheets()
    {
        TodoTask task = One("* TODO See [[file:other.org::*Plans][the plans]]\n");
        TodoMarker link = task.Markers.Single(static m => m.Type == TodoMarkerType.SheetLink);
        Assert.Equal("other#Plans|the plans", link.Value);
    }

    [Fact]
    public void AnUnknownLinkKindIsKeptInAProperty()
    {
        TodoImportResult result = Run("* TODO See [[shell:ls][run it]]\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Equal("See run it", task.Title);
        Assert.Equal("[[shell:ls][run it]]", task.Properties.Single(static p => p.Name == "org.link").Value);
    }

    [Fact]
    public void AStatisticsCookieIsRemovedAndNotedAsLost()
    {
        TodoImportResult result = Run("* TODO Report [1/3]\n  - [ ] a\n  - [X] b [50%]\n* TODO Other [33%]\n");
        TodoDocument doc = TodoParser.Parse(result.Text);
        Assert.Equal("Report", doc.Tasks[0].Title);
        Assert.Equal("b", doc.Tasks[0].Children[1].Title);
        Assert.Equal("Other", doc.Tasks[1].Title);
        Assert.Equal(3, result.Notes.Count(static n => n.Feature == "progress-cookie" && n.Fidelity == TodoImportFidelity.Lost));
    }

    [Fact]
    public void CheckboxListsBecomeNestedSubtasks()
    {
        TodoDocument doc = Read("* TODO a\n  - [ ] one\n  - [X] two\n    - [-] two a\n      - [ ] deep\n  - [ ] three\n");
        TodoTask a = doc.Tasks.Single();
        Assert.Equal(["one", "two", "three"], a.Children.Select(static c => c.Title).ToArray());
        Assert.Equal('x', a.Children[1].Char);
        Assert.Equal('-', a.Children[1].Children[0].Char);
        Assert.Equal("deep", a.Children[1].Children[0].Children.Single().Title);
    }

    [Fact]
    public void ACheckboxListUnderAHeadingWithoutAKeywordBecomesTasksOfTheSection()
    {
        TodoDocument doc = Read("* Shopping\n- [ ] milk\n+ [X] eggs\n1. [ ] bread\n");
        Assert.Equal(3, doc.Tasks.Count);
        Assert.All(doc.Tasks, static t => Assert.Equal("Shopping", t.Section!.Name));
    }

    [Fact]
    public void ListItemsWithoutACheckboxAndContinuationLinesStayText()
    {
        TodoTask task = Read("* TODO a\n  - plain item\n  - [ ] box\n    continued\n").Tasks.Single();
        Assert.Equal(["- plain item"], task.Description.Select(static d => d.Text).ToArray());
        Assert.Equal(["continued"], task.Children.Single().Description.Select(static d => d.Text).ToArray());
    }

    [Fact]
    public void BodyTextBecomesDescriptionAndBlankLinesAreDroppedWithANote()
    {
        TodoImportResult result = Run("* TODO a\n  First paragraph.\n\n  Second paragraph.\n* TODO b\n");
        TodoDocument doc = TodoParser.Parse(result.Text);
        Assert.Equal(["First paragraph.", "Second paragraph."], doc.Tasks[0].Description.Select(static d => d.Text).ToArray());
        Assert.Equal(2, doc.Tasks.Count);
        Assert.Contains(result.Notes, static n => n.Feature == "body-blank-lines");
    }

    [Fact]
    public void BodyLinesThatLookLikeStructureAreQuoted()
    {
        TodoTask task = Read("* TODO a\n  > quote\n  [ ] box\n  key:: value\n").Tasks.Single();
        Assert.Empty(task.Notes);
        Assert.Empty(task.Children);
        Assert.Empty(task.Properties);
        Assert.Equal(3, task.Description.Count);
    }

    [Fact]
    public void CommentsAreLostBlocksAndTablesAreKept()
    {
        TodoImportResult result = Run("* TODO a\n# comment\n#+BEGIN_QUOTE\nwise words\n#+END_QUOTE\n| a | b |\n");
        TodoTask task = TodoParser.Parse(result.Text).Tasks.Single();
        Assert.Equal(["#+BEGIN_QUOTE", "wise words", "#+END_QUOTE", "| a | b |"], task.Description.Select(static d => d.Text).ToArray());
        Assert.Contains(result.Notes, static n => n.Feature == "comment" && n.Fidelity == TodoImportFidelity.Lost);
        Assert.Contains(result.Notes, static n => n.Feature == "block");
        Assert.Contains(result.Notes, static n => n.Feature == "table");
    }

    [Fact]
    public void ACodeBlockHidesHeadlinesInsideIt()
    {
        TodoDocument doc = Read("* TODO a\n#+BEGIN_SRC sh\n* TODO fake\n#+END_SRC\n");
        Assert.Single(doc.AllTasks());
    }

    [Fact]
    public void FileKeywordsStayAsTextAtTheTop()
    {
        TodoImportResult result = Run("#+TITLE: Plans\n#+STARTUP: overview\n* TODO a\n");
        Assert.Equal(["#+TITLE: Plans", "#+STARTUP: overview"], result.Lines.Take(2).ToArray());
        Assert.Equal(2, result.Notes.Count(static n => n.Feature == "file-keyword" && n.Fidelity == TodoImportFidelity.KeptAsText));
        Assert.Single(TodoParser.Parse(result.Text).AllTasks());
    }

    [Fact]
    public void ALogbookBecomesNotesAndClockLinesBecomeProperties()
    {
        TodoImportResult result = Run("* TODO a\n  :LOGBOOK:\n  CLOCK: [2027-01-12 Tue 09:00]--[2027-01-12 Tue 10:30] =>  1:30\n  CLOCK: [2027-01-13 Wed 09:00]\n  - State \"DONE\"       from \"TODO\"       [2027-01-12 Tue 10:30]\n  - Note taken on [2027-01-11 Mon 08:00] \\\\\n    Waiting for the figures\n  :END:\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Equal(2, task.Properties.Count(static p => p.Name == "org.clock"));
        Assert.Equal(2, task.Notes.Count);
        Assert.Equal("2027-01-12", task.Notes[0].Date);
        Assert.Equal("logbook", task.Notes[0].Who);
        Assert.Equal("2027-01-11", task.Notes[1].Date);
        Assert.Equal("08:00 Waiting for the figures", task.Notes[1].Body);
        Assert.Equal(2, result.Notes.Count(static n => n.Feature == "time-tracking" && n.Fidelity == TodoImportFidelity.KeptAsText));
    }

    [Fact]
    public void WordsThatTodomarkWouldReadAsMarkersAreQuoted()
    {
        TodoImportResult result = Run("* TODO Ask @bob about !! and #tag and ~2h\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Empty(task.Markers);
        Assert.Equal(4, result.Notes.Count(static n => n.Feature == "marker-collision"));
    }

    [Fact]
    public void ADatedHeadlineWithoutAKeywordBecomesAnOpenTask()
    {
        TodoImportResult result = Run("* Dentist\n  SCHEDULED: <2027-01-05 Tue 14:30>\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Equal(' ', task.Char);
        Assert.Null(task.Due);
        Assert.Equal("2027-01-05", TodoPlanning.Tag(task, "scheduled"));
        Assert.Equal("14:30", TodoPlanning.Tag(task, "at"));
        Assert.Contains(result.Notes, static n => n.Feature == "status-open" && n.Fidelity == TodoImportFidelity.Approximated);
    }

    [Fact]
    public void ATimestampInTheTitleStaysTextAndIsNoted()
    {
        TodoImportResult result = Run("* TODO Meet <2027-01-05 Tue>\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Null(task.Due);
        Assert.Equal("Meet <2027-01-05 Tue>", task.Title);
        Assert.Contains(result.Notes, static n => n.Feature == "timestamp-in-text");
    }

    [Fact]
    public void InlineMarkupIsNotedAsKeptText()
    {
        TodoImportResult result = Run("* TODO Fix the *urgent* thing\n");
        Assert.Contains(result.Notes, static n => n.Feature == "inline-markup" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void AHeadingDeeperThanSixLevelsIsClamped()
    {
        TodoImportResult result = Run("*******  Deep\n");
        Assert.Equal("###### Deep", result.Lines.Single());
    }

    [Fact]
    public void EveryTaskLineReadsBackWithTheMeaningIntended()
    {
        TodoImportResult result = Run("* TODO [#A] Task one :a:b:\n  DEADLINE: <2027-01-15 Fri +1w>\n  SCHEDULED: <2027-01-10 Sun>\n  :PROPERTIES:\n  :EFFORT: 2h\n  :END:\n");
        TodoTask task = TodoParser.Parse(result.Text).AllTasks().Single();
        Assert.Equal("Task one", task.Title);
        Assert.Equal(3, task.Priority);
        Assert.Equal("2027-01-15", task.Due);
        Assert.Equal(120, task.Estimate);
        Assert.Equal(["a", "b"], TagNames(task).Where(static n => n is "a" or "b").ToArray());
        Assert.Equal("week", TodoPlanning.Tag(task, "every"));
        Assert.Equal("2027-01-10", TodoPlanning.Tag(task, "scheduled"));
    }

    [Fact]
    public void ExactNotesAppearOncePerFeature()
    {
        TodoImportResult result = Run("* TODO a\n* TODO b\n* DONE c\n* DONE d\n");
        Assert.Single(result.Notes, static n => n.Feature == "status-open");
        Assert.Single(result.Notes, static n => n.Feature == "status-done");
    }
}
