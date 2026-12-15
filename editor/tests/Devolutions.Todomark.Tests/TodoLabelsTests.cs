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
    public void BadgesLeadTheText(string text, string[] names)
    {
        Assert.Equal(names, TodoLabels.Badges(text).Select(static b => b.Name));
    }

    [Fact]
    public void WithoutBadgesKeepsTheWords()
    {
        Assert.Equal("Asset from the parent", TodoLabels.WithoutBadges("{Inherited} {Asset} Asset from the parent"));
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
