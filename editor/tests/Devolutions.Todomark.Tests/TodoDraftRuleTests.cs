namespace Devolutions.Todomark.Tests;

using System;
using System.Linq;
using Xunit;

// Rules the draft left unsaid, now settled.
public sealed class TodoDraftRuleTests
{
    private static readonly DateTime Now = new(2026, 12, 16, 9, 0, 0);

    private static string[] Matching(string sheet, string query) =>
        [.. TodoEdits.AllTasks(TodoParser.Parse(sheet)).Where(TodoViews.CompileQuery(query, Now)).Select(static t => t.Title)];

    private const string Sheet = "[ ] Todo one\n[-] Doing one\n[x] Done one\n[ ] Todo two @a\n";

    [Fact]
    public void TheTodoBoxIsOneTermOfAView()
    {
        Assert.Equal(["Todo one", "Todo two"], Matching(Sheet, "[ ]"));
        Assert.Equal(["Todo two"], Matching(Sheet, "[ ] @a"));
        Assert.Equal(["Todo one", "Doing one", "Todo two"], Matching(Sheet, "[ ] | [-]"));
        Assert.Equal(["Doing one", "Done one"], Matching(Sheet, "-[ ]"));
    }

    [Fact]
    public void ABracketInsideAQuotedPhraseStaysText()
    {
        Assert.Equal(["Call [ ] back"], Matching("[ ] Call [ ] back\n[ ] Other\n", "\"[ ] back\""));
    }

    [Fact]
    public void TheLastStatusLineForACharacterWins()
    {
        TodoDocument doc = TodoParser.Parse("---\nstatus / paused active\nstatus / parked closed\n---\n[/] A\n");
        TodoTask task = TodoEdits.AllTasks(doc).First();
        Assert.Equal("parked", task.Status.Name);
        Assert.True(task.IsClosed);
        Assert.Single(doc.Statuses, static s => s.Char == '/');
    }

    [Theory]
    [InlineData("2weeks", true)]
    [InlineData("1week", true)]
    [InlineData("after:3days", true)]
    [InlineData("2w", false)]
    [InlineData("3d", false)]
    [InlineData("6m", false)]
    [InlineData("1y", false)]
    [InlineData("after:3d", false)]
    public void ARecurrenceUnitIsSpelledOut(string rule, bool valid)
    {
        Assert.Equal(valid, TodoPlanning.IsValidReservedValue("every", rule));
    }
}
