namespace Devolutions.Todomark.Tests;

using System.Collections.Generic;
using Devolutions.Todomark.Views;
using Xunit;

// `set hide-done = on` folds the closed tasks of the list into one line per run, saying how many it holds.
public class TodoHideClosedTests
{
    [Fact]
    public void ClosedTasksNextToEachOtherFoldTogetherWithTheirNotesAndSubtasks()
    {
        TodoDocument doc = TodoParser.Parse("# Work\n[ ] Open\n[x] One\n  > 2026-12-01 me: note\n[x] Two\n  [x] Sub\n[ ] Open again\n  [x] Done child\n  [ ] Open child\n\n# Done\n[X] Old\n[~] Dropped\n");

        List<TodoClosedRun> runs = TodoClosedHider.Runs(doc);

        Assert.Equal([new TodoClosedRun(2, 6, 3), new TodoClosedRun(7, 8, 1), new TodoClosedRun(11, 13, 2)], runs);
    }

    [Fact]
    public void AClosedTaskWithAnOpenSubtaskStaysInSight()
    {
        TodoDocument doc = TodoParser.Parse("[x] Parent\n  [ ] Still to do\n  [x] Done child\n[x] Next\n");

        Assert.Equal([new TodoClosedRun(2, 4, 2)], TodoClosedHider.Runs(doc));
    }

    [Fact]
    public void AnOpenTaskIsNeverFolded()
    {
        TodoDocument doc = TodoParser.Parse("[ ] A\n[-] B\n[?] C\n");

        Assert.Empty(TodoClosedHider.Runs(doc));
    }

    [Fact]
    public void TheSettingTurnsItOnAndTheToggleOverridesItUntilTheSettingChanges()
    {
        TodoWorkspaceViewModel vm = new();
        vm.SetText("[x] A\n");
        Assert.False(vm.HideClosed);

        vm.SetText("---\nset hide-done = on\n---\n[x] A\n");
        Assert.True(vm.HideClosed);

        vm.HideClosed = false;
        vm.SetText("---\nset hide-done = on\n---\n[x] A\n[ ] B\n");
        Assert.False(vm.HideClosed);

        vm.SetText("---\nset hide-done = off\n---\n[x] A\n[ ] B\n");
        Assert.False(vm.HideClosed);
        vm.SetText("---\nset hide-done = on\n---\n[x] A\n[ ] B\n");
        Assert.True(vm.HideClosed);
    }
}
