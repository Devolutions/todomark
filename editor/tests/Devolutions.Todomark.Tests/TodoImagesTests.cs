namespace Devolutions.Todomark.Tests;

using System;
using System.IO;
using Xunit;

public class TodoImagesTests
{
    private static readonly DateTime Now = new(2026, 12, 14, 21, 30, 0);

    private static readonly string Sheet = Path.Combine(Path.GetTempPath(), "todomark-images", "work.todo.txt");

    [Theory]
    [InlineData("work.assets/a.png", true)]
    [InlineData("shot.JPEG", true)]
    [InlineData("anim.gif", true)]
    [InlineData("pic.webp", true)]
    [InlineData("work", false)]
    [InlineData("notes.md", false)]
    public void ImageExtensionsAreKnown(string target, bool image) => Assert.Equal(image, TodoImages.IsImage(target));

    [Fact]
    public void AnImageLinkIsAFileWithoutHeadingOrId()
    {
        Assert.Equal("work.assets/a.png", TodoImages.ImageTarget(TodoLinks.Parse("work.assets/a.png")));
        Assert.Equal("a.png", TodoImages.ImageTarget(TodoLinks.Parse("a.png|the screenshot")));
        Assert.Null(TodoImages.ImageTarget(TodoLinks.Parse("work#Next week")));
    }

    [Theory]
    [InlineData("work.todo.txt", "work")]
    [InlineData("RDMW.todomark", "RDMW")]
    [InlineData("plan.md", "plan")]
    [InlineData("list.todo", "list")]
    public void TheDefaultFolderIsTheSheetNameWithAssets(string file, string stem)
    {
        Assert.Equal(stem, TodoImages.SheetStem(file));
        Assert.Equal(stem + ".assets", TodoImages.FolderSetting(TodoParser.Parse("[ ] a"), file));
    }

    [Fact]
    public void APastedImageGoesToTheDefaultFolder()
    {
        (string path, string link) = TodoImages.PastePath(TodoParser.Parse("[ ] a"), Sheet, Now, static _ => false);

        Assert.Equal(Path.Combine(Path.GetDirectoryName(Sheet)!, "work.assets", "paste-2026-12-14-2130.png"), path);
        Assert.Equal("[[work.assets/paste-2026-12-14-2130.png]]", link);
    }

    // A shared sheet can't send pastes elsewhere on the disk: a full path, a drive or ".." falls back to the default.
    [Theory]
    [InlineData("C:/Users/Public/Desktop")]
    [InlineData("/tmp/x")]
    [InlineData("../../elsewhere")]
    [InlineData("shots/../../up")]
    public void AFolderOutsideTheSheetsFallsBackToTheDefault(string value)
    {
        (string path, string link) = TodoImages.PastePath(TodoParser.Parse("---\nset images = " + value + "\n---\n[ ] a"), Sheet, Now, static _ => false);

        Assert.Equal(Path.Combine(Path.GetDirectoryName(Sheet)!, "work.assets", "paste-2026-12-14-2130.png"), path);
        Assert.Equal("[[work.assets/paste-2026-12-14-2130.png]]", link);
    }

    [Fact]
    public void DotIsTheSheetFolderAndAnyOtherValueASubfolder()
    {
        (string path, string link) = TodoImages.PastePath(TodoParser.Parse("---\nset images = .\n---\n[ ] a"), Sheet, Now, static _ => false);
        Assert.Equal(Path.Combine(Path.GetDirectoryName(Sheet)!, "paste-2026-12-14-2130.png"), path);
        Assert.Equal("[[paste-2026-12-14-2130.png]]", link);

        (path, link) = TodoImages.PastePath(TodoParser.Parse("---\nset images = shots\\2026/\n---\n[ ] a"), Sheet, Now, static _ => false);
        Assert.Equal(Path.Combine(Path.GetDirectoryName(Sheet)!, "shots", "2026", "paste-2026-12-14-2130.png"), path);
        Assert.Equal("[[shots/2026/paste-2026-12-14-2130.png]]", link);
    }

    [Fact]
    public void ACardShowsTheFirstImageOfTheTaskOrItsNotes()
    {
        TodoDocument doc = TodoParser.Parse("[ ] Fix the login [[work]] [[work.assets/a.png]] [[b.png]]\n[ ] Notes only\n    > see [[work.assets/c.jpg]]\n[ ] None [[work#Next]]");

        Assert.Equal("work.assets/a.png", TodoImages.FirstImage(doc.Tasks[0]));
        Assert.Equal("work.assets/c.jpg", TodoImages.FirstImage(doc.Tasks[1]));
        Assert.Null(TodoImages.FirstImage(doc.Tasks[2]));
    }

    [Fact]
    public void RowTitlesLeaveOutImagePathsButKeepOtherLinksAndShownText()
    {
        TodoDocument doc = TodoParser.Parse("[ ] Bravo [[work.assets/paste-2026-12-14-2130.png]] done\n[ ] See [[a.png|the login screen]]\n[ ] Plan [[work]]");

        Assert.Equal("Bravo done", TaskRowText.Title(doc.Tasks[0]));
        Assert.Contains("the login screen", TaskRowText.Title(doc.Tasks[1]));
        Assert.Contains("work", TaskRowText.Title(doc.Tasks[2]));
    }

    [Fact]
    public void AnExistingFileIsNeverReplaced()
    {
        string first = Path.Combine(Path.GetDirectoryName(Sheet)!, "work.assets", "paste-2026-12-14-2130.png");
        (string path, string link) = TodoImages.PastePath(TodoParser.Parse("[ ] a"), Sheet, Now, p => p == first);

        Assert.EndsWith("paste-2026-12-14-2130-2.png", path);
        Assert.Equal("[[work.assets/paste-2026-12-14-2130-2.png]]", link);
    }

    [Fact]
    public void APhotoTakenOnAPhoneIsAJpegNamedPhoto()
    {
        (string path, string link) = TodoImages.PastePath(TodoParser.Parse("[ ] a"), Sheet, Now, static p => p.EndsWith("photo-2026-12-14-2130.jpg", System.StringComparison.Ordinal), "photo", ".jpg");

        Assert.EndsWith("photo-2026-12-14-2130-2.jpg", path);
        Assert.Equal("[[work.assets/photo-2026-12-14-2130-2.jpg]]", link);
    }

    [Fact]
    public void ThePhotoOfALineIsKeptApartFromItsWords()
    {
        TodoTask task = TodoParser.Parse("[ ] Green house [[work.assets/photo-2026-12-14-2130.jpg]] @due=2026-12-20\n[ ] See [[a.png|the login screen]]").Tasks[0];

        Assert.Equal(["[[work.assets/photo-2026-12-14-2130.jpg]]"], TaskRowText.ImageLinks(task));
        Assert.Equal("Green house @due=2026-12-20", TaskRowText.WithoutImageLinks(task, task.Text));
        Assert.Empty(TaskRowText.ImageLinks(TodoParser.Parse("[ ] See [[a.png|the login screen]]").Tasks[0]));
    }
}
