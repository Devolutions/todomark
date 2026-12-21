namespace Devolutions.Todomark.Tests;

using System.Collections.Generic;
using System.Linq;
using Xunit;

// What the app shows as ignored (a second due date, a setting written again, a colour line for no section), what a
// renamed heading carries along, and how deep a section with a skipped level sits.
public class TodoConflictsTests
{
    private static TodoDocument Parse(string text) => TodoParser.Parse(text);

    [Fact]
    public void SecondDueDateIsIgnoredAndTheFirstCounts()
    {
        TodoTask task = Parse("[ ] Pay the rent -> 2027-01-01 -> 2027-02-01\n").Tasks[0];
        Assert.Equal("2027-01-01", task.Due);
        (TodoMarker marker, string kind) = Assert.Single(TodoConflicts.IgnoredMarkers(task));
        Assert.Equal("due", kind);
        Assert.Equal("2027-02-01", marker.Value);
    }

    [Fact]
    public void LongFormLosesToTheShorthandWhereverItIs()
    {
        TodoTask task = Parse("[ ] Pay @due=2027-03-01 the rent -> 2027-01-01\n").Tasks[0];
        Assert.Equal("2027-01-01", task.Due);
        Assert.Equal("due", Assert.Single(TodoConflicts.IgnoredMarkers(task)).Kind);
    }

    [Fact]
    public void ACleanTaskHasNothingIgnored()
    {
        TodoTask task = Parse("[ ] Call the ISP -> 2027-01-15 ! +work @ana ~1h #urgent\n").Tasks[0];
        Assert.Empty(TodoConflicts.IgnoredMarkers(task));
    }

    [Fact]
    public void EarlierSettingAndOrphanSectionLineAreIgnored()
    {
        TodoDocument doc = Parse("---\nset done = bottom\nsection Maison = @color=green\nset done = keep\nsection Home = @color=blue\n---\n# Home\n[ ] Fix the gate\n");
        Dictionary<int, string> ignored = TodoConflicts.IgnoredHeaderLines(doc);
        Assert.Equal("setting", ignored[1]);
        Assert.Equal("nosection", ignored[2]);
        Assert.False(ignored.ContainsKey(3));
        Assert.False(ignored.ContainsKey(4));
        Assert.Equal("Maison", TodoConflicts.SectionName(doc.Lines[2]));
    }

    [Fact]
    public void RenamedHeadingTakesItsLinksAndColourAlong()
    {
        TodoDocument doc = Parse("---\nsection Maison = @color=green\nsection Maison › Repairs = @color=red\n---\n# Domicile\n## Repairs\n[ ] See [[#Maison]] and [[#maison|home]]\n[ ] Not [[#Maisonnette]]\n");
        (List<string> lines, int links, bool colour) = TodoSections.FollowRename(doc, 4, "Maison");
        Assert.Equal(2, links);
        Assert.True(colour);
        Assert.Equal("section Domicile = @color=green", lines[1]);
        Assert.Equal("section Domicile › Repairs = @color=red", lines[2]);
        Assert.Equal("[ ] See [[#Domicile]] and [[#Domicile|home]]", lines[6]);
        Assert.Equal("[ ] Not [[#Maisonnette]]", lines[7]);
    }

    [Fact]
    public void RenameLeavesWhatAnotherHeadingOfTheOldNameStillOwns()
    {
        TodoDocument doc = Parse("---\nsection Notes = @color=green\n---\n# Ideas\n[ ] See [[#Notes]]\n# Notes\n");
        (List<string> lines, int links, bool colour) = TodoSections.FollowRename(doc, 3, "Notes");
        Assert.Equal(0, links);
        Assert.False(colour);
        Assert.Equal(doc.Lines, lines);
    }

    [Fact]
    public void RenameLeavesALinkQuotedInBackticks()
    {
        TodoDocument doc = Parse("# Domicile\n[ ] Keep `[[#Maison]]` as an example; open [[#Maison]]\n");
        (List<string> lines, int links, _) = TodoSections.FollowRename(doc, 0, "Maison");
        Assert.Equal(1, links);
        Assert.Equal("[ ] Keep `[[#Maison]]` as an example; open [[#Domicile]]", lines[1]);
    }

    [Fact]
    public void SecondPriorityIsIgnored()
    {
        TodoTask task = Parse("[ ] Work ! !!!\n").Tasks[0];
        Assert.Equal(1, task.Priority);
        Assert.Equal("priority", Assert.Single(TodoConflicts.IgnoredMarkers(task)).Kind);
    }

    [Fact]
    public void NothingToOfferWhenNothingPointsAtTheOldName()
    {
        TodoDocument doc = Parse("# Domicile\n[ ] Fix the gate\n");
        (_, int links, bool colour) = TodoSections.FollowRename(doc, 0, "Maison");
        Assert.Equal(0, links);
        Assert.False(colour);
    }

    [Fact]
    public void SkippedLevelIsOneStepDeep()
    {
        TodoDocument doc = Parse("# Project\n### Details\n[ ] Write it\n");
        TodoHeading details = doc.Sections.Single(s => s.Name == "Details");
        Assert.Equal(["Project", "Details"], details.Path);
    }
}
