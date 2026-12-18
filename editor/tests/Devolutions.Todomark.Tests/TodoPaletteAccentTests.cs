namespace Devolutions.Todomark.Tests;

using Xunit;

public class TodoPaletteAccentTests
{
    [Fact]
    public void PlainLettersFindAccentedTitles()
    {
        Assert.NotNull(TodoPaletteSearch.Score("Café du matin", "cafe", out var hits));
        Assert.Equal([0, 1, 2, 3], hits);
        Assert.NotNull(TodoPaletteSearch.Score("Send the résumé", "resume", out _));
        Assert.NotNull(TodoPaletteSearch.Score("Resume", "résumé", out _));
        Assert.NotNull(TodoPaletteSearch.Score("Résumé", "re\u0301sume\u0301", out _));
        Assert.Null(TodoPaletteSearch.Score("가", "고", out _));
    }
}
