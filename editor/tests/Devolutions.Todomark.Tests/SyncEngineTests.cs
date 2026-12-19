namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Devolutions.Todomark.Sync;

public sealed class SyncEngineTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "todomark-sync-" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ARenamedSheetIsCalledARenameInTheHistory()
    {
        var remote = new MemoryProvider();
        var laptop = NewDevice("laptop", remote);
        laptop.Write("plans.todomark", "# Plans\n[ ] one\n[ ] two\n[ ] three\n[ ] four\n[ ] five\n");
        laptop.Write("notes.todomark", "[ ] see [[plans]]\n");
        await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);

        laptop.Delete("plans.todomark");
        laptop.Write("roadmap.todomark", "# Plans\n[ ] one\n[ ] two\n[ ] three\n[ ] four\n[ ] five\n");
        laptop.Write("notes.todomark", "[ ] see [[roadmap]]\n");
        await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);

        Assert.Contains("renamed plans.todomark to roadmap.todomark", remote.LastMessage, StringComparison.Ordinal);
        Assert.Contains("notes.todomark +1 -1", remote.LastMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("removed", remote.LastMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALibraryThatEmptiedAtOnceRemovesNothingUntilConfirmed()
    {
        var remote = new MemoryProvider();
        var laptop = NewDevice("laptop", remote);
        for (var i = 0; i < 6; i++)
        {
            laptop.Write($"s{i}.todomark", $"[ ] task {i}\n");
        }

        await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);
        for (var i = 0; i < 6; i++)
        {
            laptop.Delete($"s{i}.todomark");
        }

        var error = await Assert.ThrowsAsync<SyncException>(() => laptop.Engine.SyncAsync(TestContext.Current.CancellationToken));
        Assert.True(error.ManyRemovals);
        Assert.True(remote.Has("s0.todomark") && remote.Has("s5.todomark"));

        laptop.Engine.AllowManyRemovals = true;
        await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);
        Assert.False(remote.Has("s0.todomark") || remote.Has("s5.todomark"));
    }

    [Fact]
    public async Task FirstSyncUploadsTheLibraryAndAnotherDevicePullsIt()
    {
        var remote = new MemoryProvider();
        var laptop = NewDevice("laptop", remote);
        laptop.Write("work.todomark", "# Work\n[ ] Call Marc\n");
        laptop.Write("work.assets/paste.png", [1, 2, 3]);
        laptop.Write("notes.docx", [9]);
        laptop.Write(".hidden/secret.todomark", "x");

        var first = await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["work.assets/paste.png", "work.todomark"], first.Pushed.Order().ToArray());
        Assert.Equal(1, remote.Commits);

        var phone = NewDevice("phone", remote);
        var pulled = await phone.Engine.SyncAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, pulled.Pulled.Count);
        Assert.Equal("# Work\n[ ] Call Marc\n", phone.Read("work.todomark"));
        Assert.Equal(new byte[] { 1, 2, 3 }, phone.ReadBytes("work.assets/paste.png"));
    }

    [Fact]
    public async Task NothingChangedMakesNoCommit()
    {
        var remote = new MemoryProvider();
        var laptop = NewDevice("laptop", remote);
        laptop.Write("a.todomark", "[ ] one\n");
        await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);

        var again = await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);
        Assert.True(again.NothingToDo);
        Assert.True(again.RemoteUnchanged);
        Assert.Equal(1, remote.Commits);
    }

    [Fact]
    public async Task EditsOnTwoDevicesToDifferentLinesMerge()
    {
        var remote = new MemoryProvider();
        var (laptop, phone) = await TwoDevicesAsync(remote, "a.todomark", "[ ] one\n[ ] two\n[ ] three\n");

        phone.Write("a.todomark", "[x] one\n[ ] two\n[ ] three\n");
        await phone.Engine.SyncAsync(TestContext.Current.CancellationToken);
        laptop.Write("a.todomark", "[ ] one\n[ ] two\n[ ] three\n[ ] four\n");
        var result = await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["a.todomark"], result.Merged);
        Assert.Equal(0, result.Conflicts);
        Assert.Equal("[x] one\n[ ] two\n[ ] three\n[ ] four\n", laptop.Read("a.todomark"));
        await phone.Engine.SyncAsync(TestContext.Current.CancellationToken);
        Assert.Equal("[x] one\n[ ] two\n[ ] three\n[ ] four\n", phone.Read("a.todomark"));
    }

    [Fact]
    public async Task TheSameLineChangedTwiceKeepsBothAndTagsThisDevice()
    {
        var remote = new MemoryProvider();
        var (laptop, phone) = await TwoDevicesAsync(remote, "a.todomark", "[ ] call Marc\n");

        phone.Write("a.todomark", "[ ] call Marc today\n");
        await phone.Engine.SyncAsync(TestContext.Current.CancellationToken);
        laptop.Write("a.todomark", "[ ] call Marc at 3\n");
        var result = await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Conflicts);
        Assert.Equal("[ ] call Marc today\n[ ] call Marc at 3 @conflict=laptop\n", laptop.Read("a.todomark"));
    }

    [Fact]
    public async Task NewTasksOnBothDevicesAreBothKeptWithoutConflict()
    {
        var remote = new MemoryProvider();
        var (laptop, phone) = await TwoDevicesAsync(remote, "a.todomark", "# Inbox\n");

        phone.Write("a.todomark", "# Inbox\n[ ] milk\n");
        await phone.Engine.SyncAsync(TestContext.Current.CancellationToken);
        laptop.Write("a.todomark", "# Inbox\n[ ] report\n");
        var result = await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, result.Conflicts);
        Assert.Equal("# Inbox\n[ ] milk\n[ ] report\n", laptop.Read("a.todomark"));
    }

    [Fact]
    public async Task ASheetDeletedElsewhereGoesToTheRecycleFolder()
    {
        var remote = new MemoryProvider();
        var (laptop, phone) = await TwoDevicesAsync(remote, "old.todomark", "[ ] x\n");

        phone.Delete("old.todomark");
        await phone.Engine.SyncAsync(TestContext.Current.CancellationToken);
        var result = await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["old.todomark"], result.Removed);
        Assert.False(laptop.Exists("old.todomark"));
        Assert.Single(Directory.GetFiles(laptop.Recycle, "old.todomark", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task AnEditBeatsADeleteOnTheOtherDevice()
    {
        var remote = new MemoryProvider();
        var (laptop, phone) = await TwoDevicesAsync(remote, "a.todomark", "[ ] x\n");

        phone.Delete("a.todomark");
        await phone.Engine.SyncAsync(TestContext.Current.CancellationToken);
        laptop.Write("a.todomark", "[ ] x\n[ ] y\n");
        await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);
        await phone.Engine.SyncAsync(TestContext.Current.CancellationToken);

        Assert.Equal("[ ] x\n[ ] y\n", phone.Read("a.todomark"));
    }

    [Fact]
    public async Task AnImageChangedOnBothKeepsTheirsAndACopyOfOurs()
    {
        var remote = new MemoryProvider();
        var (laptop, phone) = await TwoDevicesAsync(remote, "a.assets/p.png", [1]);

        phone.Write("a.assets/p.png", [2]);
        await phone.Engine.SyncAsync(TestContext.Current.CancellationToken);
        laptop.Write("a.assets/p.png", [3]);
        var result = await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Conflicts);
        Assert.Equal(new byte[] { 2 }, laptop.ReadBytes("a.assets/p.png"));
        Assert.Equal(new byte[] { 3 }, laptop.ReadBytes("a.assets/p (conflict laptop).png"));
        await phone.Engine.SyncAsync(TestContext.Current.CancellationToken);
        Assert.Equal(new byte[] { 3 }, phone.ReadBytes("a.assets/p (conflict laptop).png"));
    }

    [Fact]
    public async Task AnotherDeviceSyncingFirstIsMergedAndRetried()
    {
        var remote = new MemoryProvider();
        var (laptop, phone) = await TwoDevicesAsync(remote, "a.todomark", "[ ] one\n[ ] two\n");

        laptop.Write("a.todomark", "[ ] one\n[ ] two\n[ ] three\n");
        // The phone commits between the laptop's listing and its commit.
        remote.BeforeNextCommit = () =>
        {
            phone.Write("a.todomark", "[x] one\n[ ] two\n");
            phone.Engine.SyncAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult();
        };
        await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);

        Assert.Equal("[x] one\n[ ] two\n[ ] three\n", laptop.Read("a.todomark"));
        Assert.Equal("[x] one\n[ ] two\n[ ] three\n", remote.Text("a.todomark"));
    }

    [Fact]
    public async Task OnlyChangedFilesAreReadAgain()
    {
        var remote = new MemoryProvider();
        var laptop = NewDevice("laptop", remote);
        laptop.Write("a.todomark", "[ ] one\n");
        laptop.Write("b.todomark", "[ ] two\n");
        await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);

        laptop.Folder.Reads.Clear();
        laptop.Write("b.todomark", "[ ] two!\n");
        await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["b.todomark"], laptop.Folder.Reads.Distinct().ToArray());
    }

    [Fact]
    public async Task MovingToAnotherProviderUploadsEverythingAndKeepsTheOldLibrary()
    {
        var github = new MemoryProvider("github", "me/tasks");
        var laptop = NewDevice("laptop", github);
        laptop.Write("a.todomark", "[ ] one\n");
        laptop.Write("a.assets/p.png", [7]);
        await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);

        var dropbox = new MemoryProvider("dropbox", "/Todomark");
        dropbox.Seed("from-dropbox.todomark", "[ ] already there\n");
        var result = await SyncMigration.MoveAsync(laptop.Engine, dropbox, laptop.Folder, laptop.Store, "laptop", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(["a.assets/p.png", "a.todomark"], result.Pushed.Order().ToArray());
        Assert.Equal(["from-dropbox.todomark"], result.Pulled);
        Assert.Equal("[ ] one\n", dropbox.Text("a.todomark"));
        Assert.Equal("[ ] one\n", github.Text("a.todomark"));

        // From now on, the laptop syncs with the new provider only.
        var engine = new SyncEngine(dropbox, laptop.Folder, laptop.Store, "laptop");
        Assert.True((await engine.SyncAsync(TestContext.Current.CancellationToken)).NothingToDo);
    }

    [Fact]
    public async Task ChangingTheLibraryStartsAFirstSyncInsteadOfDeleting()
    {
        var first = new MemoryProvider("github", "me/tasks");
        var laptop = NewDevice("laptop", first);
        laptop.Write("a.todomark", "[ ] one\n");
        await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);

        var second = new MemoryProvider("github", "me/other");
        var engine = new SyncEngine(second, laptop.Folder, laptop.Store, "laptop");
        var result = await engine.SyncAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["a.todomark"], result.Pushed);
        Assert.True(laptop.Exists("a.todomark"));
    }

    [Fact]
    public void APathOutsideTheLibraryIsRefused()
    {
        var folder = new LocalLibraryFolder(Path.Combine(root, "lib"), Path.Combine(root, "recycle"));
        Assert.Throws<SyncException>(() => folder.WriteAsync("../evil.todomark", [1], CancellationToken.None).GetAwaiter().GetResult());
    }

    [Theory]
    [InlineData("work.todomark", true)]
    [InlineData("sub/work.md", true)]
    [InlineData("work.assets/paste.png", true)]
    [InlineData("work.docx", false)]
    [InlineData(".git/config", false)]
    [InlineData("a/.todomark-library", false)]
    public void WhichFilesAreSynced(string path, bool synced) => Assert.Equal(synced, SyncPaths.IsSynced(path));

    [Fact]
    public void MergeKeepsWindowsLineEndingsAndTheBom()
    {
        var bom = Encoding.UTF8.GetPreamble();
        byte[] baseText = [.. bom, .. Encoding.UTF8.GetBytes("a\r\nb\r\n")];
        byte[] local = [.. bom, .. Encoding.UTF8.GetBytes("a!\r\nb\r\n")];
        var remote = Encoding.UTF8.GetBytes("a\nb!\n");

        var merged = TextMerge.Merge(baseText, local, remote, "laptop");
        Assert.Equal([.. bom, .. Encoding.UTF8.GetBytes("a!\r\nb!\r\n")], merged.Content);
    }

    [Fact]
    public async Task ALibraryThatEmptiedOnTheProviderRemovesNothingHere()
    {
        var remote = new MemoryProvider();
        var laptop = NewDevice("laptop", remote);
        laptop.Write("a.todomark", "[ ] one\n");
        await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);

        remote.Wipe();
        await Assert.ThrowsAsync<SyncException>(() => laptop.Engine.SyncAsync(TestContext.Current.CancellationToken));
        Assert.Equal("[ ] one\n", laptop.Read("a.todomark"));
    }

    [Fact]
    public async Task AnotherLibraryFolderStartsAfreshInsteadOfDeletingTheRemote()
    {
        var remote = new MemoryProvider();
        var store = new FileSyncStateStore(Path.Combine(root, "state"));
        var first = Path.Combine(root, "first");
        var second = Path.Combine(root, "second");
        Directory.CreateDirectory(first);
        Directory.CreateDirectory(second);
        File.WriteAllText(Path.Combine(first, "a.todomark"), "[ ] one\n");
        await new SyncEngine(remote, new LocalLibraryFolder(first, Path.Combine(root, "recycle")), store, "laptop") { LibraryKey = first }.SyncAsync(TestContext.Current.CancellationToken);

        await new SyncEngine(remote, new LocalLibraryFolder(second, Path.Combine(root, "recycle")), store, "laptop") { LibraryKey = second }.SyncAsync(TestContext.Current.CancellationToken);

        Assert.True(remote.Has("a.todomark"));
        Assert.Equal("[ ] one\n", File.ReadAllText(Path.Combine(second, "a.todomark")));
    }

    [Fact]
    public async Task ADamagedStateFileIsAFirstSyncNotAnError()
    {
        var remote = new MemoryProvider();
        var laptop = NewDevice("laptop", remote);
        laptop.Write("a.todomark", "[ ] one\n");
        await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);
        File.WriteAllText(Path.Combine(root, "laptop", "state", "state.json"), "{ half a fi");

        await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);
        Assert.Equal("[ ] one\n", laptop.Read("a.todomark"));
        Assert.Equal("[ ] one\n", remote.Text("a.todomark"));
    }

    [Fact]
    public void ASettingNeverTakesAConflictTagAndRepeatedLinesAreKept()
    {
        var setting = TextMerge.Merge(Encoding.UTF8.GetBytes("set lanes = state\n"), Encoding.UTF8.GetBytes("set lanes = section\n"), Encoding.UTF8.GetBytes("set lanes = category\n"), "laptop");
        Assert.DoesNotContain("@conflict", Encoding.UTF8.GetString(setting.Content), StringComparison.Ordinal);

        var encrypt = TextMerge.Merge(Encoding.UTF8.GetBytes("set sync-encrypt = off\n"), Encoding.UTF8.GetBytes("set sync-encrypt = default\n"), Encoding.UTF8.GetBytes("set sync-encrypt = on\n"), "laptop");
        Assert.Equal("set sync-encrypt = on\n", Encoding.UTF8.GetString(encrypt.Content));

        var repeated = TextMerge.Merge([], Encoding.UTF8.GetBytes("[ ] call\n[ ] call\n"), Encoding.UTF8.GetBytes("[ ] call\n"), "laptop");
        Assert.Equal("[ ] call\n[ ] call\n", Encoding.UTF8.GetString(repeated.Content));
    }

    private async Task<(Device Laptop, Device Phone)> TwoDevicesAsync(MemoryProvider remote, string path, string text) =>
        await TwoDevicesAsync(remote, path, Encoding.UTF8.GetBytes(text));

    private async Task<(Device Laptop, Device Phone)> TwoDevicesAsync(MemoryProvider remote, string path, byte[] content)
    {
        var laptop = NewDevice("laptop", remote);
        laptop.Write(path, content);
        await laptop.Engine.SyncAsync(TestContext.Current.CancellationToken);
        var phone = NewDevice("phone", remote);
        await phone.Engine.SyncAsync(TestContext.Current.CancellationToken);
        return (laptop, phone);
    }

    private Device NewDevice(string name, MemoryProvider remote) => new(Path.Combine(root, name), name, remote);

    private sealed class Device
    {
        private static long clock = DateTime.UtcNow.Ticks;

        public Device(string folder, string name, ISyncProvider provider)
        {
            Library = Path.Combine(folder, "library");
            Recycle = Path.Combine(folder, "recycle");
            Directory.CreateDirectory(Library);
            Folder = new CountingFolder(new LocalLibraryFolder(Library, Recycle));
            Store = new FileSyncStateStore(Path.Combine(folder, "state"));
            Engine = new SyncEngine(provider, Folder, Store, name);
        }

        public string Library { get; }

        public string Recycle { get; }

        public CountingFolder Folder { get; }

        public FileSyncStateStore Store { get; }

        public SyncEngine Engine { get; }

        public void Write(string path, string text) => Write(path, Encoding.UTF8.GetBytes(text));

        public void Write(string path, byte[] content)
        {
            var full = Full(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, content);
            // A distinct time per write, as two saves within the file system's resolution would otherwise look alike.
            File.SetLastWriteTimeUtc(full, new DateTime(Interlocked.Add(ref clock, TimeSpan.TicksPerSecond), DateTimeKind.Utc));
        }

        public void Delete(string path) => File.Delete(Full(path));

        public bool Exists(string path) => File.Exists(Full(path));

        public string Read(string path) => File.ReadAllText(Full(path));

        public byte[] ReadBytes(string path) => File.ReadAllBytes(Full(path));

        private string Full(string path) => Path.Combine(Library, path.Replace('/', Path.DirectorySeparatorChar));
    }

    internal sealed class CountingFolder : ILibraryFolder
    {
        private readonly ILibraryFolder inner;

        public CountingFolder(ILibraryFolder inner) => this.inner = inner;

        public List<string> Reads { get; } = [];

        public IReadOnlyList<LocalEntry> List() => inner.List();

        public Task<byte[]> ReadAsync(string path, CancellationToken cancellationToken)
        {
            Reads.Add(path);
            return inner.ReadAsync(path, cancellationToken);
        }

        public Task WriteAsync(string path, byte[] content, CancellationToken cancellationToken) => inner.WriteAsync(path, content, cancellationToken);

        public Task RemoveAsync(string path, CancellationToken cancellationToken) => inner.RemoveAsync(path, cancellationToken);
    }
}

// A provider in memory with git's rules: numbered revisions, one atomic commit, refused when the base is stale.
internal sealed class MemoryProvider : ISyncProvider
{
    private readonly Dictionary<string, byte[]> files = new(StringComparer.Ordinal);
    private int revision;
    private int version;

    public MemoryProvider(string id = "memory", string account = "test")
    {
        ProviderId = id;
        AccountKey = account;
    }

    public string ProviderId { get; }

    public string AccountKey { get; }

    public SyncCapabilities Capabilities { get; set; } = SyncCapabilities.AtomicCommit | SyncCapabilities.BinaryFiles;

    public int Commits { get; private set; }

    public Action? BeforeNextCommit { get; set; }

    private readonly Dictionary<string, string> versions = new(StringComparer.Ordinal);

    public string Text(string path) => Encoding.UTF8.GetString(files[path]);

    public bool Has(string path) => files.ContainsKey(path);

    // As GitHub answers for a branch it lost: nothing at all.
    public void Wipe()
    {
        files.Clear();
        versions.Clear();
        revision = 0;
    }

    public string LastMessage { get; private set; } = "";

    public void Seed(string path, string text)
    {
        files[path] = Encoding.UTF8.GetBytes(text);
        versions[path] = "v" + ++version;
        revision++;
    }

    public Task<RemoteSnapshot?> GetSnapshotAsync(string? knownRevision, CancellationToken cancellationToken)
    {
        var current = revision == 0 ? null : "r" + revision;
        if (current is not null && current == knownRevision)
        {
            return Task.FromResult<RemoteSnapshot?>(null);
        }

        var entries = files.Select(f => new RemoteEntry(f.Key, versions[f.Key], f.Value.Length)).ToList();
        return Task.FromResult<RemoteSnapshot?>(new RemoteSnapshot(current, entries));
    }

    public Task<byte[]> ReadAsync(RemoteEntry entry, CancellationToken cancellationToken) => Task.FromResult(files[entry.Path]);

    public Task<CommitResult> CommitAsync(string? baseRevision, IReadOnlyList<SyncChange> changes, string message, CancellationToken cancellationToken)
    {
        var hook = BeforeNextCommit;
        BeforeNextCommit = null;
        hook?.Invoke();

        var current = revision == 0 ? null : "r" + revision;
        if (baseRevision != current)
        {
            throw new SyncConflictException("stale");
        }

        var written = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var change in changes)
        {
            if (change.Content is null)
            {
                files.Remove(change.Path);
                versions.Remove(change.Path);
            }
            else
            {
                files[change.Path] = change.Content;
                versions[change.Path] = written[change.Path] = "v" + ++version;
            }
        }

        LastMessage = message;
        revision++;
        Commits++;
        return Task.FromResult(new CommitResult("r" + revision, written));
    }
}
