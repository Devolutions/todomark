using System;
using System.Linq;
using Devolutions.Todomark;
using Xunit;

namespace Devolutions.Todomark.Tests;

public class TodoSearchAccentTests
{
    private static bool Finds(string text, string query) =>
        TodoViews.CompileQuery(query, new DateTime(2027, 1, 6)).Invoke(TodoParser.Parse(text).AllTasks().First());

    [Theory]
    [InlineData("[ ] Send the résumé", "resume")]
    [InlineData("[ ] Send the resume", "résumé")]
    [InlineData("[ ] Écrire à Zoë", "ecrire a zoe")]
    [InlineData("[ ] Réunion", "\"REUNION\"")]
    public void SearchIgnoresCaseAndAccents(string text, string query) => Assert.True(Finds(text, query));

    [Fact]
    public void ADifferentLetterStillDoesNotMatch() => Assert.False(Finds("[ ] Send the résumé", "resumo"));
}
