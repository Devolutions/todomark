namespace Devolutions.Todomark.Tests;

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Devolutions.Todomark.Sync;
using Devolutions.Todomark.Sync.Encryption;
using Devolutions.Todomark.Sync.Folder;

public sealed class SyncFilesAndEncryptionTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "todomark-syncfiles-" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ImagesAnywhereAndLinkedDocumentsTravelOtherFilesStay()
    {
        var shared = Shared();
        var (laptop, engine) = Device("laptop", shared);
        Write(laptop, "work.todomark", "[ ] Sign [[docs/contract.pdf|the contract]]\n[ ] See [[shot.png]]\n");
        Write(laptop, "docs/contract.pdf", "%PDF");
        Write(laptop, "shot.png", "png");
        Write(laptop, "pictures/elsewhere.jpg", "jpg");
        Write(laptop, "docs/unlinked.docx", "docx");
        Write(laptop, "setup.exe", "exe");

        var result = await engine.SyncAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["docs/contract.pdf", "pictures/elsewhere.jpg", "shot.png", "work.todomark"], result.Pushed.Order().ToArray());
        Assert.False(File.Exists(Path.Combine(shared, "docs", "unlinked.docx")));
        Assert.False(File.Exists(Path.Combine(shared, "setup.exe")));

        // Another device gets the linked document even though nothing there links to it yet.
        var (phone, phoneEngine) = Device("phone", shared);
        await phoneEngine.SyncAsync(TestContext.Current.CancellationToken);
        Assert.Equal("%PDF", File.ReadAllText(Path.Combine(phone, "docs", "contract.pdf")));

        // Linking it later brings the other document along.
        Write(laptop, "work.todomark", "[ ] Sign [[docs/contract.pdf]]\n[ ] Read [[docs/unlinked.docx]]\n");
        await engine.SyncAsync(TestContext.Current.CancellationToken);
        Assert.True(File.Exists(Path.Combine(shared, "docs", "unlinked.docx")));
    }

    [Theory]
    [InlineData("work.todomark", "[[a.pdf]]", "a.pdf")]
    [InlineData("sub/work.todomark", "[[../docs/a b.pdf|shown]]", "docs/a b.pdf")]
    [InlineData("sub/work.todomark", "[[files/a%20b.pdf#page]]", "sub/files/a b.pdf")]
    public void LinksAreReadRelativeToTheSheet(string sheet, string text, string expected) =>
        Assert.Equal([expected], SyncPaths.Links(sheet, text).ToArray());

    [Theory]
    [InlineData("[[https://example.com/a.pdf]]")]
    [InlineData("[[../../outside.pdf]]")]
    [InlineData("[[C:/Users/me/a.pdf]]")]
    public void LinksOutsideTheLibraryAreIgnored(string text) => Assert.Empty(SyncPaths.Links("work.todomark", text));

    [Fact]
    public void Argon2idMatchesTheReferenceImplementation()
    {
        // phc-winner-argon2 test vector: argon2id, version 0x13, t=2, m=64 MiB, p=1, "password", "somesalt".
        var hash = EncryptedSyncProvider.Argon2id(Encoding.UTF8.GetBytes("password"), Encoding.UTF8.GetBytes("somesalt"), 65536, 2, 1);
        Assert.Equal("09316115d5cf24ed5a15a31a3ba326e5cf32edc24702987c02b6566f61913cf7", Convert.ToHexStringLower(hash));
    }

    [Fact]
    public async Task OnlySheetsMarkedEncryptedLeaveAsCiphertext()
    {
        var shared = Shared();
        var (laptop, engine) = Device("laptop", shared, Passphrase);
        Write(laptop, "Groceries.todomark", "[ ] Milk\n");
        Write(laptop, "Secret plans.todomark", "---\nset sync-encrypt = on\n---\n[ ] Buy the island [[contract.pdf]]\n");
        Write(laptop, "Secret plans.assets/map.png", "png");
        Write(laptop, "contract.pdf", "%PDF island");

        await engine.SyncAsync(TestContext.Current.CancellationToken);

        var files = Stored(shared);
        Assert.Contains("Groceries.todomark", files);
        Assert.Contains(EncryptedSyncProvider.KeyFile, files);
        Assert.Equal(3, files.Count(f => f.EndsWith(".tmenc", StringComparison.Ordinal)));
        Assert.DoesNotContain(files, f => f.Contains("Secret", StringComparison.Ordinal) || f.Contains("contract", StringComparison.Ordinal) || f.Contains("map", StringComparison.Ordinal));
        Assert.All(files.Where(f => f != "Groceries.todomark"), f => Assert.DoesNotContain("island", File.ReadAllText(Path.Combine(shared, f)), StringComparison.Ordinal));

        // The key file says how it was made, so another version can read it.
        var key = File.ReadAllText(Path.Combine(shared, EncryptedSyncProvider.KeyFile));
        Assert.Contains("\"kdf\":\"argon2id\"", key, StringComparison.Ordinal);
        Assert.Contains("\"memory\":65536", key, StringComparison.Ordinal);

        var (phone, phoneEngine) = Device("phone", shared, Passphrase);
        await phoneEngine.SyncAsync(TestContext.Current.CancellationToken);
        Assert.Equal("[ ] Milk\n", File.ReadAllText(Path.Combine(phone, "Groceries.todomark")));
        Assert.Contains("Buy the island", File.ReadAllText(Path.Combine(phone, "Secret plans.todomark")), StringComparison.Ordinal);
        Assert.Equal("%PDF island", File.ReadAllText(Path.Combine(phone, "contract.pdf")));

        // Merges work the same through encryption.
        Write(phone, "Secret plans.todomark", "---\nset sync-encrypt = on\n---\n[x] Buy the island [[contract.pdf]]\n");
        await phoneEngine.SyncAsync(TestContext.Current.CancellationToken);
        Write(laptop, "Secret plans.todomark", "---\nset sync-encrypt = on\n---\n[ ] Buy the island [[contract.pdf]]\n[ ] Build a lair\n");
        await engine.SyncAsync(TestContext.Current.CancellationToken);
        Assert.Equal("---\nset sync-encrypt = on\n---\n[x] Buy the island [[contract.pdf]]\n[ ] Build a lair\n", File.ReadAllText(Path.Combine(laptop, "Secret plans.todomark")));
    }

    [Fact]
    public async Task EncryptingEverySheetLetsOneStayReadable()
    {
        var shared = Shared();
        var (laptop, engine) = Device("laptop", shared, Passphrase, encryptByDefault: true);
        Write(laptop, "private.todomark", "[ ] Diary\n");
        Write(laptop, "agent.todomark", "---\nset sync-encrypt = off\n---\n[ ] Triage issues\n");
        await engine.SyncAsync(TestContext.Current.CancellationToken);

        var files = Stored(shared);
        Assert.Contains("agent.todomark", files);
        Assert.DoesNotContain("private.todomark", files);
        Assert.Single(files, f => f.EndsWith(".tmenc", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ADeviceWithoutTheEncryptEverythingDefaultNeverSendsAStoredEncryptedSheetBackReadable()
    {
        var shared = Shared();
        var (laptop, engine) = Device("laptop", shared, Passphrase, encryptByDefault: true);
        Write(laptop, "private.todomark", "[ ] Diary\n");
        await engine.SyncAsync(TestContext.Current.CancellationToken);

        // A phone set up with the passphrase but not the library's default: it reads the sheet, edits it, syncs.
        var (phone, phoneEngine) = Device("phone", shared, Passphrase);
        await phoneEngine.SyncAsync(TestContext.Current.CancellationToken);
        await phoneEngine.SyncAsync(TestContext.Current.CancellationToken);
        Write(phone, "private.todomark", "[x] Diary\n");
        await phoneEngine.SyncAsync(TestContext.Current.CancellationToken);

        var files = Stored(shared);
        Assert.DoesNotContain("private.todomark", files);
        Assert.All(files, f => Assert.DoesNotContain("Diary", File.ReadAllText(Path.Combine(shared, f)), StringComparison.Ordinal));
        await engine.SyncAsync(TestContext.Current.CancellationToken);
        Assert.Equal("[x] Diary\n", File.ReadAllText(Path.Combine(laptop, "private.todomark")));

        // Its own sheet saying so still makes it readable.
        Write(phone, "private.todomark", "---\nset sync-encrypt = off\n---\n[x] Diary\n");
        await phoneEngine.SyncAsync(TestContext.Current.CancellationToken);
        Assert.Contains("private.todomark", Stored(shared));
    }

    [Fact]
    public async Task SwitchingASheetOnMovesItAndItsImagesAndWarnsAboutHistory()
    {
        var remote = new MemoryProvider { Capabilities = SyncCapabilities.AtomicCommit | SyncCapabilities.BinaryFiles | SyncCapabilities.History };
        var library = Path.Combine(root, "laptop", "library");
        Directory.CreateDirectory(library);
        var engine = new SyncEngine(new EncryptedSyncProvider(remote, Passphrase), new LocalLibraryFolder(library, Path.Combine(root, "laptop", "recycle")), new FileSyncStateStore(Path.Combine(root, "laptop", "state")), "laptop");
        Write(library, "work.todomark", "[ ] Salaries\n");
        Write(library, "work.assets/chart.png", "png");
        await engine.SyncAsync(TestContext.Current.CancellationToken);
        Assert.True(remote.Has("work.todomark"));

        Write(library, "work.todomark", "---\nset sync-encrypt = on\n---\n[ ] Salaries\n");
        var result = await engine.SyncAsync(TestContext.Current.CancellationToken);

        Assert.False(remote.Has("work.todomark"));
        Assert.False(remote.Has("work.assets/chart.png"));
        Assert.Equal(["work.assets/chart.png", "work.todomark"], result.StillReadableInHistory.Order().ToArray());
        Assert.DoesNotContain("work", remote.LastMessage, StringComparison.Ordinal);
        Assert.Contains("2 encrypted file(s)", remote.LastMessage, StringComparison.Ordinal);

        // And back: readable again, under its own name.
        Write(library, "work.todomark", "[ ] Salaries\n");
        await engine.SyncAsync(TestContext.Current.CancellationToken);
        Assert.True(remote.Has("work.todomark"));
        Assert.True(remote.Has("work.assets/chart.png"));
    }

    [Fact]
    public async Task WithoutAPassphraseAnEncryptedSheetWaitsAndIsNeverSentReadable()
    {
        var shared = Shared();
        var (laptop, engine) = Device("laptop", shared);
        Write(laptop, "open.todomark", "[ ] x\n");
        Write(laptop, "secret.todomark", "---\nset sync-encrypt = on\n---\n[ ] y\n");

        var result = await engine.SyncAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["secret.todomark"], result.NeedPassphrase);
        Assert.Equal(["open.todomark"], Stored(shared));
    }

    [Fact]
    public async Task AWrongPassphraseIsToldAndChangesNothing()
    {
        var shared = Shared();
        var (laptop, engine) = Device("laptop", shared, Passphrase);
        Write(laptop, "a.todomark", "---\nset sync-encrypt = on\n---\n[ ] x\n");
        await engine.SyncAsync(TestContext.Current.CancellationToken);
        var before = Stored(shared);

        var (phone, phoneEngine) = Device("phone", shared, "a different passphrase");
        Write(phone, "b.todomark", "[ ] y\n");
        await Assert.ThrowsAsync<SyncAuthException>(() => phoneEngine.SyncAsync(TestContext.Current.CancellationToken));
        Assert.Equal(before, Stored(shared));
    }

    [Fact]
    public void AKeyFileOutsideTheSafeRangeIsRefused()
    {
        var remote = new MemoryProvider();
        remote.Seed(EncryptedSyncProvider.KeyFile, """{"version":2,"kdf":"argon2id","memory":4194304,"passes":3,"lanes":4,"salt":"AAAAAAAAAAAAAAAAAAAAAA==","cipher":"aes-256-gcm","key":""}""");
        var provider = new EncryptedSyncProvider(remote, Passphrase);
        var error = Assert.ThrowsAsync<SyncException>(() => provider.GetSnapshotAsync(null, TestContext.Current.CancellationToken)).GetAwaiter().GetResult();
        Assert.Contains("safe range", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangingThePassphraseRewritesOnlyTheKeyFile()
    {
        var shared = Shared();
        var (laptop, engine) = Device("laptop", shared, Passphrase);
        Write(laptop, "a.todomark", "---\nset sync-encrypt = on\n---\n[ ] x\n");
        await engine.SyncAsync(TestContext.Current.CancellationToken);
        var sealedFile = Directory.GetFiles(shared, "*.tmenc").Single();
        var before = File.ReadAllBytes(sealedFile);
        var keyBefore = File.ReadAllText(Path.Combine(shared, EncryptedSyncProvider.KeyFile));

        Assert.True(await EncryptedSyncProvider.ChangePassphraseAsync(new FolderSyncProvider(shared), Passphrase, "an entirely new passphrase", "laptop: new passphrase", TestContext.Current.CancellationToken));

        Assert.Equal(before, File.ReadAllBytes(sealedFile));
        Assert.NotEqual(keyBefore, File.ReadAllText(Path.Combine(shared, EncryptedSyncProvider.KeyFile)));

        // The new one opens the sheets; the old one is told.
        var (phone, phoneEngine) = Device("phone", shared, "an entirely new passphrase");
        await phoneEngine.SyncAsync(TestContext.Current.CancellationToken);
        Assert.Contains("[ ] x", File.ReadAllText(Path.Combine(phone, "a.todomark")), StringComparison.Ordinal);
        var (_, oldEngine) = Device("tablet", shared, Passphrase);
        await Assert.ThrowsAsync<SyncAuthException>(() => oldEngine.SyncAsync(TestContext.Current.CancellationToken));

        // A wrong old passphrase changes nothing.
        Assert.False(await EncryptedSyncProvider.ChangePassphraseAsync(new FolderSyncProvider(shared), "not it", "x", "m", TestContext.Current.CancellationToken));
    }

    [Fact]
    public void AnUnknownSyncEncryptValueFailsClosed()
    {
        Assert.True(SyncSensitivity.Decide("on @conflict=laptop", encryptByDefault: false));
        Assert.True(SyncSensitivity.Decide("yes please", encryptByDefault: false));
        Assert.False(SyncSensitivity.Decide("default", encryptByDefault: false));
        Assert.False(SyncSensitivity.Decide(null, encryptByDefault: false));
    }

    [Fact]
    public async Task WithoutThePassphraseEncryptedSheetsStayHere()
    {
        var shared = Shared();
        var (laptop, engine) = Device("laptop", shared, Passphrase);
        Write(laptop, "secret.todomark", "---\nset sync-encrypt = on\n---\n[ ] y\n");
        await engine.SyncAsync(TestContext.Current.CancellationToken);

        File.WriteAllText(Path.Combine(shared, "other.todomark"), "[ ] z\n");
        // The passphrase is gone on this device (a profile restore): the files must not read as removed.
        var (_, plainEngine) = Device("laptop", shared);
        var result = await plainEngine.SyncAsync(TestContext.Current.CancellationToken);

        Assert.True(File.Exists(Path.Combine(laptop, "secret.todomark")));
        Assert.Contains("secret.todomark", result.NeedPassphrase);
        Assert.Single(Directory.GetFiles(shared, "*.tmenc"));
    }

    [Fact]
    public async Task ALostKeyFileIsNeverReplacedOverEncryptedSheets()
    {
        var shared = Shared();
        var (_, engine) = Device("laptop", shared, Passphrase);
        Write(Path.Combine(root, "laptop", "library"), "a.todomark", "---\nset sync-encrypt = on\n---\n[ ] x\n");
        await engine.SyncAsync(TestContext.Current.CancellationToken);
        File.Delete(Path.Combine(shared, EncryptedSyncProvider.KeyFile));

        var (phone, phoneEngine) = Device("phone", shared, Passphrase);
        Write(phone, "b.todomark", "---\nset sync-encrypt = on\n---\n[ ] y\n");
        await Assert.ThrowsAsync<SyncAuthException>(() => phoneEngine.SyncAsync(TestContext.Current.CancellationToken));
        Assert.False(File.Exists(Path.Combine(shared, EncryptedSyncProvider.KeyFile)));
    }

    [Fact]
    public async Task ALongPathKeepsEveryEncryptedNameShort()
    {
        var shared = Shared();
        var (laptop, engine) = Device("laptop", shared, Passphrase);
        var deep = string.Join("/", Enumerable.Repeat("a rather long folder name", 6)) + "/plans.todomark";
        Write(laptop, deep, "---\nset sync-encrypt = on\n---\n[ ] x\n");
        await engine.SyncAsync(TestContext.Current.CancellationToken);

        var stored = Directory.GetFiles(shared, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(shared, f)).Where(f => !f.StartsWith(".todomark", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(stored);
        Assert.All(stored.SelectMany(f => f.Split(Path.DirectorySeparatorChar)), part => Assert.True(part.Length <= 130, part));

        var (phone, phoneEngine) = Device("phone", shared, Passphrase);
        await phoneEngine.SyncAsync(TestContext.Current.CancellationToken);
        Assert.Contains("[ ] x", File.ReadAllText(Path.Combine(phone, deep)), StringComparison.Ordinal);
    }

    [Fact]
    public void AnEncryptedSheetTakesItsImagesFolderAndItsConflictCopies()
    {
        var sheets = new System.Collections.Generic.Dictionary<string, string> { ["plans.todomark"] = "---\nset sync-encrypt = on\nset images = pictures\n---\n[ ] x [[contract.pdf]]\n" };
        string[] paths = ["plans.todomark", "pictures/old.png", "contract.pdf", "contract (conflict laptop).pdf", "other.png"];
        var sensitive = SyncSensitivity.Compute(sheets, paths, encryptByDefault: false);
        Assert.Contains("pictures/old.png", sensitive);
        Assert.Contains("contract (conflict laptop).pdf", sensitive);
        Assert.DoesNotContain("other.png", sensitive);
    }

    [Fact]
    public async Task AMissingLibraryFolderIsAnErrorNotAnEmptyLibrary()
    {
        var shared = Shared();
        var (laptop, engine) = Device("laptop", shared);
        Write(laptop, "a.todomark", "[ ] x\n");
        await engine.SyncAsync(TestContext.Current.CancellationToken);
        Directory.Move(laptop, laptop + "-moved");

        await Assert.ThrowsAsync<SyncException>(() => engine.SyncAsync(TestContext.Current.CancellationToken));
        Assert.True(File.Exists(Path.Combine(shared, "a.todomark")));
    }

    private const string Passphrase = "correct horse battery staple";

    private static string[] Stored(string shared) =>
        Directory.GetFiles(shared, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(shared, f).Replace('\\', '/')).Where(f => !f.StartsWith(".todomark-removed", StringComparison.Ordinal) && f != FolderSyncProvider.Marker).Order(StringComparer.Ordinal).ToArray();

    private string Shared()
    {
        var shared = Path.Combine(root, "shared");
        Directory.CreateDirectory(shared);
        return shared;
    }

    private static void Write(string library, string path, string text)
    {
        var full = Path.Combine(library, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text, new UTF8Encoding(false));
    }

    private (string Library, SyncEngine Engine) Device(string name, string shared, string? passphrase = null, bool encryptByDefault = false)
    {
        var library = Path.Combine(root, name, "library");
        Directory.CreateDirectory(library);
        ISyncProvider provider = new FolderSyncProvider(shared);
        if (passphrase is not null)
        {
            provider = new EncryptedSyncProvider(provider, passphrase);
        }

        var engine = new SyncEngine(provider, new LocalLibraryFolder(library, Path.Combine(root, name, "recycle")), new FileSyncStateStore(Path.Combine(root, name, "state")), name) { EncryptByDefault = encryptByDefault };
        return (library, engine);
    }
}
