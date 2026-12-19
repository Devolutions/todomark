namespace Devolutions.Todomark.Tests;

using System.IO;
using Xunit;

public sealed class TodoLinkRewriterTests
{
    private static readonly string Root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "links"));

    private static string P(params string[] parts) => Path.Combine([Root, .. parts]);

    [Fact]
    public void ALinkToARenamedSheetFollowsItAndKeepsItsHeadingAndLabel()
    {
        string text = "[ ] read [[plans#Next week|the plan]] and [[plans.todomark^r4k]] and [[other]]\n";
        string result = TodoLinkRewriter.Rewrite(text, P("notes.todomark"), P("notes.todomark"), [(P("plans.todomark"), P("roadmap.todomark"))]);
        Assert.Equal("[ ] read [[roadmap#Next week|the plan]] and [[roadmap.todomark^r4k]] and [[other]]\n", result);
    }

    [Fact]
    public void ALinkFromAnotherFolderGetsTheNewRelativePath()
    {
        string text = "[[../work/plans]]";
        string result = TodoLinkRewriter.Rewrite(text, P("home", "a.todomark"), P("home", "a.todomark"), [(P("work", "plans.todomark"), P("sync", "plans.todomark"))]);
        Assert.Equal("[[../sync/plans]]", result);
    }

    [Fact]
    public void AMovedSheetKeepsItsLinksToFilesThatStayedAndToItsImages()
    {
        string text = "[[other]] [[#Ideas]] [[plans.assets/shot.png]]";
        string result = TodoLinkRewriter.Rewrite(text, P("work", "plans.todomark"), P("sync", "plans.todomark"), [(P("work", "plans.todomark"), P("sync", "plans.todomark")), (P("work", "plans.assets"), P("sync", "plans.assets"))]);
        Assert.Equal("[[../work/other]] [[#Ideas]] [[plans.assets/shot.png]]", result);
    }

    [Fact]
    public void ARenamedImagesFolderIsFollowed()
    {
        string text = "[[plans.assets/shot.png|shot]]";
        string result = TodoLinkRewriter.Rewrite(text, P("plans.todomark"), P("roadmap.todomark"), [(P("plans.todomark"), P("roadmap.todomark")), (P("plans.assets"), P("roadmap.assets"))]);
        Assert.Equal("[[roadmap.assets/shot.png|shot]]", result);
    }

    [Fact]
    public void AFullPathLinkStaysAFullPathAndOddLinksAreLeftAlone()
    {
        string full = P("plans.todomark").Replace('\\', '/');
        string text = "[[" + full + "]] [[bad\0name]]";
        string result = TodoLinkRewriter.Rewrite(text, P("a.todomark"), P("a.todomark"), [(P("plans.todomark"), P("roadmap.todomark"))]);
        Assert.Equal("[[" + P("roadmap.todomark").Replace('\\', '/') + "]] [[bad\0name]]", result);
    }

    [Fact]
    public void UnrelatedTextIsReturnedAsItWas()
    {
        string text = "[ ] nothing to see [[https://example.com]] [[#^id]]";
        Assert.Equal(text, TodoLinkRewriter.Rewrite(text, P("a.todomark"), P("a.todomark"), [(P("b.todomark"), P("c.todomark"))]));
    }
}
