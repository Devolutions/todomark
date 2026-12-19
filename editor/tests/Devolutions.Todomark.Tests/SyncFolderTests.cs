namespace Devolutions.Todomark.Tests;

using System;
using System.IO;
using System.Threading.Tasks;
using Devolutions.Todomark.Sync;
using Devolutions.Todomark.Sync.Folder;

public sealed class SyncFolderTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "todomark-syncfolder-" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task TwoDevicesShareALibraryThroughAFolder()
    {
        var shared = Path.Combine(root, "OneDrive", "Todomark");
        Directory.CreateDirectory(shared);
        var (laptop, laptopEngine) = Device("laptop", shared);
        var (phone, phoneEngine) = Device("phone", shared);

        File.WriteAllText(Path.Combine(laptop, "work.todomark"), "[ ] one\n[ ] two\n");
        await laptopEngine.SyncAsync(TestContext.Current.CancellationToken);
        Assert.Equal("[ ] one\n[ ] two\n", File.ReadAllText(Path.Combine(shared, "work.todomark")));

        await phoneEngine.SyncAsync(TestContext.Current.CancellationToken);
        File.WriteAllText(Path.Combine(phone, "work.todomark"), "[x] one\n[ ] two\n");
        await phoneEngine.SyncAsync(TestContext.Current.CancellationToken);

        File.WriteAllText(Path.Combine(laptop, "work.todomark"), "[ ] one\n[ ] two\n[ ] three\n");
        var merged = await laptopEngine.SyncAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["work.todomark"], merged.Merged);
        Assert.Equal("[x] one\n[ ] two\n[ ] three\n", File.ReadAllText(Path.Combine(shared, "work.todomark")));

        // A sheet removed on one device is put aside in the folder, not destroyed.
        File.Delete(Path.Combine(laptop, "work.todomark"));
        await laptopEngine.SyncAsync(TestContext.Current.CancellationToken);
        Assert.False(File.Exists(Path.Combine(shared, "work.todomark")));
        Assert.Single(Directory.GetFiles(Path.Combine(shared, ".todomark-removed"), "work.todomark", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task AFolderThatCantBeReachedRemovesNothing()
    {
        var shared = Path.Combine(root, "Unplugged");
        var (laptop, engine) = Device("laptop", shared);
        Directory.CreateDirectory(shared);
        File.WriteAllText(Path.Combine(laptop, "a.todomark"), "[ ] x\n");
        await engine.SyncAsync(TestContext.Current.CancellationToken);

        Directory.Delete(shared, recursive: true);
        await Assert.ThrowsAsync<SyncException>(() => engine.SyncAsync(TestContext.Current.CancellationToken));
        Assert.True(File.Exists(Path.Combine(laptop, "a.todomark")));
    }

    private (string Library, SyncEngine Engine) Device(string name, string shared)
    {
        var library = Path.Combine(root, name, "library");
        Directory.CreateDirectory(library);
        var engine = new SyncEngine(new FolderSyncProvider(shared), new LocalLibraryFolder(library, Path.Combine(root, name, "recycle")), new FileSyncStateStore(Path.Combine(root, name, "state")), name);
        return (library, engine);
    }
}
