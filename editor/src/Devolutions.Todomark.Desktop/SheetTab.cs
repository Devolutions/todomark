namespace Devolutions.Todomark.Desktop;

using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using Devolutions.Todomark.Desktop.Resources;
using Devolutions.Todomark.Views;
using Devolutions.Todomark.Views.Resources;

// One open sheet: its file, its own editor (so undo and caret survive tab switches), autosave and disk watching.
public sealed class SheetTab : ObservableObject, IDisposable
{
    private readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };

    private string? conflict;

    private bool isActive;

    private string? pendingDiskText;

    // What a sheet without a file started with: it is unsaved only once it differs.
    private string startText = string.Empty;

    // On by default: a sheet with a file saves a moment after each change. Off, only Save (Ctrl+S) writes it.
    public static bool Autosave { get; set; } = true;

    // Sheets without a file are kept here between runs, like Notepad++, until saved or closed.
    public static string BackupFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Devolutions", "Todomark", "unsaved");

    private readonly DispatcherTimer backupTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };

    // The text a fresh New started with; null for a sheet brought back from its backup, which always counts as content.
    private string? template;

    public SheetTab(string? path, string me, string? newText = null, string? backupId = null)
    {
        this.IsNew = newText != null || backupId != null;
        this.ViewModel = new TodoWorkspaceViewModel { Me = me };
        this.View = new TodoWorkspaceView { DataContext = this.ViewModel };
        this.saveTimer.Tick += (_, _) => this.SaveInBackground();
        if (backupId != null)
        {
            this.View.LoadText(File.ReadAllText(Path.Combine(BackupFolder, backupId + ".todomark")));
            this.ViewModel.Status = WindowStrings.Sheet_Kept_Status;
        }
        else if (newText != null)
        {
            this.View.LoadText(TodoLineEndings.Convert(newText, TodoLineEndings.Default));
            this.template = this.ViewModel.Text;
            this.ViewModel.Status = WindowStrings.Sheet_New_Status;
        }
        else if (path == null)
        {
            this.View.LoadText(TodoLineEndings.Convert(TodoSample.Create(DateTime.Now), TodoLineEndings.Default));
            this.template = this.ViewModel.Text;
            this.ViewModel.Status = WindowStrings.Sheet_Sample_Status;
        }
        else
        {
            this.Store = new TodoFileStore(path);
            this.ViewModel.FilePath = this.Store.Path;
            _ = this.ViewModel.RefreshArchive();
            this.Watch(this.Store);
            string loaded = this.Store.Load();
            this.View.LoadText(loaded);
            this.ViewModel.Status = string.Format(CultureInfo.CurrentCulture, WindowStrings.Sheet_Opened_Status, this.Store.Path);
            if (TodoBackups.LooksDamaged(loaded))
            {
                this.ReportDamage(emptied: false);
            }
            else if (loaded.Trim().Length == 0 && TodoBackups.Of(this.Store.Path).Count > 0)
            {
                // Empty, yet copies of earlier content exist (only text is ever backed up): a crash may have emptied it.
                this.ReportDamage(emptied: true);
            }
            else if (TodoCleanDay.Run(this.ViewModel.Document, DateTime.Now) is { } cleaned)
            {
                this.View.ReplaceText(string.Join(this.ViewModel.Document.Eol, cleaned));
            }
        }

        this.startText = this.ViewModel.Text;
        this.ViewModel.PropertyChanged += this.OnViewModelPropertyChanged;
        this.RefreshEncrypted();
        this.RefreshSaveState();
        if (this.Store == null)
        {
            this.BackupId = backupId ?? Guid.NewGuid().ToString("N")[..12];
            this.backupTimer.Tick += (_, _) => this.WriteBackup();
            if (backupId == null)
            {
                this.WriteBackup();
            }
        }
        if (this.Store != null)
        {
            this.archiveTimer.Tick += (_, _) => this.ArchiveNow();
            this.archiveTimer.Start();
            Dispatcher.UIThread.Post(this.ArchiveNow, DispatcherPriority.Background);
            this.OfferArchiveIfBig();
        }
    }

    // `set archive-after` moves old closed tasks out; the sheet then reloads from disk like any outside change.
    private readonly DispatcherTimer archiveTimer = new() { Interval = TimeSpan.FromMinutes(15) };

    // From this many closed tasks, a sheet that doesn't archive on its own offers to move them to its archive file.
    public const int ArchiveOfferThreshold = 500;

    private string? archiveOffer;

    public string? ArchiveOffer
    {
        get => this.archiveOffer;
        private set
        {
            if (this.SetProperty(ref this.archiveOffer, value))
            {
                this.OnPropertyChanged(nameof(this.HasArchiveOffer));
            }
        }
    }

    public bool HasArchiveOffer => this.archiveOffer != null;

    private void OfferArchiveIfBig()
    {
        TodoDocument doc = this.ViewModel.Document;
        if (this.Store == null || TodoArchive.ArchiveAfter(doc) != null || TodoArchive.ArchivePath(doc, this.Store.Path) is not { } archive)
        {
            return;
        }

        int closed = TodoArchive.AllClosed(doc).Count;
        if (closed >= ArchiveOfferThreshold)
        {
            this.ArchiveOffer = string.Format(CultureInfo.CurrentCulture, WindowStrings.Archive_Offer, closed, Path.GetFileName(archive));
        }
    }

    public void DismissArchiveOffer() => this.ArchiveOffer = null;

    // Every closed task to the archive file, archive first, as `set archive-after` does; the sheet reloads from disk.
    public void ArchiveAllClosed()
    {
        this.ArchiveOffer = null;
        if (this.Store == null)
        {
            return;
        }

        try
        {
            this.SaveNow();
            int moved = TodoArchive.Run(this.Store.Path, DateTime.Now, allClosed: true);
            this.ViewModel.Status = Plural.Pick(moved, WindowStrings.Archive_Moved_One, WindowStrings.Archive_Moved_Other);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            this.ViewModel.Status = string.Format(CultureInfo.CurrentCulture, WindowStrings.Archive_Failed_Status, ex.Message);
        }
    }

    private void ArchiveNow()
    {
        // Archiving rewrites the file, so with autosave off it waits until the user has saved their edits.
        if (this.Store == null || this.HasConflict || (!Autosave && this.IsDirty))
        {
            return;
        }

        try
        {
            this.SaveNow();
            int moved = TodoArchive.Run(this.Store.Path, DateTime.Now);
            if (moved > 0)
            {
                this.ViewModel.Status = Plural.Pick(moved, WindowStrings.Archive_Done_One, WindowStrings.Archive_Done_Other);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            this.ViewModel.Status = string.Format(CultureInfo.CurrentCulture, WindowStrings.Archive_Skipped_Status, ex.Message);
        }
    }

    public TodoFileStore? Store { get; private set; }

    public TodoWorkspaceViewModel ViewModel { get; }

    public TodoWorkspaceView View { get; }

    public string? FilePath => this.Store?.Path;

    // A sheet made with New that has no file yet; Save asks where to put it.
    public bool IsNew { get; private set; }

    // Untitled sheets are told apart by a number, like Notepad++'s "new 1"; the window gives the lowest one free.
    public int UntitledNumber { get; set; } = 1;

    public string Title => this.IsNew ? string.Format(CultureInfo.CurrentCulture, WindowStrings.Sheet_Untitled, this.UntitledNumber) : this.Store == null ? WindowStrings.Sheet_Sample : TrimExtension(Path.GetFileName(this.Store.Path));

    // The name, its folder on a line of its own, whether it syncs (and encrypted), and unsaved changes.
    public string ToolTip
    {
        get
        {
            System.Collections.Generic.List<string> lines = [];
            if (this.Store?.Path is { } path)
            {
                lines.Add(Path.GetFileName(path));
                lines.Add(Path.GetDirectoryName(path) ?? string.Empty);
                if (SyncNote?.Invoke(path) is { } note)
                {
                    lines.Add(this.IsEncrypted ? note + " " + WindowStrings.Tab_Tip_Encrypted : note);
                }
            }
            else
            {
                lines.Add(WindowStrings.Sheet_NotSavedAnywhere);
                if (SyncNote?.Invoke(null) is { } note)
                {
                    lines.Add(note);
                }
            }

            if (this.IsDirty)
            {
                lines.Add(WindowStrings.Sheet_Unsaved_Tip);
            }

            return string.Join("\n", lines);
        }
    }

    // Set by the window while sync is on: a sheet's sync line for its tooltip, given its path (null for a new sheet).
    public static Func<string?, string?>? SyncNote { get; set; }

    // The name Save offers: the file's own, else the sheet's first heading ("# Release 2027.2" gives
    // "Release 2027.2.todomark"), else tasks.todomark.
    public string SuggestedFileName
    {
        get
        {
            if (this.FilePath != null)
            {
                return Path.GetFileName(this.FilePath);
            }

            string? heading = TodoParser.Parse(this.ViewModel.Text).Sections.Select(static s => s.Name).FirstOrDefault(static n => !string.IsNullOrWhiteSpace(n));
            string stem = heading == null ? string.Empty : string.Concat(heading.Select(static c => Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 ? ' ' : c));
            stem = string.Join(' ', stem.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim('.', ' ');
            if (stem.Length > 60)
            {
                stem = stem[..60].TrimEnd('.', ' ');
            }

            // Windows refuses a file named after a device, whatever follows its first dot.
            bool reserved = System.Text.RegularExpressions.Regex.IsMatch(stem.Split('.')[0].TrimEnd(), @"^(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³])$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return (stem.Length == 0 || reserved ? "tasks" : stem) + ".todomark";
        }
    }

    // Edits that are not in the file yet, or a sheet without a file that was changed.
    public bool IsDirty => this.Store != null ? this.ViewModel.Text != this.Store.BaseText : this.ViewModel.Text != this.startText;

    // Set for a sheet without a file: the name of its backup in BackupFolder.
    public string? BackupId { get; private set; }

    // Closing the tab would lose something: a sheet without a file that holds more than it started with, or a changed file while autosave is off.
    public bool NeedsSaveBeforeClose => this.Store == null
        ? !string.IsNullOrWhiteSpace(this.ViewModel.Text) && this.ViewModel.Text != this.template
        : this.IsDirty && (!Autosave || this.HasConflict);

    // Quitting keeps sheets without a file in their backup, so only file edits that would not be saved ask.
    public bool NeedsSaveBeforeExit => this.Store != null && this.NeedsSaveBeforeClose;

    // Written to a temporary file then moved, so a crash mid-write never leaves half a backup.
    public void WriteBackup()
    {
        this.backupTimer.Stop();
        if (this.BackupId == null)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(BackupFolder);
            string target = Path.Combine(BackupFolder, this.BackupId + ".todomark");
            TodoFileStore.WriteTextSafely(target, this.ViewModel.Text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            this.ViewModel.Status = string.Format(CultureInfo.CurrentCulture, WindowStrings.Backup_Failed_Status, ex.Message);
        }
    }

    // Points the tab at a file in place, keeping its view, caret, scroll and undo: a new sheet just written there, or this
    // sheet's file after a rename. The file must already hold the text.
    public void AttachFile(string path)
    {
        this.saveTimer.Stop();
        this.WaitForBackgroundSave();
        // Read before the tab takes it: a file that cannot be read leaves the tab on the one it had.
        TodoFileStore next = new(path);
        try
        {
            next.Load();
        }
        catch
        {
            next.Dispose();
            throw;
        }

        this.Store?.Dispose();
        this.Store = next;
        this.Watch(next);
        this.ViewModel.FilePath = this.Store.Path;
        _ = this.ViewModel.RefreshArchive();
        this.IsNew = false;
        this.DiscardBackup();
        this.OnPropertyChanged(nameof(this.Title));
        this.OnPropertyChanged(nameof(this.FilePath));
        this.RefreshDirty();
        this.RefreshEncrypted();
    }

    // Changes on disk reach the tab only from its current file: after a move or rename, a late event from the old one
    // (its file gone) is dropped instead of read as the sheet emptied.
    private void Watch(TodoFileStore store) => store.ChangedOnDisk += (_, text) => Dispatcher.UIThread.Post(() =>
    {
        if (ReferenceEquals(store, this.Store))
        {
            this.OnChangedOnDisk(text);
        }
    });

    // The sheet was saved to a file or closed on purpose: its backup goes.
    public void DiscardBackup()
    {
        this.backupTimer.Stop();
        if (this.BackupId == null)
        {
            return;
        }

        try
        {
            File.Delete(Path.Combine(BackupFolder, this.BackupId + ".todomark"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover backup only costs disk space; it is never reopened once out of the settings.
        }

        this.BackupId = null;
    }

    // What saving happens on its own (switching tabs, leaving the window, closing): only with autosave on.
    public void SaveIfAutosave()
    {
        if (Autosave)
        {
            this.SaveNow();
        }
    }

    private void RefreshDirty()
    {
        this.OnPropertyChanged(nameof(this.IsDirty));
        this.OnPropertyChanged(nameof(this.ToolTip));
        this.ScheduleSaveState();
    }

    // The text is joined from its lines on each read: a burst of keystrokes costs one read, when the app is idle.
    internal void ScheduleSaveState()
    {
        if (!this.saveStatePending)
        {
            this.saveStatePending = true;
            Dispatcher.UIThread.Post(this.RefreshSaveState, DispatcherPriority.Background);
        }
    }

    private bool saveStatePending;

    // The status bar's save part: quiet for an untouched sample or new sheet, a warning when work is not in a file.
    private void RefreshSaveState()
    {
        this.saveStatePending = false;
        string text = this.ViewModel.Text;
        bool changed = this.Store != null ? text != this.Store.BaseText : text != this.startText;
        (TodoSaveState state, string tip) = this switch
        {
            { saveFailed: true } => (TodoSaveState.Failed, string.Format(CultureInfo.CurrentCulture, WindowStrings.Save_Failed_Tip, this.ViewModel.Status)),
            { Store: null } when !string.IsNullOrWhiteSpace(text) && text != this.template => (TodoSaveState.Unsaved, WindowStrings.Save_NotInFile_Tip),
            { Store: null } => (TodoSaveState.None, string.Empty),
            _ when changed && (!Autosave || this.HasConflict) => (TodoSaveState.Unsaved, WindowStrings.Save_Unsaved_Tip),
            _ => (TodoSaveState.Saved, string.Format(CultureInfo.CurrentCulture, WindowStrings.Save_Saved_Tip, this.Store!.Path)),
        };
        this.ViewModel.SaveState = state;
        this.ViewModel.SaveTip = tip;
    }

    private bool saveFailed;

    public bool IsActive
    {
        get => this.isActive;
        set => this.SetProperty(ref this.isActive, value);
    }

    // A pinned tab stays first and has no close button, so it can't be closed by accident.
    // Set by the sync: whether the sheet at this path, with this sync-encrypt value, leaves encrypted; null when it
    // isn't synced (sync off, or a sheet outside the library).
    public static Func<string?, string?, bool?>? EncryptionRule { get; set; }

    // The sheet syncs encrypted: a lock on its tab.
    public bool IsEncrypted => this.isEncrypted;

    private bool isEncrypted;

    public string? SyncEncryptValue => this.ViewModel.Document.Header.Settings.TryGetValue(TodoSettings.SyncEncrypt, out string? value) ? value : null;

    public void RefreshEncrypted()
    {
        bool now = EncryptionRule?.Invoke(this.FilePath, this.SyncEncryptValue) == true;
        if (now != this.isEncrypted)
        {
            this.isEncrypted = now;
            this.OnPropertyChanged(nameof(this.IsEncrypted));
        }

        this.OnPropertyChanged(nameof(this.ToolTip));
    }

    public bool IsPinned
    {
        get => this.isPinned;
        set => this.SetProperty(ref this.isPinned, value);
    }

    private bool isPinned;

    // Set when the file changed on disk while this sheet had edits not saved yet.
    public string? Conflict
    {
        get => this.conflict;
        private set
        {
            if (this.SetProperty(ref this.conflict, value))
            {
                this.OnPropertyChanged(nameof(this.HasConflict));
                this.ScheduleSaveState();
            }
        }
    }

    public bool HasConflict => this.conflict != null;

    private string? damage;

    // The newest backup, offered while the sheet opened damaged.
    private FileInfo? restoreFrom;

    // Set when the sheet opened damaged: what happened and what can bring it back.
    public string? Damage
    {
        get => this.damage;
        private set
        {
            if (this.SetProperty(ref this.damage, value))
            {
                this.OnPropertyChanged(nameof(this.HasDamage));
                this.OnPropertyChanged(nameof(this.CanRestore));
                this.OnPropertyChanged(nameof(this.RestoreLabel));
            }
        }
    }

    public bool HasDamage => this.damage != null;

    public bool CanRestore => this.HasDamage && this.restoreFrom != null;

    public string RestoreLabel => this.restoreFrom == null ? string.Empty : string.Format(CultureInfo.CurrentCulture, WindowStrings.Restore_Label, this.restoreFrom.LastWriteTime.ToString("g", CultureInfo.CurrentCulture));

    private void ReportDamage(bool emptied)
    {
        this.restoreFrom = this.Store == null ? null : TodoBackups.Of(this.Store.Path).FirstOrDefault();
        bool copy = this.restoreFrom != null;
        this.Damage = emptied
            ? copy ? WindowStrings.Damage_Emptied_Copy : WindowStrings.Damage_Emptied_NoCopy
            : copy ? WindowStrings.Damage_Nul_Copy : WindowStrings.Damage_Nul_NoCopy;
    }

    // Brings the backup back as an edit, so Ctrl+Z still returns to the damaged text, and saves it.
    public void RestoreBackup()
    {
        if (this.restoreFrom is not { } backup)
        {
            return;
        }

        try
        {
            this.View.ReplaceText(TodoBackups.Read(backup.FullName));
            this.WaitForBackgroundSave();
            this.Store?.UseEncodingOf(backup.FullName);
            this.Damage = null;

            // An explicit choice: written like Keep mine, over whatever is on disk, even while a conflict is shown.
            this.KeepMine();
            this.ViewModel.Status = string.Format(CultureInfo.CurrentCulture, WindowStrings.Restore_Done_Status, backup.LastWriteTime.ToString("g", CultureInfo.CurrentCulture));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            this.ViewModel.Status = string.Format(CultureInfo.CurrentCulture, WindowStrings.Restore_Failed_Status, ex.Message);
        }
    }

    public void DismissDamage() => this.Damage = null;

    // The autosave in flight, written off the UI thread: forcing a save to disk takes tens of milliseconds on a large
    // sheet, which typing would feel.
    private Task<bool>? saving;

    private void SaveInBackground()
    {
        this.saveTimer.Stop();
        if (this.Store is not { } store || this.HasConflict)
        {
            return;
        }

        // One write at a time, in order: the next tick takes the newest text.
        if (this.saving is { IsCompleted: false })
        {
            this.saveTimer.Start();
            return;
        }

        string text = this.ViewModel.Text;
        Task<bool> task = Task.Run(() => store.Save(text));
        this.saving = task;
        task.ContinueWith(done => Dispatcher.UIThread.Post(() => this.OnSavedInBackground(done)), TaskScheduler.Default);
    }

    private void OnSavedInBackground(Task<bool> done)
    {
        if (this.Store == null || done != this.saving)
        {
            return;
        }

        if (done.Exception?.InnerException is { } ex)
        {
            if (ex is not (IOException or UnauthorizedAccessException))
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(ex);
            }

            this.saveFailed = true;
            this.ViewModel.Status = string.Format(CultureInfo.CurrentCulture, WindowStrings.Save_Retrying_Status, ex.Message);
            this.RefreshSaveState();
            this.saveTimer.Start();
        }
        else if (done.Result)
        {
            this.saveFailed = false;
            this.ViewModel.Status = Devolutions.Todomark.Views.TodoWorkspaceViewModel.SavedStatus;
            this.RefreshDirty();
        }
        else if (!this.HasConflict)
        {
            this.TakeDiskVersion(this.Store.ReadDisk());
        }
    }

    // A save found the disk changed. A damaged version waits for the user, as when the watcher sees it; another merges
    // with the edits here, or waits for the user when the same lines changed.
    private void TakeDiskVersion(string theirs)
    {
        if (this.LooksDamagedOnDisk(theirs))
        {
            this.saveTimer.Stop();
            this.pendingDiskText = theirs;
            this.Conflict = DamagedOnDiskText;
        }
        else if (!this.TryMerge(theirs))
        {
            this.Conflict = ConflictText;
        }
    }

    // NUL characters, or the disk emptied while the editor holds text: never taken in on its own, since the next autosave
    // would make the damage permanent.
    private bool LooksDamagedOnDisk(string text) => TodoBackups.LooksDamaged(text) || (text.Length == 0 && this.ViewModel.Text.Trim().Length > 0);

    // Waits for the autosave in flight, so it can never land after, and over, the text saved now.
    public void WaitForBackgroundSave()
    {
        try
        {
            this.saving?.Wait();
        }
        catch (AggregateException)
        {
            // Reported by its continuation; the save that follows writes the newest text anyway.
        }
    }

    public void SaveNow()
    {
        this.saveTimer.Stop();
        if (this.Store == null || this.HasConflict)
        {
            return;
        }

        this.WaitForBackgroundSave();
        try
        {
            if (this.Store.Save(this.ViewModel.Text))
            {
                this.saveFailed = false;
                this.ViewModel.Status = Devolutions.Todomark.Views.TodoWorkspaceViewModel.SavedStatus;
                this.RefreshDirty();
            }
            else
            {
                this.TakeDiskVersion(this.Store.ReadDisk());
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            this.saveFailed = true;
            this.ViewModel.Status = string.Format(CultureInfo.CurrentCulture, WindowStrings.Save_Retrying_Status, ex.Message);
            this.RefreshSaveState();
            this.saveTimer.Start();
        }
    }

    // The user keeps the disk version: their unsaved edits are dropped.
    public void UseDiskVersion()
    {
        if (this.Store == null)
        {
            return;
        }

        this.WaitForBackgroundSave();
        string text = this.pendingDiskText ?? this.Store.Load();
        this.Store.Accept(text);
        this.Conflict = null;
        this.pendingDiskText = null;
        this.View.LoadText(text);
        this.ViewModel.Status = WindowStrings.Conflict_Reloaded_Status;
        this.RefreshDirty();
    }

    // The user keeps their edits: they overwrite the disk version.
    public void KeepMine()
    {
        if (this.Store == null)
        {
            return;
        }

        this.Conflict = null;
        this.pendingDiskText = null;
        this.WaitForBackgroundSave();
        this.Store.Save(this.ViewModel.Text, force: true);
        this.ViewModel.Status = WindowStrings.Conflict_KeptMine_Status;
        this.RefreshDirty();
    }

    public void Dispose()
    {
        this.SaveIfAutosave();
        if (this.backupTimer.IsEnabled)
        {
            this.WriteBackup();
        }

        this.saveTimer.Stop();
        this.archiveTimer.Stop();
        this.Store?.Dispose();
    }

    private static string ConflictText => WindowStrings.Conflict_Text;

    private static string DamagedOnDiskText => WindowStrings.Conflict_Damaged_Text;

    // Combines the disk version with unsaved edits when they touch different lines, then saves the result.
    private bool TryMerge(string theirs)
    {
        if (this.Store == null)
        {
            return false;
        }

        this.WaitForBackgroundSave();
        string? merged = TodoMerge.Merge(this.Store.BaseText, this.ViewModel.Text, theirs);
        if (merged == null)
        {
            return false;
        }

        this.Store.Accept(theirs);
        this.View.ReplaceText(merged);
        this.saveTimer.Stop();

        // With autosave off the merged text stays in the editor, unsaved, until the user saves.
        if (Autosave)
        {
            this.Store.Save(merged);
        }

        this.ViewModel.Status = WindowStrings.Conflict_Merged_Status;
        this.RefreshDirty();
        return true;
    }

    private static string TrimExtension(string name)
    {
        return name.EndsWith(".todo.txt", StringComparison.OrdinalIgnoreCase) ? name[..^9] : Path.GetFileNameWithoutExtension(name);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(TodoWorkspaceViewModel.Text))
        {
            return;
        }

        this.RefreshDirty();
        this.RefreshEncrypted();
        if (this.BackupId != null)
        {
            this.backupTimer.Stop();
            this.backupTimer.Start();
        }

        if (this.Store != null && Autosave)
        {
            this.saveTimer.Stop();
            this.saveTimer.Start();
        }
    }

    private void OnChangedOnDisk(string text)
    {
        // Our own autosave may still be writing: what is on disk is only known once it is done.
        this.WaitForBackgroundSave();
        if (text == this.ViewModel.Text)
        {
            this.Store?.Accept(text);
            return;
        }

        // Never taken in on its own: the next autosave would make the damage permanent. The user chooses.
        if (this.LooksDamagedOnDisk(text))
        {
            this.saveTimer.Stop();
            this.pendingDiskText = text;
            this.Conflict = DamagedOnDiskText;
            return;
        }

        // Unsaved edits (a pending autosave, or any edit while autosave is off) merge with the disk version or wait.
        if (this.saveTimer.IsEnabled || this.HasConflict || this.IsDirty)
        {
            if (!this.HasConflict && this.TryMerge(text))
            {
                return;
            }

            this.pendingDiskText = text;
            this.Conflict = ConflictText;
            return;
        }

        // The smallest change keeps the scroll position, the caret and undo, so an agent's edit can be undone with Ctrl+Z.
        int changed = TodoMerge.ChangedLineCount(this.ViewModel.Text, text);
        this.Store?.Accept(text);
        this.View.ReplaceText(text);
        this.saveTimer.Stop();
        this.RefreshDirty();
        this.ViewModel.Status = Plural.Pick(changed, WindowStrings.Disk_Updated_One, WindowStrings.Disk_Updated_Other);
    }
}
