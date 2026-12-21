namespace Devolutions.Todomark.Tests;

using System.Collections.Generic;
using Devolutions.Todomark.Views;
using Xunit;

// Settings > Tasks and Display: hide-done and week-start as the app's defaults, which a sheet's own setting overrides.
[Collection("AppDefaults")]
public class TodoAppDefaultsTests
{
    [Fact]
    public void HidingClosedTasksForTheAppFoldsThemInOpenSheetsAtOnce()
    {
        try
        {
            TodoWorkspaceViewModel vm = new();
            vm.SetText("[x] A\n");
            Assert.False(vm.HideClosed);

            TodoSettings.AppDefaults = new Dictionary<string, string> { [TodoSettings.HideDone] = "on" };
            vm.FollowAppDefaults();
            Assert.True(vm.HideClosed);

            vm.SetText("---\nset hide-done = off\n---\n[x] A\n");
            Assert.False(vm.HideClosed);
        }
        finally
        {
            TodoSettings.AppDefaults = new Dictionary<string, string>();
        }
    }

    [Fact]
    public void ASheetsSettingsRowStartsFromTheAppsDefault()
    {
        try
        {
            Assert.Equal("off", TodoSettingsWindow.Fallback(TodoSettings.HideDone));
            TodoSettings.AppDefaults = new Dictionary<string, string> { [TodoSettings.HideDone] = "on", [TodoSettings.WeekStart] = "Sunday" };
            Assert.Equal("on", TodoSettingsWindow.Fallback(TodoSettings.HideDone));
            Assert.Equal("sunday", TodoSettingsWindow.Fallback(TodoSettings.WeekStart));
        }
        finally
        {
            TodoSettings.AppDefaults = new Dictionary<string, string>();
        }
    }

    [Fact]
    public void TheAppsWeekStartAppliesUntilASheetChooses()
    {
        try
        {
            TodoSettings.AppDefaults = new Dictionary<string, string> { [TodoSettings.WeekStart] = "sunday" };
            Assert.True(TodoPlanning.WeekStartsSunday(TodoParser.Parse("[ ] A\n")));
            Assert.False(TodoPlanning.WeekStartsSunday(TodoParser.Parse("---\nset weekstart = monday\n---\n[ ] A\n")));
        }
        finally
        {
            TodoSettings.AppDefaults = new Dictionary<string, string>();
        }
    }
}
