namespace Devolutions.Todomark.Sync;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

public sealed record SyncResult(
    IReadOnlyList<string> Pushed,
    IReadOnlyList<string> Pulled,
    IReadOnlyList<string> Merged,
    IReadOnlyList<string> Removed,
    IReadOnlyList<string> Skipped,
    int Conflicts,
    bool RemoteUnchanged)
{
    // Sheets marked encrypted (and their files) that can't sync yet: no passphrase is set on this device.
    public IReadOnlyList<string> NeedPassphrase { get; init; } = [];

    // Files just switched to encrypted whose readable versions stay in the provider's history (GitHub keeps every
    // commit): only a fresh repository removes them.
    public IReadOnlyList<string> StillReadableInHistory { get; init; } = [];

    public bool NothingToDo => Pushed.Count == 0 && Pulled.Count == 0 && Removed.Count == 0;
}

// Compares the library folder with the provider, file by file, against what both agreed on last time:
// changed here only -> push; there only -> pull; both -> merge (text) or keep both (binary). Provider-neutral: the
// same engine runs on the desktop and on Android, with GitHub or any later provider.
public sealed class SyncEngine
{
    private const int MaxAttempts = 3;

    private readonly ISyncProvider provider;
    private readonly ILibraryFolder folder;
    private readonly ISyncStateStore store;
    private readonly string device;

    public SyncEngine(ISyncProvider provider, ILibraryFolder folder, ISyncStateStore store, string deviceName)
    {
        this.provider = provider;
        this.folder = folder;
        this.store = store;
        device = string.IsNullOrWhiteSpace(deviceName) ? "device" : deviceName.Trim();
    }

    public ISyncProvider Provider => provider;

    // The library's choice for sheets whose header doesn't say (set sync-encrypt = on or off).
    public bool EncryptByDefault { get; init; }

    // The local folder's identity (its full path): the state belongs to one folder, and another starts afresh.
    public string? LibraryKey { get; init; }

    // The user confirmed that most of the library was removed on purpose.
    public bool AllowManyRemovals { get; set; }

    // The file was saved (or created) after the listing this sync works from.
    private bool ChangedSince(string path, LocalEntry? seen) =>
        folder.Stat(path) is { } now && (seen is null || now.Size != seen.Size || now.LastWriteUtc != seen.LastWriteUtc);

    // Shared by every engine over the same state and folder, so two never sync at once.
    public SemaphoreSlim Gate { get; init; } = new(1, 1);

    public async Task<SyncResult> SyncAsync(CancellationToken cancellationToken = default)
    {
        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    return await SyncOnceAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (SyncConflictException) when (attempt < MaxAttempts)
                {
                    // Another device synced in between: pull its work and merge again.
                }
            }
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task<SyncResult> SyncOnceAsync(CancellationToken cancellationToken)
    {
        var state = store.Load();
        if (state.ProviderId != provider.ProviderId || state.AccountKey != provider.AccountKey)
        {
            // Another provider or library: a first sync, which merges both sides and loses nothing.
            store.Reset();
            state = new SyncState { ProviderId = provider.ProviderId, AccountKey = provider.AccountKey };
        }

        // Another local folder: what the state remembers isn't there, and would read as all deleted here.
        if (LibraryKey is not null && state.Library != LibraryKey)
        {
            if (state.Library is not null || state.Files.Count > 0)
            {
                store.Reset();
                state = new SyncState { ProviderId = provider.ProviderId, AccountKey = provider.AccountKey };
            }

            state.Library = LibraryKey;
        }

        var snapshot = await provider.GetSnapshotAsync(state.Revision, cancellationToken).ConfigureAwait(false);
        var remoteUnchanged = snapshot is null;
        snapshot ??= new RemoteSnapshot(state.Revision, state.Files.Select(f => new RemoteEntry(f.Key, f.Value.RemoteVersion, 0, f.Value.RemoteEncrypted)).ToList());

        // A library that was there and is now empty is far likelier lost access (a revoked token, a deleted branch)
        // than every file removed on purpose: nothing is removed here on that ground.
        if (snapshot.Revision is null && state.Revision is not null && state.Files.Count > 0)
        {
            throw new SyncException("The library on the provider is empty now. Nothing was removed here; if it was emptied on purpose, turn sync off and on again.");
        }

        // A document on the provider got there because a sheet links to it on some device: it comes down too.
        var remote = snapshot.Entries.Where(e => SyncPaths.IsSynced(e.Path) || SyncPaths.IsDocument(e.Path)).ToDictionary(e => e.Path, StringComparer.Ordinal);
        var local = await LocalAsync(state, remote, cancellationToken).ConfigureAwait(false);
        // Most of the library gone at once is far likelier a drive not mounted or a folder emptied by another app than
        // a choice: nothing is removed anywhere on that ground.
        var missing = state.Files.Keys.Count(k => !local.ContainsKey(k) && remote.ContainsKey(k));
        if (missing >= 5 && missing * 2 > state.Files.Count && !AllowManyRemovals)
        {
            throw new SyncException($"{missing} of the {state.Files.Count} synced files are missing from the library folder. Nothing was removed; if you removed them on purpose, sync again from Settings and confirm.") { ManyRemovals = true };
        }

        var paths = new SortedSet<string>(StringComparer.Ordinal);
        paths.UnionWith(remote.Keys);
        paths.UnionWith(local.Keys);
        paths.UnionWith(state.Files.Keys);

        var changes = new List<SyncChange>();
        var pushedText = new Dictionary<string, (byte[]? Before, byte[]? After)>(StringComparer.Ordinal);
        // The file state to record once the commit is in: path -> (content, local entry) or null to forget it.
        var agreed = new Dictionary<string, (byte[]? Content, RemoteEntry? Remote)>(StringComparer.Ordinal);
        var pulled = new List<string>();
        var merged = new List<string>();
        var removed = new List<string>();
        // A file saved while this sync ran was left for the next one.
        var deferred = false;
        var skipped = new List<string>();
        var needPassphrase = new List<string>();
        var canEncrypt = provider.Capabilities.HasFlag(SyncCapabilities.Encryption);
        var conflicts = 0;

        foreach (var path in paths)
        {
            state.Files.TryGetValue(path, out var known);
            local.TryGetValue(path, out var here);
            remote.TryGetValue(path, out var there);

            // Stored encrypted and not readable on this device (no passphrase): missing from the listing, not removed.
            if (there is null && known is { RemoteEncrypted: true } && !canEncrypt)
            {
                needPassphrase.Add(path);
                continue;
            }

            if (here is not null && here.Size > SyncPaths.MaxBytes(path))
            {
                skipped.Add(path);
                continue;
            }

            // The same cap for what comes down (a shared folder can hold anything); encryption adds a few bytes.
            if (there is not null && there.Size > SyncPaths.MaxBytes(path) + 64)
            {
                skipped.Add(path);
                continue;
            }

            byte[]? content = null;
            string? hash = null;
            if (here is not null)
            {
                if (known is not null && known.LocalSize == here.Size && known.LocalTicks == here.LastWriteUtc.Ticks)
                {
                    hash = known.LocalHash;
                }
                else
                {
                    content = await folder.ReadAsync(path, cancellationToken).ConfigureAwait(false);
                    hash = SyncPaths.Hash(content);
                }
            }

            var changedHere = hash != known?.LocalHash;
            var changedThere = there?.Version != known?.RemoteVersion;

            if (!changedHere && !changedThere)
            {
                if (here is null && there is null)
                {
                    agreed[path] = (null, null);
                }
                else if (known is not null && here is not null)
                {
                    known.LocalSize = here.Size;
                    known.LocalTicks = here.LastWriteUtc.Ticks;
                }

                continue;
            }

            if (changedHere && !changedThere)
            {
                if (here is null)
                {
                    if (there is not null)
                    {
                        changes.Add(new SyncChange(path, null));
                        pushedText[path] = (store.ReadBase(path), null);
                    }

                    agreed[path] = (null, null);
                }
                else
                {
                    content ??= await folder.ReadAsync(path, cancellationToken).ConfigureAwait(false);
                    changes.Add(new SyncChange(path, content));
                    pushedText[path] = (store.ReadBase(path), content);
                    agreed[path] = (content, null);
                }

                continue;
            }

            if (!changedHere || here is null)
            {
                // Changed there only, or removed here but changed there (the change wins).
                if (there is null)
                {
                    if (here is not null)
                    {
                        if (ChangedSince(path, here))
                        {
                            // Saved while this sync ran: kept, and the removal is settled next time.
                            deferred = true;
                            continue;
                        }

                        await folder.RemoveAsync(path, cancellationToken).ConfigureAwait(false);
                        removed.Add(path);
                    }

                    agreed[path] = (null, null);
                }
                else
                {
                    var incoming = await provider.ReadAsync(there, cancellationToken).ConfigureAwait(false);
                    if (ChangedSince(path, here))
                    {
                        // Saved while this sync ran: the next sync merges it instead of writing over it.
                        deferred = true;
                        continue;
                    }

                    await folder.WriteAsync(path, incoming, cancellationToken).ConfigureAwait(false);
                    pulled.Add(path);
                    agreed[path] = (incoming, there);
                }

                continue;
            }

            // Changed on both sides.
            content ??= await folder.ReadAsync(path, cancellationToken).ConfigureAwait(false);
            if (there is null)
            {
                // Removed there, changed here: the change wins.
                changes.Add(new SyncChange(path, content));
                pushedText[path] = (store.ReadBase(path), content);
                agreed[path] = (content, null);
                continue;
            }

            var theirs = await provider.ReadAsync(there, cancellationToken).ConfigureAwait(false);
            if (SyncPaths.Hash(theirs) == hash)
            {
                agreed[path] = (content, there);
                continue;
            }

            if (SyncPaths.IsText(path))
            {
                var baseContent = store.ReadBase(path);
                var result = TextMerge.Merge(baseContent, content, theirs, device);
                if (ChangedSince(path, here))
                {
                    deferred = true;
                    continue;
                }

                conflicts += result.Conflicts;
                await folder.WriteAsync(path, result.Content, cancellationToken).ConfigureAwait(false);
                changes.Add(new SyncChange(path, result.Content));
                pushedText[path] = (theirs, result.Content);
                merged.Add(path);
                agreed[path] = (result.Content, null);
            }
            else
            {
                if (ChangedSince(path, here))
                {
                    deferred = true;
                    continue;
                }

                // An image changed on both: theirs keeps the name, ours is kept beside it.
                // A name nobody uses yet: an earlier conflict copy the user hasn't settled is never written over.
                var copy = SyncPaths.ConflictCopy(path, device);
                for (var i = 2; local.ContainsKey(copy) || remote.ContainsKey(copy) || agreed.ContainsKey(copy) || folder.List().Any(e => e.Path == copy); i++)
                {
                    copy = SyncPaths.ConflictCopy(path, device + " " + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }

                await folder.WriteAsync(copy, content, cancellationToken).ConfigureAwait(false);
                await folder.WriteAsync(path, theirs, cancellationToken).ConfigureAwait(false);
                changes.Add(new SyncChange(copy, content));
                agreed[copy] = (content, null);
                agreed[path] = (theirs, there);
                pulled.Add(path);
                conflicts++;
            }
        }

        // Encryption follows the sheets, so it can only change when one changed (or the library's default did).
        var stillReadable = new List<string>();
        if (changes.Count > 0 || pulled.Count > 0 || agreed.Count > 0 || state.EncryptByDefault != EncryptByDefault)
        {
            await ApplySensitivityAsync(state, changes, agreed, remote, needPassphrase, stillReadable, cancellationToken).ConfigureAwait(false);
        }

        state.EncryptByDefault = EncryptByDefault;
        var revision = snapshot.Revision;
        IReadOnlyDictionary<string, string> versions = new Dictionary<string, string>();
        if (changes.Count > 0)
        {
            var commit = await provider.CommitAsync(snapshot.Revision, changes, Describe(changes, pushedText), cancellationToken).ConfigureAwait(false);
            revision = commit.Revision;
            versions = commit.Versions;
        }

        // Only now, with the provider holding everything: record what both sides agree on.
        var after = folder.List().ToDictionary(e => e.Path, StringComparer.Ordinal);
        foreach (var (path, (content, there)) in agreed)
        {
            if (content is null)
            {
                state.Files.Remove(path);
                store.DeleteBase(path);
                continue;
            }

            var version = versions.TryGetValue(path, out var written) ? written : there?.Version;
            var encrypted = changes.FirstOrDefault(c => c.Path == path) is { } sent ? sent.Sensitive : there?.Encrypted ?? false;
            if (version is null || !after.TryGetValue(path, out var entry))
            {
                state.Files.Remove(path);
                continue;
            }

            // Edited again while the commit was in flight: no size and time for it, so the next sync reads it again
            // instead of taking the newer file for the agreed one.
            var hash = SyncPaths.Hash(content);
            var stillAgreed = entry.Size == content.Length && SyncPaths.Hash(await folder.ReadAsync(path, cancellationToken).ConfigureAwait(false)) == hash;
            state.Files[path] = new SyncFileState
            {
                LocalHash = hash,
                RemoteVersion = version,
                RemoteEncrypted = encrypted,
                LocalSize = stillAgreed ? entry.Size : -1,
                LocalTicks = stillAgreed ? entry.LastWriteUtc.Ticks : 0,
            };

            if (SyncPaths.IsText(path))
            {
                store.WriteBase(path, content);
            }
        }

        // A file left for later: the next sync reads the whole remote again rather than trusting per-file versions, so the
        // edit it kept is merged with what changed there, never pushed over it.
        state.Revision = deferred ? null : revision;
        state.LastSync = DateTimeOffset.UtcNow;
        store.Save(state);

        var pushed = changes.Select(c => c.Path).ToList();
        return new SyncResult(pushed, pulled, merged, removed, skipped, conflicts, remoteUnchanged) { NeedPassphrase = needPassphrase, StillReadableInHistory = stillReadable };
    }

    // Marks what must leave encrypted, re-stores files whose form changed (a sheet switched on or off takes its images
    // and links along), and holds back sensitive files when this device has no passphrase: never sent readable.
    private async Task ApplySensitivityAsync(SyncState state, List<SyncChange> changes, Dictionary<string, (byte[]? Content, RemoteEntry? Remote)> agreed, Dictionary<string, RemoteEntry> remote, List<string> needPassphrase, List<string> stillReadable, CancellationToken cancellationToken)
    {
        var listed = folder.List();
        var sheets = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var sheet in listed.Where(e => SyncPaths.IsText(e.Path) && e.Size <= SyncPaths.MaxFileBytes))
        {
            // This sync's content, else the base copy of a sheet unchanged since the last one: no need to read it again.
            var known = agreed.TryGetValue(sheet.Path, out var now) ? now.Content
                : state.Files.TryGetValue(sheet.Path, out var last) && last.LocalSize == sheet.Size && last.LocalTicks == sheet.LastWriteUtc.Ticks ? store.ReadBase(sheet.Path)
                : null;
            sheets[sheet.Path] = Decode(known ?? await folder.ReadAsync(sheet.Path, cancellationToken).ConfigureAwait(false));
        }

        var sensitive = SyncSensitivity.Compute(sheets, listed.Select(e => e.Path), EncryptByDefault);
        var canEncrypt = provider.Capabilities.HasFlag(SyncCapabilities.Encryption);
        var history = provider.Capabilities.HasFlag(SyncCapabilities.History);

        // A file already stored encrypted stays encrypted unless a sheet here says why it may not be: its own
        // "sync-encrypt = off", or a "sync-encrypt = on" that was there at the last sync and is gone now. A device whose
        // library default differs (a phone set up without "encrypt every sheet") must never send it back readable.
        var before = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var path in sheets.Keys)
        {
            if (store.ReadBase(path) is { } previous)
            {
                before[path] = Decode(previous);
            }
        }

        var markedBefore = SyncSensitivity.Compute(before, listed.Select(e => e.Path), encryptByDefault: false);
        var markedOff = new HashSet<string>(sheets.Where(s => !SyncSensitivity.IsSensitive(s.Value, encryptByDefault: true)).Select(s => s.Key), StringComparer.Ordinal);
        bool Wanted(string path) => sensitive.Contains(path)
            || (remote.TryGetValue(path, out var stored) && stored.Encrypted && !markedBefore.Contains(path) && !markedOff.Contains(path));

        for (var i = 0; i < changes.Count; i++)
        {
            var change = changes[i];
            // A removal is sensitive when the file was stored encrypted: its name stays out of the history too.
            changes[i] = change with { Sensitive = change.Content is null ? remote.TryGetValue(change.Path, out var gone) && gone.Encrypted : Wanted(change.Path) };
        }

        // Unchanged files stored in the other form.
        var pending = new HashSet<string>(changes.Select(c => c.Path), StringComparer.Ordinal);
        foreach (var entry in listed)
        {
            // Only files both sides already agree on (in the state), and within the size cap: an unrelated file that
            // happens to share a name is never pushed over the other side's.
            if (pending.Contains(entry.Path) || !(state.Files.ContainsKey(entry.Path) || agreed.TryGetValue(entry.Path, out var now) && now.Content is not null) || entry.Size > SyncPaths.MaxBytes(entry.Path)
                || !remote.TryGetValue(entry.Path, out var there) || there.Encrypted == Wanted(entry.Path))
            {
                continue;
            }

            var content = await folder.ReadAsync(entry.Path, cancellationToken).ConfigureAwait(false);
            changes.Add(new SyncChange(entry.Path, content, Wanted(entry.Path)));
            agreed[entry.Path] = (content, null);
        }

        for (var i = changes.Count - 1; i >= 0; i--)
        {
            var change = changes[i];
            if (!change.Sensitive || change.Content is null)
            {
                continue;
            }

            if (!canEncrypt)
            {
                needPassphrase.Add(change.Path);
                changes.RemoveAt(i);
                agreed.Remove(change.Path);
            }
            else if (history && remote.TryGetValue(change.Path, out var there) && !there.Encrypted)
            {
                stillReadable.Add(change.Path);
            }
        }
    }

    // The local files that belong to the library. A document joins once a sheet links to it, and stays while it is known
    // to either side, so unlinking it later doesn't read as a deletion. Sheets are read for their links only when a
    // document nobody knows yet is in the folder.
    private async Task<Dictionary<string, LocalEntry>> LocalAsync(SyncState state, Dictionary<string, RemoteEntry> remote, CancellationToken cancellationToken)
    {
        var listed = folder.List();
        bool Known(string path) => state.Files.ContainsKey(path) || remote.ContainsKey(path);
        var linked = new HashSet<string>(StringComparer.Ordinal);
        if (listed.Any(e => SyncPaths.IsDocument(e.Path) && !Known(e.Path)))
        {
            foreach (var sheet in listed.Where(e => SyncPaths.IsText(e.Path) && e.Size <= SyncPaths.MaxFileBytes))
            {
                var text = Decode(await folder.ReadAsync(sheet.Path, cancellationToken).ConfigureAwait(false));
                linked.UnionWith(SyncPaths.Links(sheet.Path, text));
            }
        }

        return listed
            .Where(e => SyncPaths.IsSynced(e.Path) || (SyncPaths.IsDocument(e.Path) && (Known(e.Path) || linked.Contains(e.Path))))
            .ToDictionary(e => e.Path, StringComparer.Ordinal);
    }

    // A sheet as the editor reads it (UTF-8, UTF-16 with its mark, or the system code page): a UTF-16 sheet read as UTF-8
    // would hide its "set sync-encrypt = on" and go out readable.
    private static string Decode(byte[] bytes)
    {
        var (encoding, skip) = TodoFileStore.Detect(bytes);
        return encoding.GetString(bytes, skip, bytes.Length - skip);
    }

    // A commit message people can read in the history: "Laptop: work.todomark +2 -1, added work.assets/paste.png", and
    // "renamed plans.todomark to roadmap.todomark" for a file removed and added with the same (or nearly the same) text.
    private string Describe(List<SyncChange> changes, Dictionary<string, (byte[]? Before, byte[]? After)> text)
    {
        var parts = new List<string>();
        var hidden = 0;
        var renamed = new HashSet<SyncChange>();
        foreach (var gone in changes.Where(c => c.Content is null && !c.Sensitive))
        {
            if (!text.TryGetValue(gone.Path, out var old) || old.Before is null)
            {
                continue;
            }

            var match = changes.FirstOrDefault(c => c.Content is not null && !c.Sensitive && !renamed.Contains(c) && !(text.TryGetValue(c.Path, out var p) && p.Before is not null) && IsRename(old.Before, c.Content, c.Path));
            if (match is not null)
            {
                renamed.Add(gone);
                renamed.Add(match);
                var (added, removed) = SyncPaths.IsText(match.Path) ? CountLines(old.Before, match.Content!) : (0, 0);
                parts.Add(added + removed == 0 ? $"renamed {gone.Path} to {match.Path}" : $"renamed {gone.Path} to {match.Path} +{added} -{removed}");
            }
        }

        foreach (var change in changes.Where(c => !renamed.Contains(c)))
        {
            if (change.Sensitive)
            {
                // An encrypted file's name is part of what is kept secret.
                hidden++;
                continue;
            }

            text.TryGetValue(change.Path, out var pair);
            if (change.Content is null)
            {
                parts.Add("removed " + change.Path);
            }
            else if (pair.Before is null)
            {
                parts.Add("added " + change.Path);
            }
            else if (SyncPaths.IsText(change.Path))
            {
                var (added, gone) = CountLines(pair.Before, change.Content);
                parts.Add($"{change.Path} +{added} -{gone}");
            }
            else
            {
                parts.Add("updated " + change.Path);
            }
        }

        if (hidden > 0)
        {
            parts.Add($"{hidden} encrypted file(s)");
        }

        var summary = parts.Count <= 4 ? string.Join(", ", parts) : string.Join(", ", parts.Take(3)) + $" and {parts.Count - 3} more";
        return $"{device}: {summary}";
    }

    // The same bytes, or a text whose few changed lines are its links following it: at most a tenth of its lines, or 2.
    private static bool IsRename(byte[] before, byte[] after, string path)
    {
        if (before.AsSpan().SequenceEqual(after))
        {
            return true;
        }

        if (!SyncPaths.IsText(path))
        {
            return false;
        }

        var (added, removed) = CountLines(before, after);
        var lines = Math.Max(1, Decode(before).Split('\n').Length);
        return added + removed <= Math.Max(2, lines / 5);
    }

    private static (int Added, int Removed) CountLines(byte[] before, byte[] after)
    {
        var old = Lines(before);
        var now = Lines(after);
        var added = 0;
        foreach (var (line, count) in now)
        {
            for (var i = 0; i < count; i++)
            {
                if (!old.TakeOne(line))
                {
                    added++;
                }
            }
        }

        return (added, old.Values.Sum());
    }

    private static Dictionary<string, int> Lines(byte[] content)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in Encoding.UTF8.GetString(content).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            counts[line] = counts.GetValueOrDefault(line) + 1;
        }

        return counts;
    }
}

internal static class LineCountExtensions
{
    // Takes one occurrence away; false when there was none.
    public static bool TakeOne(this Dictionary<string, int> counts, string line)
    {
        if (!counts.TryGetValue(line, out var count))
        {
            return false;
        }

        if (count == 1)
        {
            counts.Remove(line);
        }
        else
        {
            counts[line] = count - 1;
        }

        return true;
    }
}
