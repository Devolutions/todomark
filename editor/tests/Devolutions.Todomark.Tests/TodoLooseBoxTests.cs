namespace Devolutions.Todomark.Tests;

using System.Linq;
using Xunit;

public class TodoLooseBoxTests
{
    private static TodoTask[] Tasks(string text) => [.. TodoParser.Parse(text).AllTasks()];

    [Fact]
    public void ATabOrSeveralSpacesAfterTheBoxStillMakeATask()
    {
        TodoTask[] tasks = Tasks("[X]\t{Toolbox} correction\n[ ]   two spaces");

        Assert.Equal(2, tasks.Length);
        Assert.Equal("{Toolbox} correction", tasks[0].Text);
        Assert.Equal("two spaces", tasks[1].Text);
    }

    [Fact]
    public void AMissingSpaceAfterTheBoxIsTakenUnlessALinkOrNoteFollows()
    {
        TodoTask[] tasks = Tasks("[X]---- loading\n[x]Sent\n[x](link)\n[a]: note\n[ ][two]");

        Assert.Equal(["---- loading", "Sent"], tasks.Select(static t => t.Text));
    }

    [Fact]
    public void ATaskWithoutTextStillParses()
    {
        Assert.Equal("", Tasks("[ ]").Single().Text);
    }
}
