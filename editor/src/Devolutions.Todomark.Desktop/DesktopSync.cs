namespace Devolutions.Todomark.Desktop;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using Devolutions.Todomark.Desktop.Resources;
using Devolutions.Todomark.Sync;
using Devolutions.Todomark.Sync.Encryption;
using Devolutions.Todomark.Sync.Folder;
using Devolutions.Todomark.Sync.GitHub;

internal enum SyncChipState
{
    Off,
    Syncing,
    UpToDate,
    Offline,
    Paused,
    Error,
}

// The optional sync of the library folder, for the desktop app: builds the chosen provider from the settings, runs
// the engine on the scheduler's rhythm, watches the folder for saves, and reports a status for the title bar chip and
// the settings page. Sheets that change on disk reload by themselves (TodoFileStore watches its file), so a pull needs
// nothing more here.
internal sealed class DesktopSync : IDisposable
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    private readonly DesktopSettings settings;
    private SyncEngine? engine;
    private SyncScheduler? scheduler;
    private FileSystemWatcher? watcher;
    private volatile bool syncing;

    public DesktopSync(DesktopSettings settings)
    {
        this.settings = settings;
        Secrets = new DesktopSecrets(DataFolder);
        NetworkChange.NetworkAvailabilityChanged += OnNetwork;
    }

    public static string DataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Devolutions", "Todomark", "sync");

    public static string DefaultLibrary => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Todomark");

    public DesktopSecrets Secrets { get; }

    // One for every engine this app makes over the same state and folder: a connect waits for a sync in flight.
    private readonly SemaphoreSlim gate = new(1, 1);

    public string Library => string.IsNullOrWhiteSpace(settings.SyncLibrary) ? DefaultLibrary : settings.SyncLibrary;

    public string Device => string.IsNullOrWhiteSpace(settings.SyncDevice) ? Environment.MachineName : settings.SyncDevice;

    public bool IsOn => engine is not null;

    // Whether a sheet is in the folder that syncs; a sheet elsewhere stays on this computer only.
    public bool InLibrary(string path)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Library)) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(root, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
    }

    // Moves or copies a sheet, and its pasted images folder (name.assets), to the top of the sync folder under a free
    // name. Returns the new path; the caller reopens the tab there. A copy leaves the original where it was.
    public string MoveIntoLibrary(string path, bool copy = false)
    {
        Directory.CreateDirectory(Library);
        // work.todo.txt has its images in work.assets: the stem the editor uses, and the rest kept as the extension.
        var stem = TodoImages.SheetStem(Path.GetFileName(path));
        var extension = Path.GetFileName(path)[stem.Length..];
        var target = Path.Combine(Library, stem + extension);
        for (var i = 2; File.Exists(target) || Directory.Exists(Path.Combine(Library, TodoImages.SheetStem(Path.GetFileName(target)) + ".assets")) && Directory.Exists(Path.Combine(Path.GetDirectoryName(path)!, stem + ".assets")); i++)
        {
            target = Path.Combine(Library, $"{stem} ({i}){extension}");
        }

        var assets = Path.Combine(Path.GetDirectoryName(path)!, stem + ".assets");
        var assetsTarget = Path.Combine(Library, TodoImages.SheetStem(Path.GetFileName(target)) + ".assets");
        if (copy)
        {
            File.Copy(path, target);
            if (Directory.Exists(assets))
            {
                foreach (var file in Directory.EnumerateFiles(assets, "*", SearchOption.AllDirectories))
                {
                    var to = Path.Combine(assetsTarget, Path.GetRelativePath(assets, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    File.Copy(file, to);
                }
            }
        }
        else
        {
            File.Move(path, target);
            if (Directory.Exists(assets))
            {
                Directory.Move(assets, assetsTarget);
            }
        }

        return target;
    }

    // A free path at the top of the sync folder for a new sheet: "Plans.todomark", else "Plans (2).todomark".
    public string NewSheetPath(string suggested)
    {
        Directory.CreateDirectory(Library);
        var stem = Path.GetFileNameWithoutExtension(suggested);
        var extension = Path.GetExtension(suggested);
        var target = Path.Combine(Library, suggested);
        for (var i = 2; File.Exists(target); i++)
        {
            target = Path.Combine(Library, $"{stem} ({i}){extension}");
        }

        return target;
    }

    public bool SavesNewSheets => IsOn && settings.SyncNewSheets;

    // Where the sheets go, for tooltips: "GitHub (owner/repo)" or "the shared folder D:\Dropbox\Todomark".
    public string Where => settings.SyncProvider == GitHubSyncProvider.Id
        ? string.Format(CultureInfo.CurrentCulture, SyncStrings.Where_GitHub, settings.SyncOptions.GetValueOrDefault("owner") + "/" + settings.SyncOptions.GetValueOrDefault("repository"))
        : string.Format(CultureInfo.CurrentCulture, SyncStrings.Where_Folder, settings.SyncOptions.GetValueOrDefault("path"));

    // How many sheets the sync folder holds, subfolders included; hidden folders (.git, .todomark-removed) left out.
    public int SheetCount()
    {
        if (!Directory.Exists(Library))
        {
            return 0;
        }

        try
        {
            return Directory.EnumerateFiles(Library, "*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(Library, f).Replace('\\', '/'))
                .Count(r => SyncPaths.IsText(r) && SyncPaths.IsVisible(r));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    // For the tab lock: whether this sheet syncs encrypted, or null when it doesn't sync (sync off, or outside the library).
    public bool? WillEncrypt(string? path, string? value)
    {
        if (engine is null || path is null)
        {
            return null;
        }

        var root = Library.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!Path.GetFullPath(path).StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            return null;
        }

        return SyncSensitivity.Decide(value, engine.EncryptByDefault);
    }

    public SyncChipState State { get; private set; } = SyncChipState.Off;

    public string StatusText { get; private set; } = SyncStrings.Status_Off;

    public DateTimeOffset? LastSync { get; private set; }

    // Raised on the UI thread.
    public event Action? StatusChanged;

    // From the settings; quiet when sync is off.
    public void Start()
    {
        Stop();
        if (string.IsNullOrEmpty(settings.SyncProvider))
        {
            SetStatus(SyncChipState.Off, SyncStrings.Status_Off);
            return;
        }

        try
        {
            var provider = CreateProvider(settings.SyncProvider, settings.SyncOptions);
            // Gone since the last run (moved, a drive unplugged): said, and never recreated empty, which would read as every
            // sheet deleted here. Connecting again creates it.
            if (!Directory.Exists(Library))
            {
                SetStatus(SyncChipState.Error, string.Format(CultureInfo.CurrentCulture, SyncStrings.Status_Error, string.Format(CultureInfo.CurrentCulture, SyncStrings.Error_NoLibrary, Library)));
                return;
            }

            engine = new SyncEngine(provider, new LocalLibraryFolder(Library, Path.Combine(DataFolder, "removed")), new FileSyncStateStore(Path.Combine(DataFolder, "state")), Device) { EncryptByDefault = settings.SyncOptions.GetValueOrDefault(SyncProviderRegistry.EncryptedOption) == "true", Gate = gate, LibraryKey = Path.GetFullPath(Library) };
            scheduler = new SyncScheduler(RunAsync, TimeProvider.System, SyncRhythm.Desktop);
            Watch();
            SetStatus(SyncChipState.Syncing, SyncStrings.Status_Never);
            scheduler.Start();
        }
        catch (Exception ex)
        {
            // Any failure (a secret file that can't be read, a bad path): shown on the chip, never a crash at start.
            engine = null;
            SetStatus(SyncChipState.Error, string.Format(CultureInfo.CurrentCulture, SyncStrings.Status_Error, ex.Message));
        }
    }

    public void Stop()
    {
        watcher?.Dispose();
        watcher = null;
        scheduler?.Dispose();
        scheduler = null;
        engine = null;
    }

    public void SetActivity(SyncActivity activity) => scheduler?.SetActivity(activity);

    public void SyncNow() => scheduler?.Now();

    // Most of the library went missing at once and sync stopped; the user said it was on purpose.
    public bool NeedsRemovalConfirm { get; private set; }

    public void ConfirmRemovals()
    {
        if (engine is not null)
        {
            engine.AllowManyRemovals = true;
        }

        SyncNow();
    }

    // Closing: send what waits, but never hold the exit more than a few seconds.
    public async Task FlushAsync()
    {
        if (scheduler is { } running)
        {
            await Task.WhenAny(running.FlushAsync(), Task.Delay(TimeSpan.FromSeconds(5))).ConfigureAwait(false);
        }
    }

    // Settings > Sync: checks the choice with a first sync before saving it. A different provider or library gets a
    // last sync with the current one first, so the move loses nothing. Returns an error to show, or null.
    public async Task<string?> ConnectAsync(string providerId, Dictionary<string, string> options, string? token, string? passphrase, string library, string device)
    {
        try
        {
            library = Path.GetFullPath(library);
            if (providerId == FolderSyncProvider.Id && options.GetValueOrDefault("path") is { Length: > 0 } shared)
            {
                var full = Path.GetFullPath(shared).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                var root = library.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || root.StartsWith(full, StringComparison.OrdinalIgnoreCase))
                {
                    return SyncStrings.Error_SameFolder;
                }

                // A suggested Todomark folder inside a cloud drive: created now, as it was chosen. Later syncs still refuse a
                // folder that went missing.
                var parent = Path.GetDirectoryName(Path.GetFullPath(shared));
                if (!Directory.Exists(shared) && parent is not null && Directory.Exists(parent))
                {
                    Directory.CreateDirectory(shared);
                }
            }
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // A folder name Windows refuses (a | or a ?): said, not a crash.
            return ex.Message;
        }

        var previousToken = Secrets.TryGet(GitHubSyncProvider.TokenSecret);
        var previousPassphrase = Secrets.TryGet(EncryptedSyncProvider.PassphraseSecret);
        var rewrapped = false;
        try
        {
            if (!string.IsNullOrWhiteSpace(token))
            {
                Secrets.Set(GitHubSyncProvider.TokenSecret, token.Trim());
            }

            if (!string.IsNullOrEmpty(passphrase))
            {
                Secrets.Set(EncryptedSyncProvider.PassphraseSecret, passphrase);
            }

            var provider = CreateProvider(providerId, options);
            var current = engine;
            Stop();
            if (current is not null && current.Provider.AccountKey != provider.AccountKey)
            {
                await current.SyncAsync().ConfigureAwait(false);
            }

            // A new passphrase while one is saved: the library's key is wrapped again, and no sheet is encrypted again.
            // Other devices are then asked for the new one.
            if (provider is EncryptedSyncProvider encrypted && !string.IsNullOrEmpty(passphrase) && !string.IsNullOrEmpty(previousPassphrase) && passphrase != previousPassphrase)
            {
                rewrapped = await EncryptedSyncProvider.ChangePassphraseAsync(encrypted.Inner, previousPassphrase, passphrase, device + ": new passphrase", CancellationToken.None).ConfigureAwait(false);
            }

            // A folder recreated empty would read as every remembered file deleted here: it starts as a first sync, which merges.
            if (!Directory.Exists(library))
            {
                Directory.CreateDirectory(library);
                new FileSyncStateStore(Path.Combine(DataFolder, "state")).Reset();
            }
            var first = new SyncEngine(provider, new LocalLibraryFolder(library, Path.Combine(DataFolder, "removed")), new FileSyncStateStore(Path.Combine(DataFolder, "state")), device) { EncryptByDefault = options.GetValueOrDefault(SyncProviderRegistry.EncryptedOption) == "true", Gate = gate, LibraryKey = library };
            syncing = true;
            var result = await first.SyncAsync().ConfigureAwait(false);

            settings.SyncProvider = providerId;
            settings.SyncOptions = new Dictionary<string, string>(options, StringComparer.Ordinal);
            settings.SyncLibrary = library;
            settings.SyncDevice = device;
            settings.Save();
            Dispatcher.UIThread.Post(() =>
            {
                Start();
                Done(result);
            });
            return null;
        }
        catch (Exception ex)
        {
            // Nothing saved: put the token and the sync as they were. A passphrase the library already took stays: the
            // old one no longer opens it.
            Secrets.Set(GitHubSyncProvider.TokenSecret, previousToken);
            if (!rewrapped)
            {
                Secrets.Set(EncryptedSyncProvider.PassphraseSecret, previousPassphrase);
            }

            Dispatcher.UIThread.Post(Start);
            return ex is HttpRequestException or TaskCanceledException ? string.Format(CultureInfo.CurrentCulture, SyncStrings.Error_Offline, ex.Message) : ex.Message;
        }
        finally
        {
            syncing = false;
        }
    }

    // Sign in with GitHub, step 1: the code to show the user.
    public Task<GitHubDeviceCode> StartGitHubSignInAsync(CancellationToken cancellationToken) => GitHubSignIn.StartAsync(Http, cancellationToken);

    // Step 2: wait for the user's approval on github.com, keep the token, and find or create the private library
    // repository in that account. Connecting is the caller's next step.
    public async Task<(string Owner, string Repository, bool Created)> FinishGitHubSignInAsync(GitHubDeviceCode code, CancellationToken cancellationToken)
    {
        var token = await GitHubSignIn.WaitAsync(Http, code, TimeProvider.System, cancellationToken).ConfigureAwait(false);
        var repository = await GitHubSignIn.PrepareRepositoryAsync(Http, token, GitHubSignIn.DefaultRepository, cancellationToken).ConfigureAwait(false);
        Secrets.Set(GitHubSyncProvider.TokenSecret, token.Serialize());
        return repository;
    }

    // Folders a cloud drive keeps in step on this computer, with a Todomark folder inside: OneDrive, Dropbox, Google Drive.
    public static IReadOnlyList<(string Name, string Path)> SuggestedFolders()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var found = new List<(string, string)>();
        void Add(string name, string? root)
        {
            if (!string.IsNullOrEmpty(root) && Directory.Exists(root) && !found.Exists(f => string.Equals(f.Item2, Path.Combine(root, "Todomark"), StringComparison.OrdinalIgnoreCase)))
            {
                found.Add((name, Path.Combine(root, "Todomark")));
            }
        }

        Add("OneDrive", Environment.GetEnvironmentVariable("OneDriveConsumer"));
        Add("OneDrive", Environment.GetEnvironmentVariable("OneDrive"));
        Add("Dropbox", Path.Combine(home, "Dropbox"));
        Add("Google Drive", Path.Combine(home, "Google Drive"));
        Add("Google Drive", OperatingSystem.IsWindows() ? @"G:\My Drive" : null);
        Add("iCloud Drive", OperatingSystem.IsMacOS() ? Path.Combine(home, "Library", "Mobile Documents", "com~apple~CloudDocs") : null);
        return found;
    }

    // The library stays on this computer and on the provider; only the link between them goes.
    public void TurnOff()
    {
        Stop();
        settings.SyncProvider = string.Empty;
        settings.Save();
        Secrets.Set(GitHubSyncProvider.TokenSecret, null);
        Secrets.Set(EncryptedSyncProvider.PassphraseSecret, null);
        SetStatus(SyncChipState.Off, SyncStrings.Status_Off);
    }

    public void Dispose()
    {
        NetworkChange.NetworkAvailabilityChanged -= OnNetwork;
        Stop();
    }

    private ISyncProvider CreateProvider(string providerId, Dictionary<string, string> options)
    {
        var syncSettings = new SyncSettings { ProviderId = providerId, DeviceName = Device };
        foreach (var (key, value) in options)
        {
            syncSettings.Options[key] = value;
        }

        return SyncProviderRegistry.Default.Create(syncSettings, Secrets, Http);
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        if (engine is not { } current)
        {
            return;
        }

        syncing = true;
        Post(SyncChipState.Syncing, SyncStrings.Status_Syncing);
        try
        {
            var result = await current.SyncAsync(cancellationToken).ConfigureAwait(false);
            Dispatcher.UIThread.Post(() => Done(result));
        }
        catch (SyncRateLimitException limit)
        {
            Post(SyncChipState.Paused, string.Format(CultureInfo.CurrentCulture, SyncStrings.Status_Paused, limit.RetryAfter.ToLocalTime().ToString("t", CultureInfo.CurrentCulture)));
            // The scheduler waits until then.
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            Post(SyncChipState.Offline, SyncStrings.Status_Offline);
        }
        catch (SyncException ex) when (ex.ManyRemovals)
        {
            NeedsRemovalConfirm = true;
            Post(SyncChipState.Error, string.Format(CultureInfo.CurrentCulture, SyncStrings.Status_Error, ex.Message));
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // Whatever it is (a damaged file included), the chip says so rather than spinning on "Syncing".
            Post(SyncChipState.Error, string.Format(CultureInfo.CurrentCulture, SyncStrings.Status_Error, ex.Message));
        }
        finally
        {
            syncing = false;
        }
    }

    private void Done(SyncResult result)
    {
        NeedsRemovalConfirm = false;
        if (engine is not null)
        {
            engine.AllowManyRemovals = false;
        }

        LastSync = DateTimeOffset.Now;
        var text = string.Format(CultureInfo.CurrentCulture, SyncStrings.Status_UpToDate, LastSync.Value.ToString("t", CultureInfo.CurrentCulture));
        List<string> notes = [];
        if (result.Conflicts > 0)
        {
            notes.Add(SyncStrings.Status_Conflicts);
        }

        if (result.NeedPassphrase.Count > 0)
        {
            notes.Add(string.Format(CultureInfo.CurrentCulture, SyncStrings.Status_NeedPassphrase, result.NeedPassphrase.Count));
        }

        if (result.StillReadableInHistory.Count > 0)
        {
            notes.Add(string.Format(CultureInfo.CurrentCulture, SyncStrings.Status_History, result.StillReadableInHistory.Count));
        }

        SetStatus(SyncChipState.UpToDate, string.Join(' ', [text, .. notes]), notes);
    }

    // A save anywhere in the library (this app, another editor, an agent) asks for a push after a quiet moment.
    // The engine's own writes come while syncing and are left out.
    private void Watch()
    {
        watcher = new FileSystemWatcher(Library) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
        FileSystemEventHandler changed = (_, e) => OnDisk(e.FullPath);
        watcher.Changed += changed;
        watcher.Created += changed;
        watcher.Deleted += changed;
        watcher.Renamed += (_, e) => OnDisk(e.FullPath);
        watcher.EnableRaisingEvents = true;
    }

    private void OnDisk(string path)
    {
        if (syncing)
        {
            return;
        }

        var relative = Path.GetRelativePath(Library, path).Replace('\\', '/');
        if (SyncPaths.IsSynced(relative) || SyncPaths.IsDocument(relative))
        {
            scheduler?.Edited();
        }
    }

    private void OnNetwork(object? sender, NetworkAvailabilityEventArgs e)
    {
        if (e.IsAvailable)
        {
            scheduler?.Now();
        }
    }

    private void Post(SyncChipState state, string text) => Dispatcher.UIThread.Post(() => SetStatus(state, text));

    // What the badge's tooltip says under its rows: nothing when all is well and the rows say it already, what a sync
    // left to look at, or the whole sentence of a state that is not "synced".
    public IReadOnlyList<string> StatusNotes { get; private set; } = [];

    private void SetStatus(SyncChipState state, string text, IReadOnlyList<string>? notes = null)
    {
        State = state;
        StatusText = text;
        StatusNotes = notes ?? (state is SyncChipState.Off or SyncChipState.Syncing ? [] : [text]);
        StatusChanged?.Invoke();
    }
}
