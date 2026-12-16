namespace Devolutions.Todomark.Tests;

using Xunit;

public class TodoHotKeyTests
{
    [Theory]
    [InlineData("Win+Alt+N", "Win+Alt+N", 0x4Eu)]
    [InlineData(" ctrl + shift + t ", "Ctrl+Shift+T", 0x54u)]
    [InlineData("alt+windows+control+5", "Ctrl+Win+Alt+5", 0x35u)]
    [InlineData("Ctrl+Space", "Ctrl+Space", 0x20u)]
    [InlineData("F9", "F9", 0x78u)]
    [InlineData("shift+f12", "Shift+F12", 0x7Bu)]
    [InlineData("Ctrl+F", "Ctrl+F", 0x46u)]
    public void AShortcutIsReadAsPeopleWriteIt(string text, string normal, uint code)
    {
        Assert.True(TodoHotKey.TryParse(text, out TodoHotKey? keys));
        Assert.Equal(normal, keys!.ToString());
        Assert.Equal(code, keys.VirtualKey);
    }

    [Theory]
    [InlineData("")]
    [InlineData("N")]
    [InlineData("F")]
    [InlineData("Ctrl+F 5")]
    [InlineData("F+1")]
    [InlineData("Shift+N")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+N+M")]
    [InlineData("Ctrl+Ctrl+N")]
    [InlineData("Ctrl++N")]
    [InlineData("Ctrl+F25")]
    [InlineData("Ctrl+F0")]
    [InlineData("Ctrl+Enter")]
    [InlineData("N+Ctrl")]
    public void WhatIsNotAShortcutIsRefused(string text) => Assert.False(TodoHotKey.TryParse(text, out _));
}
