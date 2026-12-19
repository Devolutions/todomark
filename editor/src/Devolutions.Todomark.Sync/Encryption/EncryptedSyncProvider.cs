namespace Devolutions.Todomark.Sync.Encryption;

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Devolutions.Cryptography;
using Devolutions.Cryptography.Argon2;

// End-to-end encryption around any provider, per file: the engine marks a change Sensitive (its sheet says
// "set sync-encrypt = on", or the library encrypts by default), and only those are stored as ciphertext. Readable
// sheets stay readable on GitHub or in the folder, for people and agents; the key never leaves the devices.
//
// - Key: a random 256-bit data key, from which HKDF-SHA256 makes a content key and a name key. The passphrase only
//   wraps it (AES-256-GCM) under Argon2id (RFC 9106, second recommended setting: 64 MiB, 3 passes, 4 lanes; NFC
//   passphrase, random 16-byte salt; Devolutions.Crypto, as RDM), so changing it rewrites the key file alone.
// - Contents: AES-256-GCM, random 96-bit nonce, 128-bit tag, the file's path as associated data (a file can't be
//   swapped for another).
// - Names: AES-256-GCM with the nonce an HMAC-SHA256 of the path, so a file keeps one name on the provider and its
//   folder doesn't show. What stays visible: how many encrypted files, their sizes and when they change.
// - Quantum computers: only symmetric primitives at 256 bits; no key exchange or signature for Shor's algorithm to
//   break, and Grover's leaves about 128 bits.
// The wrapped key, salt and parameters sit in a small key file in the library: every device with the passphrase
// opens it, and a wrong passphrase fails the wrap's tag, so it is told, never used.
public sealed class EncryptedSyncProvider : ISyncProvider
{
    public const string KeyFile = ".todomark-encryption";
    public const string PassphraseSecret = "sync-passphrase";

    // RFC 9106 section 4, second recommended option, for memory-constrained use: fits a phone.
    public const int MemoryKiB = 64 * 1024;
    public const int Passes = 3;
    public const int Lanes = 4;

    private const string Suffix = ".tmenc";
    private const int Version = 2;

    // Bounds a key file must stay within: one written by someone else can't make every device spend minutes or
    // gigabytes, nor weaken the key below OWASP's floor (19 MiB, 2 passes).
    private const int MinMemoryKiB = 19 * 1024;
    private const int MaxMemoryKiB = 1024 * 1024;
    private const int MaxPasses = 10;
    private const int MaxLanes = 16;

    private static readonly byte[] Magic = "TMENC2"u8.ToArray();
    private static readonly byte[] KeyContext = "todomark-sync:key"u8.ToArray();
    private static readonly byte[] NameContext = "todomark-name"u8.ToArray();

    private readonly ISyncProvider inner;
    private readonly string passphrase;
    private byte[]? contentKey;
    private byte[]? nameKey;
    private byte[]? pendingKeyFile;
    private bool hasKeyFile;
    private bool listed;
    private bool hasSealedWithoutKey;
    private Dictionary<string, RemoteEntry> sealedByPath = new(StringComparer.Ordinal);
    private HashSet<string> readable = new(StringComparer.Ordinal);

    public EncryptedSyncProvider(ISyncProvider inner, string passphrase)
    {
        if (string.IsNullOrEmpty(passphrase))
        {
            throw new SyncAuthException("The passphrase for encrypted sheets is missing.");
        }

        this.inner = inner;
        this.passphrase = passphrase;
    }

    // The provider underneath, for a passphrase change.
    public ISyncProvider Inner => inner;

    public string ProviderId => inner.ProviderId;

    // The same library as without encryption: readable and encrypted sheets live side by side.
    public string AccountKey => inner.AccountKey;

    public SyncCapabilities Capabilities => inner.Capabilities | SyncCapabilities.Encryption;

    public async Task<RemoteSnapshot?> GetSnapshotAsync(string? knownRevision, CancellationToken cancellationToken)
    {
        // The first time, list everything even if nothing changed: which files are encrypted is needed to read them.
        var snapshot = await inner.GetSnapshotAsync(listed ? knownRevision : null, cancellationToken).ConfigureAwait(false);
        if (snapshot is null)
        {
            return null;
        }

        listed = true;
        var keyEntry = snapshot.Entries.FirstOrDefault(e => e.Path == KeyFile);
        hasKeyFile = keyEntry is not null;
        if (keyEntry is not null && (contentKey is null || pendingKeyFile is not null))
        {
            Open(await inner.ReadAsync(keyEntry, cancellationToken).ConfigureAwait(false));
        }

        var entries = new List<RemoteEntry>();
        var sealedMap = new Dictionary<string, RemoteEntry>(StringComparer.Ordinal);
        var plain = new HashSet<string>(StringComparer.Ordinal);
        var sealedCount = 0;
        foreach (var entry in snapshot.Entries)
        {
            if (IsSealedName(entry.Path))
            {
                sealedCount++;
                if (contentKey is null)
                {
                    continue;
                }

                // A name this key can't open: another key wrote it (two devices made rival key files, or the key file was
                // replaced). Dropping it would read as "removed there" and delete the sheet here, so stop instead.
                sealedMap[DecryptName(entry.Path) ?? throw new SyncAuthException("Some encrypted sheets in this library were written with another key. Nothing was changed; check the library's key file.")] = entry;
            }
            else if (entry.Path != KeyFile)
            {
                plain.Add(entry.Path);
            }
        }

        foreach (var (path, entry) in sealedMap)
        {
            entries.Add(new RemoteEntry(path, entry.Version, entry.Size, Encrypted: true));
        }

        // A readable copy left beside an encrypted one (two devices switching at once) is hidden, and removed with the
        // next change to that file.
        entries.AddRange(snapshot.Entries.Where(e => plain.Contains(e.Path) && !sealedMap.ContainsKey(e.Path)));
        // Ciphertext with no key file (deleted, or not synced yet on a shared folder): stop now. Going on would show the
        // encrypted sheets as removed, or write more ciphertext under a key no other device can get.
        if (!hasKeyFile && sealedCount > 0)
        {
            throw new SyncAuthException("This library holds encrypted sheets but its key file is missing. Nothing was changed; restore the .todomark-encryption file.");
        }

        sealedByPath = sealedMap;
        hasSealedWithoutKey = !hasKeyFile && sealedCount > 0;
        readable = plain;
        return new RemoteSnapshot(snapshot.Revision, entries);
    }

    public async Task<byte[]> ReadAsync(RemoteEntry entry, CancellationToken cancellationToken)
    {
        if (sealedByPath.TryGetValue(entry.Path, out var stored))
        {
            return Decrypt(await inner.ReadAsync(stored, cancellationToken).ConfigureAwait(false), entry.Path);
        }

        return await inner.ReadAsync(entry, cancellationToken).ConfigureAwait(false);
    }

    public async Task<CommitResult> CommitAsync(string? baseRevision, IReadOnlyList<SyncChange> changes, string message, CancellationToken cancellationToken)
    {
        if (changes.Any(c => c.Sensitive && c.Content is not null) && contentKey is null)
        {
            if (hasKeyFile || hasSealedWithoutKey)
            {
                // Encrypted files are there already: a new key would make them unreadable for good.
                throw new SyncAuthException("The library's key file is missing or couldn't be read, but it holds encrypted sheets. Nothing was changed.");
            }

            Create();
        }

        var stored = new List<SyncChange>();
        if (pendingKeyFile is not null)
        {
            // First, so a provider that writes one file at a time never holds ciphertext without the key to it.
            stored.Add(new SyncChange(KeyFile, pendingKeyFile));
        }

        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var change in changes)
        {
            var hasSealed = sealedByPath.TryGetValue(change.Path, out var sealedEntry);
            if (change.Content is null)
            {
                // Removed: whichever forms the provider holds.
                if (hasSealed)
                {
                    stored.Add(new SyncChange(sealedEntry!.Path, null));
                }

                if (readable.Contains(change.Path))
                {
                    stored.Add(new SyncChange(change.Path, null));
                }

                continue;
            }

            if (change.Sensitive)
            {
                var name = EncryptName(change.Path);
                names[name] = change.Path;
                stored.Add(new SyncChange(name, Encrypt(change.Content, change.Path)));
                if (readable.Contains(change.Path))
                {
                    // The readable copy goes for good, not into a recycle folder others can read (a provider with history
                    // still keeps it: the engine says so).
                    stored.Add(new SyncChange(change.Path, null) { Purge = true });
                }
            }
            else
            {
                names[change.Path] = change.Path;
                stored.Add(change);
                if (hasSealed)
                {
                    stored.Add(new SyncChange(sealedEntry!.Path, null));
                }
            }
        }

        var result = await inner.CommitAsync(baseRevision, stored, message, cancellationToken).ConfigureAwait(false);
        if (pendingKeyFile is not null)
        {
            pendingKeyFile = null;
            hasKeyFile = true;
        }

        var versions = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, version) in result.Versions)
        {
            if (names.TryGetValue(name, out var path))
            {
                versions[path] = version;
            }
        }

        // What the provider now holds, for the next commit before the next listing.
        foreach (var change in changes)
        {
            sealedByPath.Remove(change.Path);
            readable.Remove(change.Path);
            if (change.Content is not null && versions.TryGetValue(change.Path, out var version))
            {
                if (change.Sensitive)
                {
                    sealedByPath[change.Path] = new RemoteEntry(EncryptName(change.Path), version, 0);
                }
                else
                {
                    readable.Add(change.Path);
                }
            }
        }

        return new CommitResult(result.Revision, versions);
    }

    // The key that wraps the data key: Argon2id over the NFC passphrase, no secret and no associated data.
    private static byte[] DeriveWrapKey(string passphrase, byte[] salt, int memoryKiB, int passes, int lanes)
    {
        var password = Encoding.UTF8.GetBytes(passphrase.Normalize(NormalizationForm.FormC));
        try
        {
            return Argon2id(password, salt, memoryKiB, passes, lanes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(password);
        }
    }

    // Raw Argon2id through Devolutions.Crypto, as RDM's HTML export calls it.
    public static byte[] Argon2id(byte[] password, byte[] salt, int memoryKiB, int passes, int lanes)
    {
        // Its parameters in their serialized form, the one place the salt can be given: format version, output length,
        // lanes, memory, passes, variant (2 = Argon2id), Argon2 version 0x13, associated data length, salt.
        var data = new byte[4 + 4 + 4 + 4 + 4 + 1 + 1 + 4 + 4 + salt.Length];
        Span<byte> span = data;
        BinaryPrimitives.WriteUInt32LittleEndian(span[0..], 1);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], 32);
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], (uint)lanes);
        BinaryPrimitives.WriteUInt32LittleEndian(span[12..], (uint)memoryKiB);
        BinaryPrimitives.WriteUInt32LittleEndian(span[16..], (uint)passes);
        span[20] = 2;
        span[21] = 0x13;
        BinaryPrimitives.WriteUInt32LittleEndian(span[22..], 0);
        BinaryPrimitives.WriteUInt32LittleEndian(span[26..], (uint)salt.Length);
        salt.CopyTo(span[30..]);
        var parameters = Argon2Parameters.FromByteArray(data) ?? throw new CryptographicException("Argon2 parameters rejected.");
        return Managed.DeriveKeyArgon2(password, parameters);
    }

    // Gives the library a new passphrase: the data key is unwrapped with the old one and wrapped again with the new, so
    // only the small key file changes and no sheet is encrypted again. False when the library has no key file yet, or
    // the old passphrase no longer opens it (another device changed it first): the new one is then simply tried.
    public static async Task<bool> ChangePassphraseAsync(ISyncProvider inner, string oldPassphrase, string newPassphrase, string message, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            var snapshot = await inner.GetSnapshotAsync(null, cancellationToken).ConfigureAwait(false);
            var keyEntry = snapshot?.Entries.FirstOrDefault(e => e.Path == KeyFile);
            if (snapshot is null || keyEntry is null)
            {
                return false;
            }

            var stored = await inner.ReadAsync(keyEntry, cancellationToken).ConfigureAwait(false);
            var dataKey = UnwrapOrNull(stored, oldPassphrase);
            if (dataKey is null)
            {
                return false;
            }

            try
            {
                var file = Wrap(dataKey, newPassphrase);
                await inner.CommitAsync(snapshot.Revision, [new SyncChange(KeyFile, file)], message, cancellationToken).ConfigureAwait(false);
                return true;
            }
            catch (SyncConflictException) when (attempt < 2)
            {
                // Someone synced meanwhile: read the key file again.
            }
            finally
            {
                CryptographicOperations.ZeroMemory(dataKey);
            }
        }
    }

    private void Create()
    {
        // A random data key encrypts everything; the passphrase only wraps it (as RDM's export does).
        var dataKey = RandomNumberGenerator.GetBytes(32);
        try
        {
            pendingKeyFile = Wrap(dataKey, passphrase);
            UseDataKey(dataKey);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dataKey);
        }
    }

    private void UseDataKey(byte[] dataKey)
    {
        contentKey = HKDF.Expand(HashAlgorithmName.SHA256, dataKey, 32, "todomark-sync content"u8.ToArray());
        nameKey = HKDF.Expand(HashAlgorithmName.SHA256, dataKey, 32, "todomark-sync names"u8.ToArray());
    }

    private static byte[] Wrap(byte[] dataKey, string passphrase)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var wrapKey = DeriveWrapKey(passphrase, salt, MemoryKiB, Passes, Lanes);
        try
        {
            var file = new JsonObject
            {
                ["version"] = Version,
                ["kdf"] = "argon2id",
                ["memory"] = MemoryKiB,
                ["passes"] = Passes,
                ["lanes"] = Lanes,
                ["salt"] = Convert.ToBase64String(salt),
                ["cipher"] = "aes-256-gcm",
                ["key"] = Convert.ToBase64String(SealWith(wrapKey, dataKey, KeyContext, RandomNumberGenerator.GetBytes(12))),
            };
            return Encoding.UTF8.GetBytes(file.ToJsonString());
        }
        finally
        {
            CryptographicOperations.ZeroMemory(wrapKey);
        }
    }

    private static byte[]? UnwrapOrNull(byte[] keyFile, string passphrase)
    {
        try
        {
            return Unwrap(keyFile, passphrase);
        }
        catch (SyncAuthException)
        {
            return null;
        }
    }

    private void Open(byte[] keyFile)
    {
        var dataKey = Unwrap(keyFile, passphrase);
        try
        {
            UseDataKey(dataKey);
            pendingKeyFile = null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dataKey);
        }
    }

    private static byte[] Unwrap(byte[] keyFile, string passphrase)
    {
        JsonObject file;
        try
        {
            file = JsonNode.Parse(keyFile)?.AsObject() ?? throw new SyncException("The library's key file is damaged.");
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException)
        {
            throw new SyncException("The library's key file is damaged.");
        }

        try
        {
            return UnwrapParsed(file, passphrase);
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException or OverflowException)
        {
            // A field of the wrong type ("version": "2"): damaged, said so, never a crash.
            throw new SyncException("The library's key file is damaged.");
        }
    }

    private static byte[] UnwrapParsed(JsonObject file, string passphrase)
    {

        if ((int?)file["version"] != Version || (string?)file["kdf"] != "argon2id" || (string?)file["cipher"] != "aes-256-gcm")
        {
            throw new SyncException("This library was encrypted by another version of Todomark. Update the app to open it.");
        }

        var memory = (int?)file["memory"] ?? 0;
        var passes = (int?)file["passes"] ?? 0;
        var lanes = (int?)file["lanes"] ?? 0;
        if (memory < MinMemoryKiB || memory > MaxMemoryKiB || passes < 2 || passes > MaxPasses || lanes < 1 || lanes > MaxLanes)
        {
            throw new SyncException("The library's key file asks for settings outside the safe range.");
        }

        byte[] salt;
        byte[] wrapped;
        try
        {
            salt = Convert.FromBase64String((string?)file["salt"] ?? "");
            wrapped = Convert.FromBase64String((string?)file["key"] ?? "");
        }
        catch (FormatException)
        {
            throw new SyncException("The library's key file is damaged.");
        }

        if (salt.Length < 16 || wrapped.Length != 12 + 32 + 16)
        {
            throw new SyncException("The library's key file is damaged.");
        }

        var wrapKey = DeriveWrapKey(passphrase, salt, memory, passes, lanes);
        try
        {
            // GCM's tag tells a wrong passphrase: nothing is decrypted with a key that didn't unwrap.
            return OpenWith(wrapKey, wrapped, KeyContext);
        }
        catch (CryptographicException)
        {
            throw new SyncAuthException("The passphrase doesn't open this library's encrypted sheets.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(wrapKey);
        }
    }

    private byte[] Encrypt(byte[] content, string path) => [.. Magic, .. Seal(content, Encoding.UTF8.GetBytes(path))];

    private byte[] Decrypt(byte[] stored, string path)
    {
        if (!stored.AsSpan().StartsWith(Magic))
        {
            throw new SyncException($"{path} on the provider isn't encrypted by this version of Todomark.");
        }

        try
        {
            return Open(stored[Magic.Length..], Encoding.UTF8.GetBytes(path));
        }
        catch (CryptographicException)
        {
            throw new SyncException($"{path} on the provider was changed outside Todomark and can't be read.");
        }
    }

    // nonce (12) | ciphertext | tag (16)
    private byte[] Seal(byte[] plain, byte[] associated, byte[]? nonce = null) => SealWith(contentKey!, plain, associated, nonce ?? RandomNumberGenerator.GetBytes(12));

    private byte[] Open(byte[] sealedData, byte[] associated) => OpenWith(contentKey!, sealedData, associated);

    private static byte[] SealWith(byte[] key, byte[] plain, byte[] associated, byte[] nonce)
    {
        var output = new byte[12 + plain.Length + 16];
        nonce.CopyTo(output, 0);
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(nonce, plain, output.AsSpan(12, plain.Length), output.AsSpan(12 + plain.Length), associated);
        return output;
    }

    private static byte[] OpenWith(byte[] key, byte[] sealedData, byte[] associated)
    {
        if (sealedData.Length < 28)
        {
            throw new CryptographicException();
        }

        var plain = new byte[sealedData.Length - 28];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(sealedData.AsSpan(0, 12), sealedData.AsSpan(12, plain.Length), sealedData.AsSpan(sealedData.Length - 16), plain, associated);
        return plain;
    }

    // Split in folders of at most 120 characters: a long path stays within every file system's 255-character name limit.
    private string EncryptName(string path)
    {
        var bytes = Encoding.UTF8.GetBytes(path);
        var nonce = HMACSHA256.HashData(nameKey!, bytes)[..12];
        var text = Base64Url(Seal(bytes, NameContext, nonce));
        var parts = new List<string>();
        for (var at = 0; at < text.Length; at += NameSegment)
        {
            parts.Add(text.Substring(at, Math.Min(NameSegment, text.Length - at)));
        }

        return string.Join('/', parts) + Suffix;
    }

    private const int NameSegment = 120;

    private static bool IsSealedName(string path)
    {
        if (!path.EndsWith(Suffix, StringComparison.Ordinal) || path.Length == Suffix.Length)
        {
            return false;
        }

        var segments = path[..^Suffix.Length].Split('/');
        return segments.All(static s => s.Length is > 0 and <= NameSegment && s.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            && segments[..^1].All(static s => s.Length == NameSegment);
    }

    private string? DecryptName(string name)
    {
        try
        {
            return Encoding.UTF8.GetString(Open(Convert.FromBase64String(FromBase64Url(name[..^Suffix.Length].Replace("/", string.Empty, StringComparison.Ordinal))), NameContext));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            // Not ours, or written with another passphrase: left alone.
            return null;
        }
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string FromBase64Url(string text)
    {
        var padded = text.Replace('-', '+').Replace('_', '/');
        return padded + new string('=', (4 - (padded.Length % 4)) % 4);
    }
}
