namespace Devolutions.Todomark.Tests;

using System;
using System.IO;
using System.Linq;
using Xunit;

// Shares TodoBackups.Root, a static: these tests run one after another.
[Collection("TodoBackups")]
public sealed class TodoBackupsTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "todomark-backups-" + Guid.NewGuid().ToString("N")[..8]);

    private readonly string root;

    public TodoBackupsTests()
    {
        Directory.CreateDirectory(this.folder);
        this.root = TodoBackups.Root;
        TodoBackups.Root = Path.Combine(this.folder, "backups");
    }

    public void Dispose()
    {
        TodoBackups.Root = this.root;

        // Tests of other classes save at the same time and may still be writing a copy into this folder.
        try
        {
            Directory.Delete(this.folder, true);
        }
        catch (IOException)
        {
        }
    }

    private string Sheet(string name, string text)
    {
        string path = Path.Combine(this.folder, name);
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void ASaveKeepsTheVersionItReplaces()
    {
        string path = this.Sheet("a.todomark", "[ ] one\n");
        using TodoFileStore store = new(path);
        store.Load();

        Assert.True(store.Save("[ ] one\n[ ] two\n"));

        Assert.Equal("[ ] one\n[ ] two\n", File.ReadAllText(path));
        FileInfo backup = Assert.Single(TodoBackups.Of(path));
        Assert.Equal("[ ] one\n", File.ReadAllText(backup.FullName));
        Assert.Empty(Directory.GetFiles(this.folder, "*.tmp"));
    }

    [Fact]
    public void AForcedSaveKeepsTheVersionSomeoneElseWrote()
    {
        string path = this.Sheet("j.todomark", "[ ] one\n");
        using TodoFileStore store = new(path);
        store.Load();
        File.WriteAllText(path, "[ ] theirs\n");

        Assert.True(store.Save("[ ] mine\n", force: true));

        Assert.Equal("[ ] theirs\n", File.ReadAllText(Assert.Single(TodoBackups.Of(path)).FullName));
    }

    [Fact]
    public void ASheetMovedToUtf8IsBackedUpInItsOldBytes()
    {
        string path = Path.Combine(this.folder, "k.todomark");
        byte[] original = [.. "[ ] Caf"u8, 0xE9, (byte)'\n'];
        File.WriteAllBytes(path, original);
        using TodoFileStore store = new(path);
        store.Load();

        Assert.True(store.Save("[ ] Café 🎉\n"));

        Assert.Equal(original, File.ReadAllBytes(Assert.Single(TodoBackups.Of(path)).FullName));
    }

    [Fact]
    public void QuickSavesShareOneBackup()
    {
        string path = this.Sheet("b.todomark", "[ ] one\n");
        using TodoFileStore store = new(path);
        store.Load();
        store.Save("[ ] one\n[ ] two\n");
        store.Save("[ ] one\n[ ] two\n[ ] three\n");

        Assert.Single(TodoBackups.Of(path));
    }

    [Fact]
    public void LosingMostOfTheSheetAlwaysKeepsACopy()
    {
        string big = string.Concat(Enumerable.Range(0, 200).Select(static i => "[ ] task " + i + "\n"));
        string path = this.Sheet("c.todomark", "[ ] one\n");
        DateTime now = new(2026, 12, 14, 10, 0, 0);
        TodoBackups.BeforeReplace(path, "[ ] one\n", big, now);
        TodoBackups.BeforeReplace(path, big, "[ ] one\n", now.AddSeconds(1));

        Assert.Equal(2, TodoBackups.Of(path).Count);
        Assert.Equal(big, File.ReadAllText(TodoBackups.Of(path)[0].FullName));
    }

    [Fact]
    public void TwoQuickShrinksKeepBothVersions()
    {
        string big = string.Concat(Enumerable.Range(0, 400).Select(static i => "[ ] task " + i + "\n"));
        string half = big[..(big.Length / 3)];
        string path = this.Sheet("h.todomark", big);
        DateTime now = new(2026, 12, 14, 10, 0, 0);
        TodoBackups.BeforeReplace(path, big, half, now);
        TodoBackups.BeforeReplace(path, half, "[ ] one\n", now.AddMilliseconds(400));

        Assert.Equal(2, TodoBackups.Of(path).Count);
        Assert.Contains(TodoBackups.Of(path), f => File.ReadAllText(f.FullName) == big);
    }

    [Fact]
    public void ABackupOfAFileNoStoreReadKeepsItsBytes()
    {
        string path = Path.Combine(this.folder, "i.todomark");
        byte[] original = [.. "[ ] Caf"u8, 0xE9, (byte)'\n'];
        File.WriteAllBytes(path, original);

        TodoBackups.BeforeReplaceFile(path, "[ ] other\n", DateTime.Now);

        Assert.Equal(original, File.ReadAllBytes(Assert.Single(TodoBackups.Of(path)).FullName));
    }

    [Fact]
    public void ADamagedVersionIsNotBackedUp()
    {
        string path = this.Sheet("d.todomark", "x");
        TodoBackups.BeforeReplace(path, "\0\0\0\0", "[ ] fixed\n", DateTime.Now);

        Assert.Empty(TodoBackups.Of(path));
    }

    [Fact]
    public void TwoSheetsWithOneNameKeepTheirOwnBackups()
    {
        Directory.CreateDirectory(Path.Combine(this.folder, "other"));
        Assert.NotEqual(TodoBackups.FolderFor(Path.Combine(this.folder, "tasks.todomark")), TodoBackups.FolderFor(Path.Combine(this.folder, "other", "tasks.todomark")));
    }

    [Fact]
    public void OldCopiesArePrunedButOnePerRecentDayStays()
    {
        string path = this.Sheet("e.todomark", "x");
        DateTime start = new(2026, 12, 1, 9, 0, 0);
        for (int i = 0; i < 40; i++)
        {
            TodoBackups.BeforeReplace(path, "[ ] version " + i + "\n", "[ ] version " + (i + 1) + "\n", start.AddHours(i * 6));
        }

        System.Collections.Generic.List<string> names = TodoBackups.Of(path).Select(static f => f.Name).ToList();
        Assert.True(names.Count < 40);
        Assert.Contains(names, static n => n.StartsWith("20261201", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("[ ] fine\n", false)]
    [InlineData("", false)]
    [InlineData("[ ] fi\0ne\n", true)]
    public void DamageIsNulCharacters(string text, bool damaged)
    {
        Assert.Equal(damaged, TodoBackups.LooksDamaged(text));
    }

    // A legacy Windows file (code page 1252, "é" one byte) is copied byte for byte, and read back with its accents.
    [Fact]
    public void ABackupKeepsTheSheetsEncoding()
    {
        string path = Path.Combine(this.folder, "g.todomark");
        byte[] original = [.. "[ ] Caf"u8, 0xE9, (byte)'\n'];
        File.WriteAllBytes(path, original);
        using TodoFileStore store = new(path);
        Assert.Equal("[ ] Café\n", store.Load());

        store.Save("[ ] Café\n[ ] two\n");

        FileInfo backup = Assert.Single(TodoBackups.Of(path));
        Assert.Equal(original, File.ReadAllBytes(backup.FullName));
        Assert.Equal("[ ] Café\n", TodoBackups.Read(backup.FullName));
    }

    [Fact]
    public void ForcedSaveRewritesADamagedDisk()
    {
        string path = this.Sheet("f.todomark", "[ ] one\n");
        using TodoFileStore store = new(path);
        store.Load();
        File.WriteAllBytes(path, new byte[64]);

        Assert.True(store.Save("[ ] one\n", force: true));
        Assert.Equal("[ ] one\n", File.ReadAllText(path));
    }
}
