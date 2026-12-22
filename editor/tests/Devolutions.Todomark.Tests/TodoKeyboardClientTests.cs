namespace Devolutions.Todomark.Tests;

using Devolutions.Todomark.Views;

// The part of a line a phone's keyboard does not see: with the box or the # left in, it would not start the words with a
// capital, and would read "[ ] " as text to correct.
public sealed class TodoKeyboardClientTests
{
    [Theory]
    [InlineData("", 0)]
    [InlineData("free text", 0)]
    [InlineData("[ ] call the hotel", 4)]
    [InlineData("[ ] ", 4)]
    [InlineData("    [x] nested", 8)]
    [InlineData("# Trip", 2)]
    [InlineData("### Deep", 4)]
    [InlineData("#tag is text", 0)]
    [InlineData("####### too many", 0)]
    [InlineData("* bullet", 2)]
    [InlineData("  * bullet", 4)]
    [InlineData("- not a task yet", 0)]
    [InlineData("    text under a task", 4)]
    [InlineData("    > 2027-01-12 ana: a note", 6)]
    [InlineData("> not a note at the margin", 0)]
    public void WordsStartAfterTheMarks(string line, int expected) => Assert.Equal(expected, TodoKeyboardClient.PrefixLength(line));
}
