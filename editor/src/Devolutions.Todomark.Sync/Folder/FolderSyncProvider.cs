namespace Devolutions.Todomark.Sync.Folder;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// A folder as the library: one that OneDrive, Dropbox, Google Drive, iCloud or a network share already keeps in step.
// No account and no app to register: that client moves the files, this provider only copies them in and out. It has
// no history (the client may keep its own) and no all-or-nothing commit: a sync stopped half-way is finished by the
// next one, since every file is compared on its own.
public sealed class FolderSyncProvider : ISyncProvider
{
    public const string Id = "folder";

    private readonly LocalLibraryFolder folder;

    public FolderSyncProvider(string path)
    {
        var full = Path.GetFullPath(path);
        // Removed sheets go to a hidden folder inside it, which every device ignores.
        folder = new LocalLibraryFolder(full, Path.Combine(full, ".todomark-removed"));
    }

    public static SyncProviderDescriptor Descriptor { get; } = new(
        Id,
        "Folder",
        SyncCapabilities.BinaryFiles,
        ["path"],
        [],
        context => new FolderSyncProvider(context.Settings.Option("path") ?? throw new SyncException("No folder is chosen.")));

    public string ProviderId => Id;

    public string AccountKey => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? folder.Root.ToLowerInvariant() : folder.Root;

    public SyncCapabilities Capabilities => Descriptor.Capabilities;

    public string Root => folder.Root;

    public Task<RemoteSnapshot?> GetSnapshotAsync(string? knownRevision, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(folder.Root))
        {
            // A drive not plugged in, or a client not signed in: reading it as empty would remove every sheet.
            throw new SyncException($"The folder {folder.Root} can't be reached.");
        }

        var entries = List();
        var revision = Revision(entries);
        return Task.FromResult<RemoteSnapshot?>(revision == knownRevision ? null : new RemoteSnapshot(revision, entries));
    }

    public Task<byte[]> ReadAsync(RemoteEntry entry, CancellationToken cancellationToken) => folder.ReadAsync(entry.Path, cancellationToken);

    public async Task<CommitResult> CommitAsync(string? baseRevision, IReadOnlyList<SyncChange> changes, string message, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(folder.Root))
        {
            Directory.CreateDirectory(folder.Root);
        }

        // Another device's client wrote in between: merge that first, like a moved git branch.
        var before = List();
        var current = Revision(before);
        if (current != baseRevision)
        {
            throw new SyncConflictException("The folder changed since it was read.");
        }

        foreach (var change in changes)
        {
            if (change.Content is null && change.Purge)
            {
                // Deleted outright: the recycle folder is shared, and this copy is readable.
                var full = Path.GetFullPath(Path.Combine(folder.Root, change.Path));
                if (full.StartsWith(Path.GetFullPath(folder.Root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(full))
                {
                    File.Delete(full);
                }
            }
            else if (change.Content is null)
            {
                await folder.RemoveAsync(change.Path, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await folder.WriteAsync(change.Path, change.Content, cancellationToken).ConfigureAwait(false);
            }
        }

        // The folder is a library now, even once every sheet is removed: other devices then see it emptied on purpose.
        File.WriteAllText(Path.Combine(folder.Root, Marker), "Todomark library\n");
        var after = List();
        var versions = after.Where(e => changes.Any(c => c.Content is not null && c.Path == e.Path)).ToDictionary(e => e.Path, e => e.Version, StringComparer.Ordinal);
        return new CommitResult(Revision(after), versions);
    }

    private List<RemoteEntry> List()
    {
        var entries = folder.List().Select(e => new RemoteEntry(e.Path, $"{e.Size}-{e.LastWriteUtc.Ticks}", e.Size)).ToList();

        // The one hidden file a provider has to show: an encrypted library's key file.
        var key = new FileInfo(Path.Combine(folder.Root, Encryption.EncryptedSyncProvider.KeyFile));
        if (key.Exists)
        {
            entries.Add(new RemoteEntry(Encryption.EncryptedSyncProvider.KeyFile, $"{key.Length}-{key.LastWriteTimeUtc.Ticks}", key.Length));
        }

        return entries.OrderBy(e => e.Path, StringComparer.Ordinal).ToList();
    }

    // Written by the first commit: a library emptied on purpose, unlike a folder never used or not reachable.
    public const string Marker = ".todomark-library";

    // Null for a folder no device synced to yet; an initialized one has a value even when empty.
    private string? Revision(List<RemoteEntry> entries) =>
        entries.Count > 0 ? Fingerprint(entries) : File.Exists(Path.Combine(folder.Root, Marker)) ? "empty" : null;

    // The folder's whole listing in one value: any file added, removed or rewritten changes it.
    private static string Fingerprint(List<RemoteEntry> entries)
    {
        var text = new StringBuilder();
        foreach (var entry in entries)
        {
            text.Append(entry.Path).Append('\n').Append(entry.Version).Append('\n');
        }

        return SyncPaths.Hash(Encoding.UTF8.GetBytes(text.ToString()));
    }
}
