namespace Devolutions.Todomark.Tests;

using System.Linq;
using Xunit;

// [~] is named "won't do": a closed task nobody will do. A status line may name a status with spaces.
public class TodoWontDoTests
{
    [Fact]
    public void TheTildeBoxIsClosedAndNamedWontDo()
    {
        TodoTask task = TodoParser.Parse("[~] Old idea\n").AllTasks().Single();

        Assert.Equal("won't do", task.Status.Name);
        Assert.True(task.IsClosed);
        Assert.False(task.IsDone);
    }

    [Theory]
    [InlineData("status ~ won't do closed", "won't do", TodoStatusKind.Closed)]
    [InlineData("status ~ dropped closed", "dropped", TodoStatusKind.Closed)]
    [InlineData("status % testing", "testing", TodoStatusKind.Active)]
    [InlineData("status % on hold active", "on hold", TodoStatusKind.Active)]
    public void AStatusLineNamesItWithOrWithoutSpaces(string line, string name, TodoStatusKind kind)
    {
        TodoDocument doc = TodoParser.Parse("---\n" + line + "\n---\n[" + line[7] + "] A\n");
        TodoTask task = doc.AllTasks().Single();

        Assert.Equal(name, task.Status.Name);
        Assert.Equal(kind, task.Status.Kind);
    }
}
