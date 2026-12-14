namespace Devolutions.Todomark.Tests;

using System;
using Xunit;

public sealed class TodoSettingsTests
{
    private static readonly DateTime Now = new(2026, 12, 13, 9, 0, 0);

    [Fact]
    public void ReadsSetLinesAndFallsBackToDefaults()
    {
        TodoDocument doc = TodoParser.Parse("---\nset inbox = Capture\nset typed-dates = off\nset rdm.open-entry = tab\n---\n# Capture\n");
        Assert.Equal("Capture", TodoSettings.Get(doc, TodoSettings.Inbox));
        Assert.False(TodoSettings.IsOn(doc, TodoSettings.TypedDates));
        Assert.Equal("new-task", TodoSettings.Get(doc, TodoSettings.Enter));
        Assert.Equal("tab", TodoSettings.Read(doc.Header)["rdm.open-entry"]);
    }

    [Fact]
    public void QuickAddUsesTheInboxSettingAndTypedDatesSetting()
    {
        TodoDocument doc = TodoParser.Parse("---\nset inbox = Capture\nset typed-dates = off\n---\n# Work\n[ ] A\n");
        string text = string.Join("\n", TodoActions.QuickAdd(doc, "Call the ISP friday", Now));
        Assert.Contains("# Capture\n[ ] Call the ISP friday", text, StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsSurviveARoundTrip()
    {
        const string Text = "---\nset enter = newline\nset custom-thing = 3\n---\n[ ] A\n";
        Assert.Equal(Text, TodoParser.Parse(Text).Text);
    }
}
