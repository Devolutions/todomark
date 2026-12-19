namespace Devolutions.Todomark.Mobile;

using System;
using System.Globalization;
using System.IO;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Devolutions.Todomark.Mobile.Resources;

// The Android side of the main view: documents are content:// addresses, read through the content resolver.
public sealed partial class MainView
{
    private static Android.Content.Context Context => Android.App.Application.Context;

    private static Android.Net.Uri ToAndroid(IStorageItem item) => Android.Net.Uri.Parse(item.Path.AbsoluteUri)!;

    private partial void OpenPending()
    {
        if (App.PendingOpen is { } uri)
        {
            App.PendingOpen = null;
            Dispatcher.UIThread.Post(() => this.OpenUri(uri, keepAccess: false));
        }
    }

    private partial bool TryOpenLastDocument(string last)
    {
        if (!last.StartsWith("content:", StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            this.Show(MobileSheet.OpenDocument(ContentDocument.Open(Context, Android.Net.Uri.Parse(last)!, keepAccess: false), this.settings.Me));
            return true;
        }
        catch (Exception ex) when (ex is Java.Lang.Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // Its access was taken back, or it was deleted: the app's own sheet opens instead.
            return false;
        }
    }

    public void OpenUri(Android.Net.Uri uri, bool keepAccess)
    {
        try
        {
            ContentDocument document = ContentDocument.Open(Context, uri, keepAccess);
            if (!document.IsSheet)
            {
                this.Status(string.Format(CultureInfo.CurrentCulture, AppStrings.Status_NotASheet, document.Name));
                return;
            }

            this.Show(MobileSheet.OpenDocument(document, this.settings.Me));
            this.settings.LastSheet = keepAccess ? document.Uri : this.settings.LastSheet;
            this.settings.Save();
        }
        catch (Exception ex) when (ex is Java.Lang.Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            this.Status(string.Format(CultureInfo.CurrentCulture, AppStrings.Status_OpenFailed, ex.Message));
        }
    }

    private partial void OpenPicked(IStorageFile file) => this.OpenUri(ToAndroid(file), keepAccess: true);

    private partial ISheetDocument DocumentOf(IStorageFile file) => ContentDocument.Open(Context, ToAndroid(file), keepAccess: false);

    private partial string WriteCopy(IStorageFile target, string text)
    {
        ContentDocument.WriteCopy(Context, ToAndroid(target), text);
        return ContentDocument.NameOf(Context, ToAndroid(target));
    }
}
