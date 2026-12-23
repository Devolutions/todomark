namespace Devolutions.Todomark.Tests;

using System.Linq;
using Xunit;

public sealed class TodoLabelsTests
{
    [Theory]
    [InlineData("{Forum} Reply to Bob", new[] { "Forum" })]
    [InlineData("{Inherited} {Asset} Asset from the parent", new[] { "Inherited", "Asset" })]
    [InlineData("{2022.2}{Connection} Hosts list", new[] { "2022.2", "Connection" })]
    [InlineData("{Release notes} Write them", new[] { "Release notes" })]
    [InlineData("Call {Bob} later", new string[0])]
    [InlineData("{} empty", new string[0])]
    [InlineData("{ spaced} no", new string[0])]
    [InlineData("Paste many lines {Rd}", new[] { "Rd" })]
    [InlineData("Paste many lines {Rd}  ", new[] { "Rd" })]
    [InlineData("{Ops} Paste {Rd}{Release notes} {Hub}", new[] { "Ops", "Rd", "Release notes", "Hub" })]
    [InlineData("Paste {Rd} -> 2027-02-01 @effort=easy #bob", new[] { "Rd" })]
    [InlineData("Paste {Rd} @work {Hub}", new[] { "Rd", "Hub" })]
    [InlineData("Paste {Rd} (PR 12)", new string[0])]
    [InlineData("Paste {Rd} [[work]]", new string[0])]
    [InlineData("Paste {Rd} https://example.com", new string[0])]
    [InlineData("Set ${name}", new string[0])]
    [InlineData("Set ${name}{other}", new string[0])]
    [InlineData("Write `{Rd}`", new string[0])]
    [InlineData("Write `a {Rd}` {Hub}", new[] { "Hub" })]
    [InlineData("Return { x }", new string[0])]
    [InlineData("{Rd}", new[] { "Rd" })]
    [InlineData("}", new string[0])]
    public void BadgesStartOrEndTheText(string text, string[] names)
    {
        Assert.Equal(names, TodoLabels.Badges(text).Select(static b => b.Name));
    }

    // The words of a row or a card, with the badges drawn apart.
    [Theory]
    [InlineData("{Inherited} {Asset} Asset from the parent", "Asset from the parent", "Inherited,Asset")]
    [InlineData("Paste many lines {Rd}", "Paste many lines", "Rd")]
    [InlineData("{Ops} Paste {Rd} @work -> 2027-02-01", "Paste", "Ops,Rd")]
    [InlineData("Write `{Rd}`", "Write {Rd}", "")]
    [InlineData("Write `a {Rd}` {Hub}", "Write a {Rd}", "Hub")]
    [InlineData("{Only} @work", "{Only}", "")]
    [InlineData("Plain", "Plain", "")]
    [InlineData("Paste {Rd} @work {Hub}", "Paste", "Rd,Hub")]
    [InlineData("Paste {Release  notes}", "Paste", "Release  notes")]
    [InlineData("`{Rd}` as code", "{Rd} as code", "")]
    public void ATitleGivesItsWordsAndBadges(string text, string words, string badges)
    {
        TodoTask task = TodoParser.Parse("[ ] " + text).Tasks[0];
        foreach (TodoBadgedTitle title in new[] { TodoLabels.Badged(task), TaskRowText.Badged(task) })
        {
            Assert.Equal(words, title.Words);
            Assert.Equal(badges, string.Join(",", title.Badges));
        }

        TodoPaletteItem item = TodoPaletteItem.ForTask(task, string.Empty);
        Assert.Equal(words, item.Title[item.WordsStart..]);
        Assert.Equal(badges, string.Join(",", item.Badges));
    }

    // Converting a badge at the end, and adding one in front of a line that ends with one.
    [Theory]
    [InlineData("[ ] Paste {Rd} @work", TodoLabelKind.Badge, TodoLabelKind.Tag, "[ ] Paste @work @rd")]
    [InlineData("[ ] Paste {Rd}", TodoLabelKind.Badge, TodoLabelKind.Category, "[ ] Paste @@rd")]
    [InlineData("[ ] Paste {Rd} @work", TodoLabelKind.Tag, TodoLabelKind.Badge, "[ ] {work} Paste {Rd}")]
    [InlineData("[ ] Call {A}{B}", TodoLabelKind.Badge, TodoLabelKind.Tag, "[ ] Call @a @b")]
    [InlineData("[ ] {A}{B} Call", TodoLabelKind.Badge, TodoLabelKind.Tag, "[ ] Call @a @b")]
    [InlineData("[ ] Paste {Rd} @rd", TodoLabelKind.Tag, TodoLabelKind.Badge, "[ ] Paste {Rd}")]
    public void ABadgeAtTheEndConverts(string line, TodoLabelKind from, TodoLabelKind to, string expected)
    {
        Assert.Equal(expected, TodoLabels.ConvertKind(line, from, to));
    }

    [Fact]
    public void LabelsOfALineInOrder()
    {
        string line = "  [ ] {Ops} renew certs @work @area=infra @@it";
        Assert.Equal(
            new[] { "{Ops}", "@work", "@@it" },
            TodoLabels.On(line).Select(static l => TodoLabels.Display(l.Kind, l.Name)));
        Assert.Equal("{Ops}", line[TodoLabels.On(line)[0].Start..TodoLabels.On(line)[0].End]);
    }

    [Fact]
    public void NotATaskHasNoLabels()
    {
        Assert.Empty(TodoLabels.On("{Note} not a task"));
    }

    [Theory]
    [InlineData("[ ] {Forum} Reply to Bob", TodoLabelKind.Tag, "[ ] Reply to Bob @forum")]
    [InlineData("[ ] {Forum} Reply to Bob", TodoLabelKind.Category, "[ ] Reply to Bob @@forum")]
    [InlineData("[ ] {Release notes} Write them", TodoLabelKind.Tag, "[ ] Write them @release-notes")]
    [InlineData("[ ] {Forum}", TodoLabelKind.Tag, "[ ] @forum")]
    [InlineData("    [-] {Ops} renew", TodoLabelKind.Category, "    [-] renew @@ops")]
    public void BadgeBecomes(string line, TodoLabelKind to, string expected)
    {
        Assert.Equal(expected, TodoLabels.Convert(line, TodoLabels.On(line)[0], to));
    }

    [Theory]
    [InlineData("[ ] Reply to Bob @forum", TodoLabelKind.Badge, "[ ] {forum} Reply to Bob")]
    [InlineData("[ ] Reply to Bob @forum", TodoLabelKind.Category, "[ ] Reply to Bob @@forum")]
    [InlineData("[ ] Reply @forum to Bob", TodoLabelKind.Category, "[ ] Reply to Bob @@forum")]
    [InlineData("[ ] {Ops} Reply to Bob @forum", TodoLabelKind.Badge, "[ ] {Ops} {forum} Reply to Bob")]
    [InlineData("[ ] Reply to Bob @@forum", TodoLabelKind.Tag, "[ ] Reply to Bob @forum")]
    [InlineData("[ ] Reply to Bob @@forum", TodoLabelKind.Badge, "[ ] {forum} Reply to Bob")]
    [InlineData("[ ] @forum", TodoLabelKind.Badge, "[ ] {forum}")]
    [InlineData("[ ] @forum", TodoLabelKind.Category, "[ ] @@forum")]
    public void TagOrCategoryBecomes(string line, TodoLabelKind to, string expected)
    {
        TodoLabel label = TodoLabels.On(line).Last();
        Assert.Equal(expected, TodoLabels.Convert(line, label, to));
    }

    [Fact]
    public void ANewCategoryTurnsTheOldOneIntoATag()
    {
        string line = "[ ] {Forum} Reply @@work";
        Assert.Equal("[ ] Reply @work @@forum", TodoLabels.Convert(line, TodoLabels.On(line)[0], TodoLabelKind.Category));
    }

    [Fact]
    public void KeepingTheCategoryMakesTheLabelATag()
    {
        string line = "[ ] {Forum} Reply @@work";
        Assert.Equal("[ ] Reply @@work @forum", TodoLabels.Convert(line, TodoLabels.On(line)[0], TodoLabelKind.Category, replaceCategory: false));
    }

    [Fact]
    public void ATargetAlreadyThereIsNotRepeated()
    {
        string line = "[ ] {Forum} Reply @FORUM";
        Assert.Equal("[ ] Reply @FORUM", TodoLabels.Convert(line, TodoLabels.On(line)[0], TodoLabelKind.Tag));
    }

    [Fact]
    public void ATagWithASlashCannotBeABadge()
    {
        string line = "[ ] Plan @project/alpha";
        TodoLabel tag = TodoLabels.On(line)[0];
        Assert.Null(TodoLabels.NameAs(tag, TodoLabelKind.Badge));
        Assert.Equal(line, TodoLabels.Convert(line, tag, TodoLabelKind.Badge));
        Assert.Null(TodoLabels.NameAs(tag, TodoLabelKind.Category));
        Assert.Equal(line, TodoLabels.Convert(line, tag, TodoLabelKind.Category));
    }

    [Theory]
    [InlineData("[ ] Plan @_ops")]
    [InlineData("[ ] Plan @abcdefghij-abcdefghij-abcdefghij-abcdefghij")]
    public void ATagThatCannotReadAsABadgeDoesNotBecomeOne(string line)
    {
        TodoLabel tag = TodoLabels.On(line)[0];
        Assert.Null(TodoLabels.NameAs(tag, TodoLabelKind.Badge));
        Assert.Equal(line, TodoLabels.Convert(line, tag, TodoLabelKind.Badge));
    }

    [Fact]
    public void ADemotedCategoryIsNotWrittenTwice()
    {
        string line = "[ ] {Forum} Reply @work @@work";
        TodoLabel badge = TodoLabels.On(line)[0];
        Assert.Equal("[ ] Reply @work @@forum", TodoLabels.Convert(line, badge, TodoLabelKind.Category));
    }

    [Fact]
    public void ATagWithAValueIsNotALabel()
    {
        Assert.Empty(TodoLabels.On("[ ] Plan @area=forum"));
    }

    [Fact]
    public void ConvertKindMovesEveryBadge()
    {
        Assert.Equal("[ ] Asset from the parent @inherited @asset", TodoLabels.ConvertKind("[ ] {Inherited} {Asset} Asset from the parent", TodoLabelKind.Badge, TodoLabelKind.Tag));
    }

    [Fact]
    public void ConvertKindToCategoryGivesOneCategoryThenTags()
    {
        Assert.Equal("[ ] Asset @@inherited @asset", TodoLabels.ConvertKind("[ ] {Inherited} {Asset} Asset", TodoLabelKind.Badge, TodoLabelKind.Category));
    }

    [Fact]
    public void TagsToCategoryLeaveTheRestAsTags()
    {
        Assert.Equal("[ ] Fix @b @@a", TodoLabels.ConvertKind("[ ] Fix @a @b", TodoLabelKind.Tag, TodoLabelKind.Category));
    }

    [Fact]
    public void ConvertNamedTouchesOnlyThatName()
    {
        Assert.Equal("[ ] {Ops} Fix @release-notes", TodoLabels.ConvertNamed("[ ] {Ops} {Release notes} Fix", TodoLabelKind.Badge, "release-notes", TodoLabelKind.Tag));
    }

    [Fact]
    public void BackAndForthKeepsTheTask()
    {
        string line = "[ ] {Forum} Reply to Bob";
        string tag = TodoLabels.ConvertKind(line, TodoLabelKind.Badge, TodoLabelKind.Tag);
        Assert.Equal("[ ] {forum} Reply to Bob", TodoLabels.ConvertKind(tag, TodoLabelKind.Tag, TodoLabelKind.Badge));
    }

    [Fact]
    public void ALineWithoutTheKindIsUnchanged()
    {
        Assert.Equal("[ ] Plain task", TodoLabels.ConvertKind("[ ] Plain task", TodoLabelKind.Badge, TodoLabelKind.Tag));
    }
}
