namespace Devolutions.Todomark.Mobile;

using System.Linq;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

public partial class App
{
    // "Open with > Todomark" in Files or another app, or a tap on a sheet there: the system hands the file over, with
    // the access to read and write it where it is.
    partial void OnActivated(ActivatedEventArgs e)
    {
        if (e is FileActivatedEventArgs opened && opened.Files.OfType<IStorageFile>().FirstOrDefault() is { } file)
        {
            Dispatcher.UIThread.Post(() => this.MainView?.OpenFile(file));
        }
    }
}
