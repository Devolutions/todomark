namespace Devolutions.Todomark.Mobile;

using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Threading;
using Devolutions.Todomark.Mobile.Resources;
using Devolutions.Todomark.Views;

// Where a sheet's text is kept: a file in the app's own storage, or a document another app or the system picker handed
// over: on Android a content:// address read and written through the content resolver, on iOS a file reached with
// the access the system granted to it.
public interface ISheetDocument
{
    string Name { get; }

    // What reopens it at the next start (Android's content:// address, an iOS bookmark); null when nothing can.
    string? Uri { get; }

    bool CanWrite { get; }

    string Read();

    void Write(string text);
}

// One open sheet: its editor, and a save a moment after each change, like the desktop app's autosave. Saves run off
// the UI thread, one at a time, the newest text each time.
public sealed class MobileSheet : IDisposable
{
    private readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };

    private Task? saving;

    private bool saveFailed;

    private MobileSheet(string me)
    {
        this.ViewModel = new TodoWorkspaceViewModel { Me = me };
        this.View = new TodoWorkspaceView { DataContext = this.ViewModel };
        this.saveTimer.Tick += (_, _) => this.SaveInBackground();
    }

    // A sheet in the app's storage. Only this app writes there, but the file store still never overwrites a version it
    // did not read, and keeps the backups the desktop app keeps.
    public static MobileSheet OpenLocal(string path, string me)
    {
        MobileSheet sheet = new(me) { Store = new TodoFileStore(path) };
        string text = sheet.Store.Load();
        // The sync (or anything else) writing the file: taken in, merged with edits not saved yet.
        sheet.Store.ChangedOnDisk += (_, _) => Dispatcher.UIThread.Post(sheet.TakeDisk);
        sheet.View.LoadText(text);
        if (TodoCleanDay.Run(sheet.ViewModel.Document, DateTime.Now) is { } cleaned)
        {
            sheet.View.ReplaceText(string.Join(sheet.ViewModel.Document.Eol, cleaned));
        }

        sheet.Start();
        return sheet;
    }

    public static MobileSheet OpenDocument(ISheetDocument document, string me)
    {
        MobileSheet sheet = new(me) { Document = document };
        sheet.lastWritten = document.Read();
        sheet.View.LoadText(sheet.lastWritten);
        sheet.ViewModel.Status = string.Format(CultureInfo.CurrentCulture, document.CanWrite ? AppStrings.Status_Opened : AppStrings.Status_ReadOnly, document.Name);
        sheet.Start();
        return sheet;
    }

    private void Start()
    {
        this.ViewModel.FilePath = this.Store?.Path;
        this.ViewModel.PropertyChanged += this.OnViewModelPropertyChanged;
        this.RefreshSaveState();
    }

    public TodoWorkspaceViewModel ViewModel { get; }

    public TodoWorkspaceView View { get; }

    public TodoFileStore? Store { get; private init; }

    public ISheetDocument? Document { get; private init; }

    // The text last written to the document (a document has no file store to remember it).
    private string lastWritten = string.Empty;

    public string Title => this.Document?.Name is { } name ? TrimExtension(name) : this.Store is { } store ? TrimExtension(Path.GetFileName(store.Path)) : string.Empty;

    public bool IsDirty => this.Store != null ? this.ViewModel.Text != this.Store.BaseText : this.ViewModel.Text != this.lastWritten;

    public static string TrimExtension(string name) => name.EndsWith(".todomark", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".todo", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
        ? Path.GetFileNameWithoutExtension(name)
        : name;

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(TodoWorkspaceViewModel.Text))
        {
            return;
        }

        this.RefreshSaveState();
        if (this.CanSave)
        {
            this.saveTimer.Stop();
            this.saveTimer.Start();
        }
    }

    private bool CanSave => !this.removed && (this.Store != null || this.Document is { CanWrite: true });

    private bool removed;

    // Its file was removed by a sync: never written back there (that would bring it back on every device). Edits not
    // saved yet are kept aside, with the replaced versions.
    public void Removed()
    {
        this.saveTimer.Stop();
        if (this.IsDirty)
        {
            this.KeepReplaced(this.ViewModel.Text);
        }

        this.removed = true;
    }

    private void SaveInBackground()
    {
        this.saveTimer.Stop();
        if (!this.CanSave)
        {
            return;
        }

        if (this.saving is { IsCompleted: false })
        {
            this.saveTimer.Start();
            return;
        }

        string text = this.ViewModel.Text;
        Task<bool> task = Task.Run(() => this.Write(text));
        this.saving = task;
        task.ContinueWith(done => Dispatcher.UIThread.Post(() => this.OnSaved(done)), TaskScheduler.Default);
    }

    // False when the file changed on disk since it was read: then the disk version is taken in.
    private bool Write(string text)
    {
        if (this.Store != null)
        {
            return this.Store.Save(text);
        }

        if (text != this.lastWritten)
        {
            // Another device or a sync app may have written it since: then that version is not overwritten.
            string current = this.Document!.Read();
            if (current != this.lastWritten)
            {
                this.theirs = current;
                return false;
            }

            this.Document.Write(text);
            this.lastWritten = text;
        }

        return true;
    }

    // The document's text found changed by a save, taken in on the UI thread.
    private string? theirs;

    // Back in the app: a document changed elsewhere meanwhile is read again, when nothing typed here waits to be saved.
    public void Refresh()
    {
        if (this.Document == null || this.IsDirty || this.saving is { IsCompleted: false })
        {
            return;
        }

        try
        {
            string current = this.Document.Read();
            if (current != this.lastWritten)
            {
                this.lastWritten = current;
                this.View.ReplaceText(current);
                this.ViewModel.Status = string.Format(CultureInfo.CurrentCulture, AppStrings.Status_ChangedOutside, this.Title);
                this.RefreshSaveState();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException || MobilePlatform.IsError(ex))
        {
            // Gone or no longer readable: the text here stays, and its next save reports why it fails.
        }
    }

    // A sheet of the app's own written here: for the sync, which pushes it after a moment.
    public event Action? Saved;

    // The file changed under the open sheet (a sync brought another device's edits): taken in when nothing waits to be
    // saved here, otherwise merged line by line with what was typed. A merge that can't be made keeps the edits here,
    // and the other version stays in the sync's conflict lines and the file store's backups.
    public void TakeDisk()
    {
        if (this.Store is not { } store || !store.Exists)
        {
            return;
        }

        try
        {
            this.saving?.Wait();
        }
        catch (AggregateException)
        {
            // Reported by its continuation.
        }

        string theirs = store.ReadDisk();
        if (theirs == store.BaseText || TodoBackups.LooksDamaged(theirs))
        {
            return;
        }

        if (theirs == this.ViewModel.Text)
        {
            store.Accept(theirs);
            this.RefreshSaveState();
            return;
        }

        if (!this.IsDirty)
        {
            store.Accept(theirs);
            this.View.ReplaceText(theirs);
        }
        else if (TodoMerge.Merge(store.BaseText, this.ViewModel.Text, theirs) is { } merged)
        {
            store.Accept(theirs);
            this.View.ReplaceText(merged);
        }
        else
        {
            this.KeepReplaced(this.ViewModel.Text);
            store.Accept(theirs);
            this.View.ReplaceText(theirs);
        }

        this.ViewModel.Status = string.Format(CultureInfo.CurrentCulture, AppStrings.Status_ChangedOutside, this.Title);
        this.RefreshSaveState();
    }

    // The edits a newer version of a document replaced, kept in the app's storage like the file store's backups.
    private void KeepReplaced(string mine)
    {
        try
        {
            string folder = Path.Combine(MobileSettings.Root, "replaced");
            Directory.CreateDirectory(folder);
            string name = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + " " + this.Title + ".todomark";
            TodoFileStore.WriteTextSafely(Path.Combine(folder, name), mine);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            App.Log(ex);
        }
    }

    private void OnSaved(Task<bool> done)
    {
        if (done != this.saving)
        {
            return;
        }

        if (done.Exception?.InnerException is { } ex)
        {
            this.saveFailed = true;
            this.ViewModel.Status = string.Format(CultureInfo.CurrentCulture, AppStrings.Status_SaveFailed, ex.Message);
            this.RefreshSaveState();
            this.saveTimer.Start();
        }
        else if (done.Result)
        {
            this.saveFailed = false;
            this.ViewModel.Status = TodoWorkspaceViewModel.SavedStatus;
            this.RefreshSaveState();
            this.Saved?.Invoke();
        }
        else if (this.Store != null)
        {
            // Changed by someone else (a sync, a backup restored by hand): merged with the edits here, or, when the two
            // can't be merged, theirs is taken and the edits here are kept aside.
            this.TakeDisk();
        }
        else
        {
            this.TakeTheirs();
        }
    }

    // The same for a document: theirs wins, and the text typed here is kept aside.
    private void TakeTheirs()
    {
        if (this.theirs is not { } theirs)
        {
            return;
        }

        this.theirs = null;
        this.KeepReplaced(this.ViewModel.Text);
        this.lastWritten = theirs;
        this.View.ReplaceText(theirs);
        this.ViewModel.Status = string.Format(CultureInfo.CurrentCulture, AppStrings.Status_ChangedOutside, this.Title);
        this.RefreshSaveState();
    }

    // Before the app goes to the background, where Android may end it without warning.
    public void SaveNow()
    {
        this.saveTimer.Stop();
        try
        {
            this.saving?.Wait();
        }
        catch (AggregateException)
        {
            // Reported by its continuation; the save below writes the newest text anyway.
        }

        if (!this.CanSave || !this.IsDirty)
        {
            return;
        }

        try
        {
            if (this.Write(this.ViewModel.Text))
            {
                this.saveFailed = false;
                this.ViewModel.Status = TodoWorkspaceViewModel.SavedStatus;
                this.Saved?.Invoke();
            }
            else
            {
                this.TakeTheirs();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException || MobilePlatform.IsError(ex))
        {
            this.saveFailed = true;
            this.ViewModel.Status = string.Format(CultureInfo.CurrentCulture, AppStrings.Status_SaveFailed, ex.Message);
        }

        this.RefreshSaveState();
    }

    private void RefreshSaveState()
    {
        this.ViewModel.SaveState = this.saveFailed ? TodoSaveState.Failed
            : !this.CanSave ? (this.ViewModel.Text != this.lastWritten ? TodoSaveState.Unsaved : TodoSaveState.None)
            : TodoSaveState.Saved;
        this.ViewModel.SaveTip = this.Store?.Path ?? this.Document?.Name ?? string.Empty;
    }

    public void Dispose()
    {
        this.saveTimer.Stop();
        this.ViewModel.PropertyChanged -= this.OnViewModelPropertyChanged;
        this.Store?.Dispose();
    }
}
