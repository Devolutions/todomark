namespace Devolutions.Todomark.Sync;

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

// A file of the library as the provider holds it. Version is the provider's own (a git blob SHA, a Dropbox rev, an
// ETag): the engine only compares it with the one it saw last time.
// Encrypted: stored as ciphertext on the provider (an encrypted sheet, or a file one links to).
public sealed record RemoteEntry(string Path, string Version, long Size, bool Encrypted = false);

// The whole library at one point. Revision is opaque (a commit SHA, a delta cursor); null means an empty library.
public sealed record RemoteSnapshot(string? Revision, IReadOnlyList<RemoteEntry> Entries);

// One file to write (Content set) or remove (Content null), path relative to the library, with '/' separators.
// Sensitive: the engine found it must be stored encrypted (a sheet with "set sync-encrypt = on", its images, the files it
// links to). A provider without SyncCapabilities.Encryption is never given one.
public sealed record SyncChange(string Path, byte[]? Content, bool Sensitive = false)
{
    // A removal that must not leave a copy behind (the readable form of a file now stored encrypted): a provider with
    // a recycle folder deletes it outright.
    public bool Purge { get; init; }
}

// What a commit left on the provider: its new revision and the version of every file it wrote.
public sealed record CommitResult(string Revision, IReadOnlyDictionary<string, string> Versions);

[Flags]
public enum SyncCapabilities
{
    None = 0,
    // All changes of a sync land together or not at all (a git commit). Without it a sync can stop half-way; the next
    // one finishes it, since every file is compared on its own.
    AtomicCommit = 1,
    // The provider keeps every version, so the app can show the history and restore one.
    History = 2,
    // Images and other binary files can be stored.
    BinaryFiles = 4,

    // Sensitive files are stored encrypted end to end (EncryptedSyncProvider around another provider).
    Encryption = 8,
}

// A place the library is kept: GitHub today, Google Drive, Dropbox or OneDrive later. A provider only moves files;
// comparing, merging and the local state are the engine's, so every provider behaves the same for the user.
public interface ISyncProvider
{
    // Stable id of the kind of provider ("github"), saved in the settings.
    string ProviderId { get; }

    // Which library on that provider ("owner/repo#branch:folder"). When it changes the engine starts over with a
    // first sync, which is also how a library moves from one provider to another.
    string AccountKey { get; }

    SyncCapabilities Capabilities { get; }

    // Null when the library has not changed since knownRevision: providers answer that cheaply (a 304), which is what
    // lets the app check often while the window is in front.
    Task<RemoteSnapshot?> GetSnapshotAsync(string? knownRevision, CancellationToken cancellationToken);

    Task<byte[]> ReadAsync(RemoteEntry entry, CancellationToken cancellationToken);

    // Writes the changes on top of baseRevision. Throws SyncConflictException when the library moved since then
    // (another device synced first): the engine pulls and tries again.
    Task<CommitResult> CommitAsync(string? baseRevision, IReadOnlyList<SyncChange> changes, string message, CancellationToken cancellationToken);
}

public class SyncException : Exception
{
    public SyncException(string message, Exception? inner = null) : base(message, inner) { }

    // Most of the library missing locally: the user is asked before removals go out.
    public bool ManyRemovals { get; init; }
}

// Another device wrote first.
public sealed class SyncConflictException : SyncException
{
    public SyncConflictException(string message) : base(message) { }
}

// The token is wrong, expired or has no access to the library: the user has to act.
public sealed class SyncAuthException : SyncException
{
    public SyncAuthException(string message) : base(message) { }
}

// Too many calls: try again after RetryAfter.
public sealed class SyncRateLimitException : SyncException
{
    public SyncRateLimitException(string message, DateTimeOffset retryAfter) : base(message) => RetryAfter = retryAfter;

    public DateTimeOffset RetryAfter { get; }
}
