namespace Devolutions.Todomark.Sync;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

// Where each app keeps tokens: the OS credential store on the desktop, the Android Keystore on a phone. Never in the
// settings file, which users copy and share.
public interface ISecretStore
{
    string? Get(string key);

    void Set(string key, string? value);
}

// What the user chose, saved by the app in its settings: the provider and its options (no secrets).
public sealed class SyncSettings
{
    public string ProviderId { get; set; } = "";

    public Dictionary<string, string> Options { get; } = new(StringComparer.Ordinal);

    public string DeviceName { get; set; } = Environment.MachineName;

    public string? Option(string key) => Options.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
}

public sealed record SyncProviderContext(SyncSettings Settings, ISecretStore Secrets, HttpClient Http);

// One kind of provider the user can pick. OptionKeys and SecretKeys tell the settings screen what to ask for.
public sealed record SyncProviderDescriptor(
    string Id,
    string DisplayName,
    SyncCapabilities Capabilities,
    IReadOnlyList<string> OptionKeys,
    IReadOnlyList<string> SecretKeys,
    Func<SyncProviderContext, ISyncProvider> Create);

// The providers this build offers. Adding Google Drive, Dropbox or OneDrive is one Register call: the engine, the
// scheduler, the settings and the move between providers stay as they are.
public sealed class SyncProviderRegistry
{
    private readonly List<SyncProviderDescriptor> providers = [];

    public static SyncProviderRegistry Default { get; } = CreateDefault();

    // "true" in a provider's options: sheets whose header doesn't say are encrypted end to end (with
    // the passphrase from the secret store); a sheet decides for itself with "set sync-encrypt = on" or "off".
    public const string EncryptedOption = "encrypted";

    public static bool EncryptsByDefault(SyncSettings settings) => settings.Option(EncryptedOption) == "true";

    public IReadOnlyList<SyncProviderDescriptor> Providers => providers;

    public void Register(SyncProviderDescriptor descriptor)
    {
        providers.RemoveAll(p => p.Id == descriptor.Id);
        providers.Add(descriptor);
    }

    public SyncProviderDescriptor? Find(string id) => providers.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    public ISyncProvider Create(SyncSettings settings, ISecretStore secrets, HttpClient http)
    {
        var descriptor = Find(settings.ProviderId) ?? throw new SyncException($"Unknown sync provider {settings.ProviderId}.");
        var provider = descriptor.Create(new SyncProviderContext(settings, secrets, http));

        // Encryption wraps whichever provider was picked, so every present and future one gets it. With a passphrase,
        // sheets marked encrypted sync; without one they wait on this device (the engine never sends them readable).
        var passphrase = secrets.Get(Encryption.EncryptedSyncProvider.PassphraseSecret);
        if (!string.IsNullOrEmpty(passphrase))
        {
            return new Encryption.EncryptedSyncProvider(provider, passphrase);
        }

        if (EncryptsByDefault(settings))
        {
            throw new SyncAuthException("Sheets are encrypted by default, but no passphrase is set.");
        }

        return provider;
    }

    private static SyncProviderRegistry CreateDefault()
    {
        var registry = new SyncProviderRegistry();
        registry.Register(GitHub.GitHubSyncProvider.Descriptor);
        registry.Register(Folder.FolderSyncProvider.Descriptor);
        return registry;
    }
}

public static class SyncMigration
{
    // Moves the library to another provider: a last sync with the current one, so nothing waits on this device, then
    // a first sync with the new one, which uploads everything and merges whatever that library already held. The
    // app saves the new settings only once this returns; the old library is left as it was, as a backup.
    public static async Task<SyncResult> MoveAsync(SyncEngine? current, ISyncProvider target, ILibraryFolder folder, ISyncStateStore store, string deviceName, bool? encryptByDefault = null, CancellationToken cancellationToken = default)
    {
        if (current is not null)
        {
            await current.SyncAsync(cancellationToken).ConfigureAwait(false);
        }

        // A state recorded for the old provider would read as "everything was deleted there": start over instead.
        store.Reset();
        // The library's encryption default moves with it: sheets that don't say stay encrypted at the new place.
        var engine = new SyncEngine(target, folder, store, deviceName) { EncryptByDefault = encryptByDefault ?? current?.EncryptByDefault ?? false };
        return await engine.SyncAsync(cancellationToken).ConfigureAwait(false);
    }
}
