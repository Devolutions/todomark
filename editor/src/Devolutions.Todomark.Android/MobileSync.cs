namespace Devolutions.Todomark.Mobile;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using Devolutions.Todomark.Mobile.Resources;
using Devolutions.Todomark.Sync;
using Devolutions.Todomark.Sync.Encryption;
using Devolutions.Todomark.Sync.GitHub;

// The optional sync of the app's own sheets with a private GitHub repository, the same library the desktop app syncs:
// the engine and the merge are the desktop's. A phone can be put away any second, so a save is pushed after a few
// seconds, and the app leaving the screen sends what waits.
public sealed class MobileSync : IDisposable
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    private readonly MobileSettings settings;
    private readonly SemaphoreSlim gate = new(1, 1);
    private SyncEngine? engine;
    private SyncScheduler? scheduler;

    public MobileSync(MobileSettings settings)
    {
        this.settings = settings;
        this.Secrets = new MobileSecrets(Path.Combine(MobilePlatform.PrivateRoot, "sync-secrets.json"));
    }

    // State and the copies of removed sheets: beside the settings. The token and passphrase are kept apart (Secrets),
    // out of the system's backup.
    private static string DataFolder => Path.Combine(MobileSettings.Root, "sync");

    public static string Library => MobileSettings.SheetsFolder;

    public MobileSecrets Secrets { get; }

    public string Device => string.IsNullOrWhiteSpace(this.settings.SyncDevice) ? MobilePlatform.DeviceName : this.settings.SyncDevice;

    public bool IsOn => this.engine is not null;

    // The last sync went through: false while offline, paused or failed, and before the first one ends.
    public bool IsSynced => this.IsOn && this.lastSyncOk;

    // Set up, even if it could not start this time.
    public bool IsSetUp => !string.IsNullOrEmpty(this.settings.SyncProvider);

    // "owner/repository", for the menu.
    public string Where => this.settings.SyncOptions.GetValueOrDefault("owner") + "/" + this.settings.SyncOptions.GetValueOrDefault("repository");

    public string StatusText { get; private set; } = AppStrings.Sync_Status_Off;

    public bool NeedsRemovalConfirm { get; private set; }

    // Raised on the UI thread, also after each sync, so the open sheet can take in what came.
    public event Action? StatusChanged;

    public void Start()
    {
        this.Stop();
        if (string.IsNullOrEmpty(this.settings.SyncProvider))
        {
            this.SetStatus(AppStrings.Sync_Status_Off);
            return;
        }

        try
        {
            Directory.CreateDirectory(Library);
            this.engine = this.CreateEngine(this.CreateProvider(this.settings.SyncProvider, this.settings.SyncOptions));
            this.scheduler = new SyncScheduler(this.RunAsync, TimeProvider.System, SyncRhythm.Mobile);
            this.SetStatus(AppStrings.Sync_Status_Syncing);
            this.scheduler.Start();
        }
        catch (Exception ex)
        {
            // A secret that can't be read, a bad option: said in the menu, never a crash at start.
            this.engine = null;
            this.SetStatus(string.Format(CultureInfo.CurrentCulture, AppStrings.Sync_Status_Error, ex.Message));
        }
    }

    public void Stop()
    {
        this.scheduler?.Dispose();
        this.scheduler = null;
        this.engine = null;
    }

    // A sheet was saved here: pushed after a short quiet moment.
    public void Edited() => this.scheduler?.Edited();

    public void SyncNow() => this.scheduler?.Now();

    public void ConfirmRemovals()
    {
        if (this.engine is not null)
        {
            this.engine.AllowManyRemovals = true;
        }

        this.SyncNow();
    }

    // Back on screen: checks right away. Leaving it: sends what waits, for a few seconds at most, since Android may end
    // the app any time after.
    public void SetActive(bool active)
    {
        this.scheduler?.SetActivity(active ? SyncActivity.Active : SyncActivity.Background);
        if (active)
        {
            this.SyncNow();
        }
        else if (this.scheduler is { } running)
        {
            _ = Task.WhenAny(running.FlushAsync(), Task.Delay(TimeSpan.FromSeconds(5)));
        }
    }

    // The setup screen: checks the repository and the key with a first sync before keeping them. Returns an error to
    // show, or null. Nothing is kept when it fails.
    public async Task<string?> ConnectAsync(string owner, string repository, string token, string? passphrase)
    {
        string? previousToken = this.Secrets.Get(GitHubSyncProvider.TokenSecret);
        string? previousPassphrase = this.Secrets.Get(EncryptedSyncProvider.PassphraseSecret);
        Dictionary<string, string> options = new(StringComparer.Ordinal) { ["owner"] = owner, ["repository"] = repository };
        try
        {
            if (!string.IsNullOrWhiteSpace(token))
            {
                this.Secrets.Set(GitHubSyncProvider.TokenSecret, token.Trim());
            }

            if (!string.IsNullOrEmpty(passphrase))
            {
                this.Secrets.Set(EncryptedSyncProvider.PassphraseSecret, passphrase);
            }

            ISyncProvider provider = this.CreateProvider(GitHubSyncProvider.Id, options);
            this.Stop();

            // Another repository than the last one: its state says nothing about this one, so the first sync merges.
            if (this.settings.SyncProvider != GitHubSyncProvider.Id || this.Where != owner + "/" + repository)
            {
                new FileSyncStateStore(Path.Combine(DataFolder, "state")).Reset();
            }

            Directory.CreateDirectory(Library);
            this.SetSampleAside();
            SyncResult result = await this.CreateEngine(provider).SyncAsync().ConfigureAwait(false);

            this.settings.SyncProvider = GitHubSyncProvider.Id;
            this.settings.SyncOptions = options;
            this.settings.SyncDevice = this.Device;
            this.settings.Save();
            Dispatcher.UIThread.Post(() =>
            {
                this.Start();
                this.Done(result);
            });
            return null;
        }
        catch (Exception ex)
        {
            this.Secrets.Set(GitHubSyncProvider.TokenSecret, previousToken);
            this.Secrets.Set(EncryptedSyncProvider.PassphraseSecret, previousPassphrase);
            Dispatcher.UIThread.Post(this.Start);
            return ex is HttpRequestException or TaskCanceledException ? string.Format(CultureInfo.CurrentCulture, AppStrings.Sync_Error_Offline, ex.Message) : ex.Message;
        }
    }

    // The sheets stay on the phone and in the repository; only the link between them goes.
    public void TurnOff()
    {
        this.Stop();
        this.settings.SyncProvider = string.Empty;
        this.settings.Save();
        this.Secrets.Set(GitHubSyncProvider.TokenSecret, null);
        this.Secrets.Set(EncryptedSyncProvider.PassphraseSecret, null);
        this.SetStatus(AppStrings.Sync_Status_Off);
    }

    public void Dispose() => this.Stop();

    // The sheet the first start wrote (SampleHash), never touched since: not the user's, so it stays out of their library. It
    // goes to the deleted sheets rather than away.
    private void SetSampleAside()
    {
        string sample = Path.Combine(Library, MainView.DefaultSheet);
        try
        {
            if (this.settings.SampleHash is { } hash && File.Exists(sample) && MobileSettings.Hash(File.ReadAllText(sample)) == hash)
            {
                string trash = Path.Combine(MobileSettings.Root, "deleted");
                Directory.CreateDirectory(trash);
                File.Move(sample, Path.Combine(trash, DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + " " + MainView.DefaultSheet), overwrite: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left where it is: it syncs like any sheet.
            App.Log(ex);
        }
    }

    private SyncEngine CreateEngine(ISyncProvider provider) => new(provider, new LocalLibraryFolder(Library, Path.Combine(DataFolder, "removed")), new FileSyncStateStore(Path.Combine(DataFolder, "state")), this.Device)
    {
        EncryptByDefault = this.settings.SyncOptions.GetValueOrDefault(SyncProviderRegistry.EncryptedOption) == "true",
        Gate = this.gate,
        LibraryKey = Path.GetFullPath(Library),
    };

    private ISyncProvider CreateProvider(string providerId, Dictionary<string, string> options)
    {
        SyncSettings syncSettings = new() { ProviderId = providerId, DeviceName = this.Device };
        foreach ((string key, string value) in options)
        {
            syncSettings.Options[key] = value;
        }

        return SyncProviderRegistry.Default.Create(syncSettings, this.Secrets, Http);
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        if (this.engine is not { } current)
        {
            return;
        }

        this.Post(AppStrings.Sync_Status_Syncing);
        try
        {
            SyncResult result = await current.SyncAsync(cancellationToken).ConfigureAwait(false);
            Dispatcher.UIThread.Post(() => this.Done(result));
        }
        catch (SyncRateLimitException limit)
        {
            this.lastSyncOk = false;
            this.Post(string.Format(CultureInfo.CurrentCulture, AppStrings.Sync_Status_Paused, limit.RetryAfter.ToLocalTime().ToString("t", CultureInfo.CurrentCulture)));
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            this.lastSyncOk = false;
            this.Post(AppStrings.Sync_Status_Offline);
        }
        catch (SyncException ex) when (ex.ManyRemovals)
        {
            this.lastSyncOk = false;
            Dispatcher.UIThread.Post(() =>
            {
                this.NeedsRemovalConfirm = true;
                this.SetStatus(string.Format(CultureInfo.CurrentCulture, AppStrings.Sync_Status_Error, ex.Message));
            });
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            this.lastSyncOk = false;
            this.Post(string.Format(CultureInfo.CurrentCulture, AppStrings.Sync_Status_Error, ex.Message));
        }
    }

    private volatile bool lastSyncOk;

    private void Done(SyncResult result)
    {
        this.lastSyncOk = true;
        this.NeedsRemovalConfirm = false;
        if (this.engine is not null)
        {
            this.engine.AllowManyRemovals = false;
        }

        string text = string.Format(CultureInfo.CurrentCulture, AppStrings.Sync_Status_UpToDate, DateTime.Now.ToString("t", CultureInfo.CurrentCulture));
        if (result.Conflicts > 0)
        {
            text += " " + AppStrings.Sync_Status_Conflicts;
        }

        if (result.NeedPassphrase.Count > 0)
        {
            text += " " + string.Format(CultureInfo.CurrentCulture, AppStrings.Sync_Status_NeedPassphrase, result.NeedPassphrase.Count);
        }

        this.SetStatus(text);
    }

    private void Post(string text) => Dispatcher.UIThread.Post(() => this.SetStatus(text));

    private void SetStatus(string text)
    {
        this.StatusText = text;
        this.StatusChanged?.Invoke();
    }
}

// The sync key and passphrase: a file in the app's private storage that the system's backup leaves out, so the key
// never reaches a cloud backup or a new phone. Only this app can read it.
public sealed class MobileSecrets : ISecretStore
{
    private readonly string path;
    private readonly object gate = new();

    public MobileSecrets(string path) => this.path = path;

    public bool Has(string key) => this.Get(key) is { Length: > 0 };

    public string? Get(string key)
    {
        lock (this.gate)
        {
            return this.Read().TryGetValue(key, out string? value) ? value : null;
        }
    }

    public void Set(string key, string? value)
    {
        lock (this.gate)
        {
            Dictionary<string, string> all = this.Read();
            if (value is null)
            {
                all.Remove(key);
            }
            else
            {
                all[key] = value;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(this.path)!);
            TodoFileStore.WriteTextSafely(this.path, JsonSerializer.Serialize(all, MobileSecretsContext.Default.DictionaryStringString));
        }
    }

    private Dictionary<string, string> Read()
    {
        if (!File.Exists(this.path))
        {
            return new(StringComparer.Ordinal);
        }

        // Unreadable throws rather than reading as empty: "no passphrase" would sync encrypted sheets as removed.
        return JsonSerializer.Deserialize(File.ReadAllText(this.path), MobileSecretsContext.Default.DictionaryStringString) ?? new(StringComparer.Ordinal);
    }
}

[System.Text.Json.Serialization.JsonSerializable(typeof(Dictionary<string, string>))]
internal sealed partial class MobileSecretsContext : System.Text.Json.Serialization.JsonSerializerContext
{
}
