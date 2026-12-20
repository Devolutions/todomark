namespace Devolutions.Todomark.Tests;

using System;
using System.IO;
using Devolutions.Todomark.Views;
using Xunit;

// Closed tasks moved to the archive file stay in sight: the side panel names the file with how many tasks it holds.
public sealed class TodoArchiveEntryTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("todomark-archive-").FullName;

    public void Dispose() => Directory.Delete(this.folder, recursive: true);

    [Fact]
    public async System.Threading.Tasks.Task TheArchiveBesideTheSheetShowsWithItsCount()
    {
        string sheet = Path.Combine(this.folder, "work.todomark");
        File.WriteAllText(sheet, "# Work\n[ ] Open\n");
        TodoWorkspaceViewModel vm = new() { FilePath = sheet };
        vm.SetText(File.ReadAllText(sheet));

        await vm.RefreshArchive();
        Assert.False(vm.HasArchive);

        File.WriteAllText(Path.Combine(this.folder, "work.archive.todomark"), "# 2026-12-15\n[x] One\n[X] Two\n[x] Three\n");
        await vm.RefreshArchive();

        Assert.True(vm.HasArchive);
        Assert.Contains("3", vm.ArchiveText, StringComparison.Ordinal);
        Assert.Contains("work.archive.todomark", vm.ArchiveTip, StringComparison.Ordinal);
    }

    [Fact]
    public async System.Threading.Tasks.Task OpeningItAsksForTheArchiveSheet()
    {
        string sheet = Path.Combine(this.folder, "work.todomark");
        File.WriteAllText(sheet, "# Work\n[ ] Open\n");
        File.WriteAllText(Path.Combine(this.folder, "work.archive.todomark"), "[x] One\n");
        TodoWorkspaceViewModel vm = new() { FilePath = sheet };
        vm.SetText(File.ReadAllText(sheet));
        await vm.RefreshArchive();
        string? asked = null;
        vm.OpenSheetRequested += (_, request) => asked = request.Path;

        vm.OpenArchive();

        Assert.Equal(Path.Combine(this.folder, "work.archive.todomark"), asked);
    }
}
