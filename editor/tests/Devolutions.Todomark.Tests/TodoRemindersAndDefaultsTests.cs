namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using System.Linq;
using Devolutions.Todomark.Views;
using Xunit;

// Settings > Tasks: the Reminders switch, and the app's defaults for Enter, indent and typed dates.
[Collection("AppDefaults")]
public class TodoRemindersAndDefaultsTests
{
    [Fact]
    public void RemindersOffShowNothingAndTurningThemOnBringsNoBurst()
    {
        try
        {
            TodoWorkspaceViewModel vm = new(() => new DateTime(2026, 12, 20, 9, 31, 0));
            vm.SetText("[ ] Call Ana @remind=2026-12-20T09:30\n");
            List<string> shown = [];
            vm.ReminderDue += (_, task) => shown.Add(task.Title);

            TodoWorkspaceViewModel.Reminders = false;
            vm.CheckReminders();
            Assert.Empty(shown);

            TodoWorkspaceViewModel.Reminders = true;
            vm.CheckReminders();
            Assert.Empty(shown);

            vm.SetText("[ ] Call Ana @remind=2026-12-20T09:30\n[ ] Pay rent @remind=2026-12-20T09:31\n");
            vm.CheckReminders();
            Assert.Equal(["Pay rent"], shown);
        }
        finally
        {
            TodoWorkspaceViewModel.Reminders = true;
        }
    }

    [Fact]
    public void TheAppsEnterIndentAndTypedDatesApplyUntilASheetChooses()
    {
        try
        {
            TodoDocument plain = TodoParser.Parse("[ ] A\n");
            Assert.Equal("new-task", TodoSettings.Get(plain, TodoSettings.Enter));
            Assert.Equal("    ", TodoSettings.IndentUnit(plain));
            Assert.True(TodoSettings.IsOn(plain, TodoSettings.TypedDates));

            TodoSettings.AppDefaults = new Dictionary<string, string> { [TodoSettings.Enter] = "newline", [TodoSettings.Indent] = "tab", [TodoSettings.TypedDates] = "off" };
            Assert.Equal("newline", TodoSettings.Get(plain, TodoSettings.Enter));
            Assert.Equal("\t", TodoSettings.IndentUnit(plain));
            Assert.False(TodoSettings.IsOn(plain, TodoSettings.TypedDates));
            Assert.Contains("[ ] Call Ana friday", TodoActions.QuickAdd(plain, "Call Ana friday", new DateTime(2026, 12, 20)));
            Assert.Equal("newline", TodoSettingsWindow.Fallback(TodoSettings.Enter));

            TodoDocument own = TodoParser.Parse("---\nset enter = new-task\nset indent = 2\nset typed-dates = on\n---\n[ ] A\n");
            Assert.Equal("new-task", TodoSettings.Get(own, TodoSettings.Enter));
            Assert.Equal("  ", TodoSettings.IndentUnit(own));
            Assert.True(TodoSettings.IsOn(own, TodoSettings.TypedDates));
        }
        finally
        {
            TodoSettings.AppDefaults = new Dictionary<string, string>();
        }
    }

    [Theory]
    [InlineData("[x]text", 3)]
    [InlineData("[x] text", 4)]
    [InlineData("    [ ]Sub", 7)]
    [InlineData("[ ] ", 4)]
    [InlineData("[ ]", 3)]
    public void TheTextStartsRightAfterTheBoxWhetherOrNotASpaceFollows(string line, int start)
    {
        Assert.Equal(start, TodoLabels.TextStart(line));
    }

    [Fact]
    public void EditingATaskWrittenWithoutASpaceKeepsItsFirstLetter()
    {
        TodoWorkspaceViewModel sheet = new(() => new DateTime(2026, 12, 20));
        sheet.SetText("---\nset lanes = section\n---\n# Work\n[ ]Report\n");
        sheet.CurrentView = TodoWorkspaceViewModel.BoardKey;
        TodoRowViewModel row = sheet.Lanes.SelectMany(static lane => lane.Columns).SelectMany(static column => column.Rows).Single();

        sheet.StartEdit(row);
        Assert.Equal("Report", row.EditText);
        row.EditText = "Report v2";
        sheet.CommitEdit(row);
        Assert.Contains("[ ] Report v2", sheet.Document.Lines);
    }
}
