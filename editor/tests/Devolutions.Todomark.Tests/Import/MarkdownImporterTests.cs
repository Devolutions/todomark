namespace Devolutions.Todomark.Tests.Import;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Devolutions.Todomark.Import;

internal static class MarkdownLogseqSampleFiles
{
    public static readonly DateTime Now = new(2026, 12, 13, 9, 0, 0);

    public static string Tsv(IReadOnlyList<TodoImportNote> notes)
    {
        static string Cell(string s) => s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        StringBuilder sb = new();
        sb.Append("SourceLine\tFeature\tFidelity\tSource\tResult\tWhy\n");
        foreach (TodoImportNote n in notes)
        {
            sb.Append(n.SourceLine).Append('\t').Append(Cell(n.Feature)).Append('\t').Append(n.Fidelity).Append('\t').Append(Cell(n.Source)).Append('\t').Append(Cell(n.Result)).Append('\t').Append(Cell(n.Why)).Append('\n');
        }

        return sb.ToString();
    }

    // Writes the two outputs next to the sample when they are missing or TODOMARK_UPDATE_SAMPLES is set; otherwise they must match.
    public static TodoImportResult Check(ITodoImporter importer, string folder)
    {
        string dir = FindDir(folder);
        string sample = File.ReadAllText(Path.Combine(dir, "sample.md"));
        TodoImportResult result = importer.Import(sample, Now);
        Sync(Path.Combine(dir, "sample.todomark"), result.Text);
        Sync(Path.Combine(dir, "sample.notes.tsv"), Tsv(result.Notes));
        return result;
    }

    private static void Sync(string path, string content)
    {
        if (!File.Exists(path) || Environment.GetEnvironmentVariable("TODOMARK_UPDATE_SAMPLES") == "1")
        {
            File.WriteAllText(path, content, new UTF8Encoding(false));
            return;
        }

        Assert.Equal(File.ReadAllText(path).Replace("\r\n", "\n"), content);
    }

    private static string FindDir(string folder)
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "tests", "import", folder);
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("tests/import/" + folder);
    }
}

public class MarkdownImporterTests
{
    private static readonly MarkdownImporter Importer = new();

    private static TodoImportResult Run(params string[] lines) => Importer.Import(string.Join("\n", lines) + "\n", MarkdownLogseqSampleFiles.Now);

    private static TodoDocument Doc(TodoImportResult result) => TodoParser.Parse(result.Text);

    private static TodoTask One(params string[] lines) => Doc(Run(lines)).Tasks.Single();

    [Fact]
    public void IdentifiesItself()
    {
        Assert.Equal("markdown", Importer.Id);
        Assert.Contains(".md", Importer.Extensions);
        Assert.True(Importer.LooksLike("# Plan\n- [ ] a\n"));
        Assert.False(Importer.LooksLike("- TODO a\n"));
    }

    [Fact]
    public void ReadsGithubTaskListsWithAnyBullet()
    {
        TodoImportResult result = Run("- [ ] first", "* [x] second", "1. [ ] third", "2) [X] fourth");
        Assert.Equal(["[ ] first", "[x] second", "[ ] third", "[X] fourth"], result.Lines);
        Assert.Equal(4, Doc(result).Tasks.Count);
        Assert.Equal(['x', 'X'], Doc(result).Tasks.Where(static t => t.IsClosed).Select(static t => t.Char));
    }

    [Fact]
    public void NestsByIndentAndDropsBlankLinesInsideAList()
    {
        TodoImportResult result = Run("- [ ] parent", "  - [x] child", "", "  - [ ] second child", "    - [ ] grandchild", "- [ ] next");
        TodoDocument doc = Doc(result);
        Assert.Equal(["[ ] parent", "    [x] child", "    [ ] second child", "        [ ] grandchild", "[ ] next"], result.Lines);
        Assert.Equal(2, doc.Tasks.Count);
        Assert.Equal(2, doc.Tasks[0].Children.Count);
        Assert.Equal("grandchild", doc.Tasks[0].Children[1].Children.Single().Title);
        Assert.Contains(result.Notes, static n => n.Feature == "nesting" && n.Fidelity == TodoImportFidelity.Approximated);
    }

    [Fact]
    public void KeepsHeadingsAndProseAndGroupsBulletsAsTitles()
    {
        TodoImportResult result = Run("# Plan", "", "Some prose.", "", "## Next", "- Shopping", "    - [ ] milk", "    - [ ] eggs", "- a plain bullet");
        Assert.Equal(["# Plan", "", "Some prose.", "", "## Next", "Shopping", "[ ] milk", "[ ] eggs", "- a plain bullet"], result.Lines);
        TodoDocument doc = Doc(result);
        Assert.Equal(["Plan", "Next"], doc.Sections.Select(static s => s.Name));
        Assert.Equal("Shopping", doc.Tasks[0].TitleGroup?.Name);
        Assert.Equal("Next", doc.Tasks[0].Section?.Name);
        Assert.Contains(result.Notes, static n => n.Feature == "non-task-bullet" && n.Fidelity == TodoImportFidelity.KeptAsText);
        Assert.Contains(result.Notes, static n => n.Feature == "non-task-bullet" && n.Fidelity == TodoImportFidelity.Approximated);
    }

    [Fact]
    public void SubBulletsAndQuotesUnderATaskBecomeItsDescriptionAndNotes()
    {
        TodoTask task = One("- [ ] parent", "  - just a thought", "  > a quoted note", "  owner:: ana");
        Assert.Equal("- just a thought", task.Description.Single().Text);
        Assert.Equal("a quoted note", task.Notes.Single().Body);
        Assert.Equal(new TodoProperty(3, "owner", "ana"), task.Properties.Single());
    }

    [Fact]
    public void MapsEveryObsidianTasksEmojiField()
    {
        TodoTask task = One("- [ ] Ship it 📅 2027-01-15 🛫 2027-01-10 ⏳ 2027-01-12 ➕ 2027-01-02 ⏫ 🔁 every week on Monday ^ship1");
        Assert.Equal("Ship it", task.Title);
        Assert.Equal("2027-01-15", task.Due);
        Assert.Equal("2027-01-10", task.Start);
        Assert.Equal(2, task.Priority);
        Assert.Equal("ship1", task.Id);
        Assert.Equal("2027-01-12", task.Tags.Single(static t => t.Name == "scheduled").Value);
        Assert.Equal("monday", task.Tags.Single(static t => t.Name == "every").Value);
        Assert.Equal("2027-01-02", task.Tags.Single(static t => t.Name == "created").Value);
    }

    [Theory]
    [InlineData("🔺", "!!!", 3)]
    [InlineData("⏫", "!!", 2)]
    public void PriorityEmojiBecomeBangs(string emoji, string bangs, int level)
    {
        TodoImportResult result = Run("- [ ] Task " + emoji + " 📅 2027-01-15");
        Assert.Equal("[ ] Task " + bangs + " -> 2027-01-15", result.Lines.Single());
        Assert.Equal(level, Doc(result).Tasks.Single().Priority);
    }

    [Fact]
    public void AMediumPriorityThatEndsTheLineUsesTheLongForm()
    {
        TodoImportResult result = Run("- [ ] Task 🔼");
        Assert.Equal("[ ] Task @priority=1", result.Lines.Single());
        Assert.Equal(1, Doc(result).Tasks.Single().Priority);
    }

    [Theory]
    [InlineData("🔽", "low")]
    [InlineData("⏬", "lowest")]
    public void LowPrioritiesAreKeptAsADottedTag(string emoji, string name)
    {
        TodoImportResult result = Run("- [ ] Task " + emoji);
        TodoTask task = Doc(result).Tasks.Single();
        Assert.Equal(0, task.Priority);
        Assert.Equal(name, task.Tags.Single(static t => t.Name == "obsidian.priority").Value);
        Assert.Contains(result.Notes, static n => n.Feature == "priority-levels" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Theory]
    [InlineData(' ', ' ', "status-todo")]
    [InlineData('x', 'x', "status-done")]
    [InlineData('/', '-', "status-custom")]
    [InlineData('-', '~', "status-cancelled")]
    [InlineData('>', '>', "status-custom")]
    [InlineData('?', '?', "status-custom")]
    [InlineData('*', '*', "status-custom")]
    public void MapsStatusCharacters(char source, char expected, string feature)
    {
        TodoImportResult result = Run("- [" + source + "] Task");
        TodoTask task = Doc(result).Tasks.Single();
        Assert.Equal(expected, task.Char);
        Assert.Contains(result.Notes, n => n.Feature == feature);
    }

    [Theory]
    [InlineData('!')]
    [InlineData('b')]
    [InlineData('7')]
    public void StatusesWithAnotherMeaningStayOpenAndKeepTheCharacterInATag(char source)
    {
        TodoImportResult result = Run("- [" + source + "] Task");
        TodoTask task = Doc(result).Tasks.Single();
        Assert.Equal(' ', task.Char);
        Assert.Equal(source.ToString(), task.Tags.Single(static t => t.Name == "obsidian.status").Value);
        Assert.Contains(result.Notes, static n => n.Feature == "status-custom" && n.Fidelity == TodoImportFidelity.Approximated);
    }

    [Fact]
    public void CompletionAndCancellationDatesBecomeDone()
    {
        TodoTask done = One("- [x] a ✅ 2027-01-11");
        Assert.Equal("2027-01-11", done.Tags.Single(static t => t.Name == "done").Value);
        TodoTask cancelled = One("- [-] b ❌ 2027-01-08");
        Assert.Equal('~', cancelled.Char);
        Assert.True(cancelled.IsClosed);
        Assert.Equal("2027-01-08", cancelled.Tags.Single(static t => t.Name == "done").Value);
    }

    [Theory]
    [InlineData("every day", "day")]
    [InlineData("every 3 days", "3days")]
    [InlineData("every week", "week")]
    [InlineData("every 2 weeks", "2weeks")]
    [InlineData("every month", "month")]
    [InlineData("every year", "year")]
    [InlineData("every weekday", "weekday")]
    [InlineData("every week on Monday", "monday")]
    [InlineData("every Monday, Thursday", "monday,thursday")]
    [InlineData("every week when done", "after:1week")]
    [InlineData("every 2 weeks when done", "after:2weeks")]
    public void RecurrenceThatTodomarkCanSayIsExact(string rule, string expected)
    {
        TodoImportResult result = Run("- [ ] Task 🔁 " + rule + " 📅 2027-01-18");
        TodoTask task = Doc(result).Tasks.Single();
        Assert.Equal(expected, task.Tags.Single(static t => t.Name == "every").Value);
        Assert.NotNull(TodoPlanning.ParseRule(expected));
        Assert.Equal("2027-01-18", task.Due);
        Assert.DoesNotContain(result.Notes, static n => n.Feature == "recurrence" && n.Fidelity != TodoImportFidelity.Exact);
    }

    [Theory]
    [InlineData("every 2 weeks on Monday", "2weeks")]
    [InlineData("every month on the 15th", "month")]
    public void RecurrenceThatLosesDetailKeepsTheTextToo(string rule, string expected)
    {
        TodoImportResult result = Run("- [ ] Task 🔁 " + rule);
        TodoTask task = Doc(result).Tasks.Single();
        Assert.Equal(expected, task.Tags.Single(static t => t.Name == "every").Value);
        Assert.Equal(rule, task.Tags.Single(static t => t.Name == "obsidian.recurrence").Value);
        Assert.Contains(result.Notes, static n => n.Feature == "recurrence" && n.Fidelity == TodoImportFidelity.Approximated);
    }

    [Fact]
    public void ARuleTodomarkCannotSayIsOnlyKeptAsText()
    {
        TodoImportResult result = Run("- [ ] Task 🔁 every other full moon");
        TodoTask task = Doc(result).Tasks.Single();
        Assert.DoesNotContain(task.Tags, static t => t.Name == "every");
        Assert.Equal("every other full moon", task.Tags.Single(static t => t.Name == "obsidian.recurrence").Value);
        Assert.Contains(result.Notes, static n => n.Feature == "recurrence" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void IdsAndDependenciesBecomeCaretAndAfter()
    {
        TodoDocument doc = Doc(Run("- [ ] First 🆔 rev1", "- [ ] Second ⛔ rev1,other2"));
        Assert.Equal("rev1", doc.Tasks[0].Id);
        Assert.Equal(["rev1", "other2"], doc.Tasks[1].After);
    }

    [Fact]
    public void IdsThatAreNotValidTodomarkIdsAreKeptAsTags()
    {
        TodoTask task = One("- [ ] Task 🆔 abcdefghijklmnopqrstuvwxyz0123456 ⛔ x");
        Assert.Null(task.Id);
        Assert.Equal("abcdefghijklmnopqrstuvwxyz0123456", task.Tags.Single(static t => t.Name == "obsidian.id").Value);
        Assert.Equal("x", task.Tags.Single(static t => t.Name == "obsidian.dependson").Value);
    }

    [Fact]
    public void ReadsDataviewInlineFields()
    {
        TodoTask task = One("- [ ] Task [due:: 2027-01-15T10:30] [start:: 2027-01-10] (priority:: high) [repeat:: every day] [project:: Alpha Beta] [created:: 2027-01-01]");
        Assert.Equal("Task", task.Title);
        Assert.Equal("2027-01-15", task.Due);
        Assert.Equal("2027-01-10", task.Start);
        Assert.Equal(2, task.Priority);
        Assert.Equal("day", task.Tags.Single(static t => t.Name == "every").Value);
        Assert.Equal("10:30", task.Tags.Single(static t => t.Name == "at").Value);
        Assert.Equal("2027-01-01", task.Tags.Single(static t => t.Name == "created").Value);
        Assert.Equal("Alpha Beta", task.Properties.Single(static p => p.Name == "project").Value);
    }

    [Fact]
    public void ADataviewDateThatIsNotADateBecomesAProperty()
    {
        TodoTask task = One("- [ ] Task [due:: next friday]");
        Assert.Null(task.Due);
        Assert.Equal("next friday", task.Properties.Single(static p => p.Name == "due").Value);
    }

    [Fact]
    public void HashtagsBecomeTagsNotPeople()
    {
        TodoImportResult result = Run("- [ ] Call #marc about #budget and #a/b and #due and #2027 and #end-");
        TodoTask task = Doc(result).Tasks.Single();
        Assert.Empty(task.People);
        Assert.Equal(["marc", "budget", "a/b", "due", "end"], task.NonTwinTags.Select(static t => t.Name));
        Assert.Contains("#2027", task.Title);
        Assert.Contains(result.Notes, static n => n.Feature == "tag" && n.Fidelity == TodoImportFidelity.Exact);
        Assert.DoesNotContain(result.Notes, static n => n.Feature == "tag" && n.Fidelity == TodoImportFidelity.Approximated && n.Result == "@a/b");
        Assert.DoesNotContain(result.Notes, static n => n.Result == "@md.due");
    }

    [Fact]
    public void CodeSpansAndLinksAreNotSearchedForTagsOrMetadata()
    {
        TodoTask task = One("- [ ] Use `#not-a-tag 📅 2027-01-01` see https://x.test/a#frag and [[Page#Head]]");
        Assert.Null(task.Due);
        Assert.Empty(task.Tags);
        Assert.Empty(task.People);
        Assert.Equal("https://x.test/a#frag", task.Links.Single().Value);
        Assert.Equal("Page#Head", task.Markers.Single(static m => m.Type == TodoMarkerType.SheetLink).Value);
    }

    [Fact]
    public void AtWordsStayTagsAndAreNotedAsContexts()
    {
        TodoImportResult result = Run("- [ ] Fix the gate @home");
        Assert.Equal("home", Doc(result).Tasks.Single().Tags.Single().Name);
        Assert.Contains(result.Notes, static n => n.Feature == "context");
    }

    [Fact]
    public void MarkdownLinksBecomeAddressesOrSheetLinks()
    {
        TodoImportResult result = Run("- [ ] Read [the spec](https://x.test/spec) and [notes](./notes/q1.md#Plan%20A) and [pic](a.png) and <https://y.test> and [h](#top)");
        TodoTask task = Doc(result).Tasks.Single();
        Assert.Equal(["https://x.test/spec", "https://y.test"], task.Links.Select(static l => l.Value));
        Assert.Contains("[[./notes/q1#Plan A|notes]]", result.Lines.Single());
        Assert.Contains("[pic](a.png)", result.Lines.Single());
        Assert.Contains("[h](#top)", result.Lines.Single());
        Assert.Contains(result.Notes, static n => n.Feature == "link" && n.Fidelity == TodoImportFidelity.Approximated);
        Assert.Contains(result.Notes, static n => n.Feature == "link" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void WikiLinksAreSheetLinksAndEmbedsStayText()
    {
        TodoImportResult result = Run("- [ ] See [[Notes#Plan|the plan]] and [[#^abc12]] and ![[diagram.png]]");
        TodoTask task = Doc(result).Tasks.Single();
        Assert.Equal(2, task.Markers.Count(static m => m.Type == TodoMarkerType.SheetLink));
        Assert.Contains("![[diagram.png]]", result.Lines.Single());
        Assert.Contains(result.Notes, static n => n.Feature == "embed" && n.Fidelity == TodoImportFidelity.KeptAsText);
        Assert.Contains(result.Notes, static n => n.Feature == "page-link" && n.Fidelity == TodoImportFidelity.Exact);
    }

    [Fact]
    public void CodeBlocksAreNeverTasksAndHeadingLookalikesAreIndented()
    {
        TodoImportResult result = Run("```md", "- [ ] example", "# comment", "```", "- [ ] real");
        TodoDocument doc = Doc(result);
        Assert.Equal(["real"], doc.Tasks.Select(static t => t.Title));
        Assert.Empty(doc.Sections);
        Assert.Contains(result.Notes, static n => n.Feature == "code-block" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void TablesAndPageFieldsStayText()
    {
        TodoImportResult result = Run("| a | b |", "|---|---|", "| 1 | 2 |", "", "reviewed:: 2027-01-09", "", "- [ ] t");
        Assert.Equal(["| a | b |", "|---|---|", "| 1 | 2 |", "", "reviewed:: 2027-01-09", "", "[ ] t"], result.Lines);
        Assert.Equal(1, result.Notes.Count(static n => n.Feature == "table"));
        Assert.Contains(result.Notes, static n => n.Feature == "property" && n.Fidelity == TodoImportFidelity.KeptAsText);
        Assert.Single(Doc(result).Tasks);
    }

    [Fact]
    public void FrontMatterThatIsAValidHeaderIsKeptAsIs()
    {
        TodoImportResult result = Run("---", "title: Plan", "created: 2027-01-02", "---", "- [ ] a");
        TodoDocument doc = Doc(result);
        Assert.Equal(["---", "title: Plan", "created: 2027-01-02", "---", "[ ] a"], result.Lines);
        Assert.Equal(4, doc.Header.End);
        Assert.Single(doc.Tasks);
        Assert.Contains(result.Notes, static n => n.Feature == "front-matter" && n.Fidelity == TodoImportFidelity.KeptAsText);
    }

    [Fact]
    public void FrontMatterThatIsNotAHeaderIsFlattenedIntoDottedKeys()
    {
        TodoImportResult result = Run("---", "Title: Plan", "tags: [a, b]", "aliases:", "  - Q1", "  - Q one", "status: draft", "---", "- [ ] a");
        TodoDocument doc = Doc(result);
        Assert.Equal(["---", "md.title: Plan", "md.tags: a, b", "md.aliases: Q1, Q one", "md.status: draft", "---", "[ ] a"], result.Lines);
        Assert.Equal(6, doc.Header.End);
        Assert.Single(doc.Tasks);
        Assert.Contains(result.Notes, static n => n.Feature == "front-matter" && n.Fidelity == TodoImportFidelity.Approximated);
    }

    [Fact]
    public void ADashLineThatOpensNoFrontMatterIsJustText()
    {
        TodoImportResult result = Run("---", "Just a rule", "---", "- [ ] a");
        Assert.Equal(["---", "Just a rule", "---", "[ ] a"], result.Lines);
        Assert.Equal(0, Doc(result).Header.End);
    }

    [Fact]
    public void ExactNotesComeOncePerFeatureAndOthersEveryTime()
    {
        TodoImportResult result = Run("- [ ] a 📅 2027-01-01", "- [ ] b 📅 2027-01-02", "- [ ] c ⏳ 2027-01-03", "- [ ] d ⏳ 2027-01-04");
        Assert.Equal(1, result.Notes.Count(static n => n.Feature == "due"));
        Assert.Equal(1, result.Notes.Count(static n => n.Feature == "scheduled" && n.Fidelity == TodoImportFidelity.Exact));
        Assert.All(result.Notes, static n => Assert.False(string.IsNullOrWhiteSpace(n.Why)));
        Assert.Equal(result.Notes.OrderBy(static n => n.SourceLine).Select(static n => n.SourceLine), result.Notes.Select(static n => n.SourceLine));
    }

    [Fact]
    public void ScheduledIsReportedAsExactBecauseItIsTheScheduledTag()
    {
        TodoImportResult result = Run("- [ ] a ⏳ 2027-01-12");
        TodoImportNote note = Assert.Single(result.Notes, static n => n.Feature == "scheduled");
        Assert.Equal(TodoImportFidelity.Exact, note.Fidelity);
        Assert.Equal("@scheduled=2027-01-12", note.Result);
        Assert.Equal(1, note.SourceLine);
    }

    [Fact]
    public void OnCompletionIsKeptAsADottedTagAndCreatedIsTheCreatedTag()
    {
        TodoImportResult result = Run("- [ ] a 🏁 delete ➕ 2027-01-02");
        TodoTask task = Doc(result).Tasks.Single();
        Assert.Equal("delete", task.Tags.Single(static t => t.Name == "obsidian.oncompletion").Value);
        Assert.Equal("2027-01-02", task.Tags.Single(static t => t.Name == "created").Value);
        Assert.Contains(result.Notes, static n => n.Feature == "on-completion" && n.Fidelity == TodoImportFidelity.KeptAsText);
        Assert.Contains(result.Notes, static n => n.Feature == "created-date" && n.Fidelity == TodoImportFidelity.Exact);
    }

    [Fact]
    public void HandlesWindowsLineEndingsAndAnEmptyFile()
    {
        TodoImportResult crlf = Importer.Import("- [ ] a\r\n- [x] b\r\n", MarkdownLogseqSampleFiles.Now);
        Assert.Equal(["[ ] a", "[x] b"], crlf.Lines);
        TodoImportResult empty = Importer.Import(string.Empty, MarkdownLogseqSampleFiles.Now);
        Assert.Empty(empty.Lines);
        Assert.Empty(empty.Notes);
    }

    [Fact]
    public void AnEmptyTaskKeepsItsBox()
    {
        TodoImportResult result = Run("- [ ]", "- [x] ✅ 2027-01-01");
        Assert.Equal(["[ ]", "[x] @done=2027-01-01"], result.Lines);
        Assert.Equal(2, Doc(result).Tasks.Count);
    }

    [Fact]
    public void ImportsTheSampleAndWritesItsOutputs()
    {
        TodoImportResult result = MarkdownLogseqSampleFiles.Check(Importer, "markdown");
        TodoDocument doc = Doc(result);
        Assert.Equal(0, doc.Header.Start);
        Assert.Equal(["Q1 planning", "This week", "Ideas"], doc.Sections.Select(static s => s.Name));

        List<TodoTask> all = doc.AllTasks().ToList();
        Assert.Equal(15, all.Count);
        Assert.DoesNotContain(all, static t => t.Title.Contains("this is an example", StringComparison.Ordinal));

        TodoTask report = all.Single(static t => t.Id == "q1rep");
        Assert.Equal('-', report.Char);
        Assert.Equal(2, report.Children.Count);
        Assert.Equal("- Ask Ana about the `@Inject` example", report.Description.Single().Text);
        Assert.Equal("2027-01-14", report.Children.Single(static c => c.Title == "Write the summary").Due);

        TodoTask sign = all.Single(static t => t.Title == "Sign the contract");
        Assert.Equal(["rev1"], sign.After);
        Assert.Equal(3, sign.Priority);
        Assert.Equal("2027-01-20", sign.Due);

        TodoTask water = all.Single(static t => t.Title == "Water the plants");
        Assert.Equal("monday", water.Tags.Single(static t => t.Name == "every").Value);
        Assert.Contains(all, static t => t.Title == "Book the offsite venue" && t.Char == '~');
        Assert.Contains(all, static t => t.Title.StartsWith("Fix the login bug", StringComparison.Ordinal) && t.Char == ' ');
        Assert.Contains("Reading list", doc.Tasks.Select(static t => t.TitleGroup?.Name));
    }
}
