namespace Devolutions.Todomark.Desktop;

using System;
using System.ComponentModel;
using System.IO;
using Avalonia.Threading;
using Devolutions.Todomark.Views;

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
        this.saveTimer.Tick += (_, _) => this.SaveNow();
        if (backupId != null)
        {
            this.View.LoadText(File.ReadAllText(Path.Combine(BackupFolder, backupId + ".todomark")));
            this.ViewModel.Status = "Kept from last time, not saved to a file yet: Ctrl+S picks where it goes";
        }
        else if (newText != null)
        {
            this.View.LoadText(newText);
            this.template = newText;
            this.ViewModel.Status = "New sheet, not saved yet: Ctrl+S picks where it goes";
        }
        else if (path == null)
        {
            this.View.LoadText(TodoSample.Create(DateTime.Now));
            this.template = this.ViewModel.Text;
            this.ViewModel.Status = "Sample sheet, not saved: File > Save as keeps it";
        }
        else
        {
            this.Store = new TodoFileStore(path);
            this.ViewModel.FilePath = this.Store.Path;
            this.Store.ChangedOnDisk += (_, text) => Dispatcher.UIThread.Post(() => this.OnChangedOnDisk(text));
            this.View.LoadText(this.Store.Load());
            if (TodoCleanDay.Run(this.ViewModel.Document, DateTime.Now) is { } cleaned)
            {
                this.View.ReplaceText(string.Join(this.ViewModel.Document.Eol, cleaned));
            }

            this.ViewModel.Status = "Opened " + this.Store.Path;
        }

        this.startText = this.ViewModel.Text;
        this.ViewModel.PropertyChanged += this.OnViewModelPropertyChanged;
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
        }
    }

    // `set archive-after` moves old closed tasks out; the sheet then reloads from disk like any outside change.
    private readonly DispatcherTimer archiveTimer = new() { Interval = TimeSpan.FromMinutes(15) };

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
                this.ViewModel.Status = "Archived " + moved + (moved == 1 ? " closed task" : " closed tasks");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            this.ViewModel.Status = "Archive skipped: " + ex.Message;
        }
    }

    public TodoFileStore? Store { get; }

    public TodoWorkspaceViewModel ViewModel { get; }

    public TodoWorkspaceView View { get; }

    public string? FilePath => this.Store?.Path;

    // A sheet made with New that has no file yet; Save asks where to put it.
    public bool IsNew { get; }

    // Untitled sheets are told apart by a number, like Notepad++'s "new 1"; the window gives the lowest one free.
    public int UntitledNumber { get; set; } = 1;

    public string Title => this.IsNew ? "Untitled " + this.UntitledNumber : this.Store == null ? "Sample" : TrimExtension(Path.GetFileName(this.Store.Path));

    public string ToolTip => (this.Store?.Path ?? "Not saved anywhere") + (this.IsDirty ? "\nChanges not saved: Ctrl+S" : string.Empty);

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
            File.WriteAllText(target + ".tmp", this.ViewModel.Text);
            File.Move(target + ".tmp", target, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            this.ViewModel.Status = "Could not keep a copy of this sheet: " + ex.Message;
        }
    }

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
    }

    public bool IsActive
    {
        get => this.isActive;
        set => this.SetProperty(ref this.isActive, value);
    }

    // Set when the file changed on disk while this sheet had edits not saved yet.
    public string? Conflict
    {
        get => this.conflict;
        private set
        {
            if (this.SetProperty(ref this.conflict, value))
            {
                this.OnPropertyChanged(nameof(this.HasConflict));
            }
        }
    }

    public bool HasConflict => this.conflict != null;

    public void SaveNow()
    {
        this.saveTimer.Stop();
        if (this.Store == null || this.HasConflict)
        {
            return;
        }

        try
        {
            if (this.Store.Save(this.ViewModel.Text))
            {
                this.ViewModel.Status = "Saved";
                this.RefreshDirty();
            }
            else if (!this.TryMerge(this.Store.ReadDisk()))
            {
                this.Conflict = ConflictText;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            this.ViewModel.Status = "Not saved, retrying: " + ex.Message;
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

        string text = this.pendingDiskText ?? this.Store.Load();
        this.Store.Accept(text);
        this.Conflict = null;
        this.pendingDiskText = null;
        this.View.LoadText(text);
        this.ViewModel.Status = "Reloaded the version on disk";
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
        this.Store.Save(this.ViewModel.Text, force: true);
        this.ViewModel.Status = "Saved your version over the one on disk";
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

    private const string ConflictText = "This sheet changed on disk while you were editing, on the same lines you changed. Your edits are kept here, not saved yet.";

    // Combines the disk version with unsaved edits when they touch different lines, then saves the result.
    private bool TryMerge(string theirs)
    {
        if (this.Store == null)
        {
            return false;
        }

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

        this.ViewModel.Status = "Merged the changes made on disk with yours";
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
        if (text == this.ViewModel.Text)
        {
            this.Store?.Accept(text);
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
        this.ViewModel.Status = "Updated from disk: " + changed + (changed == 1 ? " line" : " lines") + " changed by another program  ·  Ctrl+Z undoes it";
    }
}
