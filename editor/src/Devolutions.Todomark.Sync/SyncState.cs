namespace Devolutions.Todomark.Sync;

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;

// What both sides agreed on at the last sync, per file: the local hash, the provider's version and, for text, the
// content itself (the base of the three-way merge).
public sealed class SyncFileState
{
    public string LocalHash { get; set; } = "";

    public string RemoteVersion { get; set; } = "";

    // Size and time of the local file when hashed: unchanged, the file is not read again.
    public long LocalSize { get; set; }

    public long LocalTicks { get; set; }

    // Stored as ciphertext on the provider.
    public bool RemoteEncrypted { get; set; }
}

public sealed class SyncState
{
    public string? ProviderId { get; set; }

    public string? AccountKey { get; set; }

    public string? Revision { get; set; }

    public DateTimeOffset? LastSync { get; set; }

    // The library's encryption default at the last sync: a change re-sorts every file.
    public bool EncryptByDefault { get; set; }

    // The local folder this state belongs to.
    public string? Library { get; set; }

    public Dictionary<string, SyncFileState> Files { get; } = new(StringComparer.Ordinal);
}

public interface ISyncStateStore
{
    SyncState Load();

    void Save(SyncState state);

    byte[]? ReadBase(string path);

    void WriteBase(string path, byte[] content);

    void DeleteBase(string path);

    // Forgets everything, for a first sync with another provider or library.
    void Reset();
}

// state.json and a base/ copy of every text file, in the app's own data folder (never in the library).
public sealed class FileSyncStateStore : ISyncStateStore
{
    private readonly string folder;

    public FileSyncStateStore(string folder) => this.folder = folder;

    private string StatePath => Path.Combine(folder, "state.json");

    private string BaseFolder => Path.Combine(folder, "base");

    public SyncState Load()
    {
        var state = new SyncState();
        if (!File.Exists(StatePath))
        {
            return state;
        }

        // Read by hand rather than reflection so it trims on Android.
        JsonObject? root;
        try
        {
            root = JsonNode.Parse(File.ReadAllText(StatePath))?.AsObject();
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException)
        {
            // Damaged (a crash mid-write, a hand edit): a fresh state, so the next sync is a first sync that merges both
            // sides and loses nothing, instead of failing every time.
            return state;
        }

        if (root is null)
        {
            return state;
        }

        state.ProviderId = (string?)root["provider"];
        state.AccountKey = (string?)root["account"];
        state.Revision = (string?)root["revision"];
        state.EncryptByDefault = (bool?)root["encryptByDefault"] ?? false;
        state.Library = (string?)root["library"];
        if (DateTimeOffset.TryParse((string?)root["lastSync"], out var lastSync))
        {
            state.LastSync = lastSync;
        }

        if (root["files"] is JsonObject files)
        {
            foreach (var (path, node) in files)
            {
                if (node is not JsonObject file)
                {
                    continue;
                }

                state.Files[path] = new SyncFileState
                {
                    LocalHash = (string?)file["hash"] ?? "",
                    RemoteVersion = (string?)file["version"] ?? "",
                    LocalSize = (long?)file["size"] ?? 0,
                    LocalTicks = (long?)file["ticks"] ?? 0,
                    RemoteEncrypted = (bool?)file["encrypted"] ?? false,
                };
            }
        }

        return state;
    }

    public void Save(SyncState state)
    {
        var files = new JsonObject();
        foreach (var (path, file) in state.Files)
        {
            files[path] = new JsonObject
            {
                ["hash"] = file.LocalHash,
                ["version"] = file.RemoteVersion,
                ["size"] = file.LocalSize,
                ["ticks"] = file.LocalTicks,
                ["encrypted"] = file.RemoteEncrypted,
            };
        }

        var root = new JsonObject
        {
            ["provider"] = state.ProviderId,
            ["account"] = state.AccountKey,
            ["revision"] = state.Revision,
            ["encryptByDefault"] = state.EncryptByDefault,
            ["library"] = state.Library,
            ["lastSync"] = state.LastSync?.ToString("o"),
            ["files"] = files,
        };

        Directory.CreateDirectory(folder);
        var temp = StatePath + ".tmp";
        File.WriteAllText(temp, root.ToJsonString());
        File.Move(temp, StatePath, overwrite: true);
    }

    public byte[]? ReadBase(string path)
    {
        var full = BasePath(path);
        return File.Exists(full) ? File.ReadAllBytes(full) : null;
    }

    public void WriteBase(string path, byte[] content)
    {
        var full = BasePath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, content);
    }

    public void DeleteBase(string path)
    {
        var full = BasePath(path);
        if (File.Exists(full))
        {
            File.Delete(full);
        }
    }

    public void Reset()
    {
        if (File.Exists(StatePath))
        {
            File.Delete(StatePath);
        }

        if (Directory.Exists(BaseFolder))
        {
            Directory.Delete(BaseFolder, recursive: true);
        }
    }

    private string BasePath(string path) => Path.Combine(BaseFolder, path.Replace('/', Path.DirectorySeparatorChar));
}
