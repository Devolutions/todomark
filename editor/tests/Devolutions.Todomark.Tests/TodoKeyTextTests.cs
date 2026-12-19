namespace Devolutions.Todomark.Tests;

using Xunit;

public class TodoKeyTextTests
{
    [Theory]
    [InlineData("Undo (Ctrl+Z)", "Undo (⌘Z)")]
    [InlineData("Ctrl+Shift+V pastes as text", "⇧⌘V pastes as text")]
    [InlineData("Strg+Umschalt+O", "⇧⌘O")]
    [InlineData("Ctrl+Maj+1", "⇧⌘1")]
    [InlineData("Alt+Z wraps", "⌥Z wraps")]
    [InlineData("Ctrl+Alt+T", "⌥⌘T")]
    [InlineData("Ctrl+click a link", "⌘-click a link")]
    [InlineData("Strg+Mausrad", "⌘-Mausrad")]
    [InlineData("Ctrl+Enter", "⌘Enter")]
    [InlineData("Ctrl+Tab", "⌃Tab")]
    [InlineData("Strg+H", "⌥⌘F")]
    [InlineData("Ctrl+Shift+1…6", "⇧⌘1…6")]
    public void ShortcutsTakeTheMacSigns(string text, string expected) => Assert.Equal(expected, TodoKeyText.ForMac(text));

    [Theory]
    [InlineData("Win+Alt+N opens quick add")]
    [InlineData("1+1 and a+b stay")]
    [InlineData("Control the list")]
    public void OtherTextIsLeftAlone(string text) => Assert.Equal(text, TodoKeyText.ForMac(text));
}
