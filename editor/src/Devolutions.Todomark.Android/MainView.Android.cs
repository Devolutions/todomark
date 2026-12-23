namespace Devolutions.Todomark.Mobile;

using System;
using System.Globalization;
using System.IO;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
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
        if (uri.Scheme == Devolutions.Todomark.Sync.SyncInvite.Scheme)
        {
            // Not a file: the computer's sync setup, from its code.
            this.OpenSyncLink(uri.ToString() ?? string.Empty);
            return;
        }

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
            this.SetScreen(Screen.List);
        }
        catch (Exception ex) when (ex is Java.Lang.Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            this.Status(string.Format(CultureInfo.CurrentCulture, AppStrings.Status_OpenFailed, ex.Message));
        }
    }

    private partial void OpenPicked(IStorageFile file) => this.OpenUri(ToAndroid(file), keepAccess: true);

    private partial async System.Threading.Tasks.Task<byte[]?> TakePhoto() => MainActivity.Current is { } activity ? await activity.TakePhoto() : null;

    private partial ISheetDocument DocumentOf(IStorageFile file) => ContentDocument.Open(Context, ToAndroid(file), keepAccess: false);

    private partial string WriteCopy(IStorageFile target, string text)
    {
        ContentDocument.WriteCopy(Context, ToAndroid(target), text);
        return ContentDocument.NameOf(Context, ToAndroid(target));
    }

    // The app draws edge to edge, so Android lays the keyboard over it without resizing the window: the view's
    // content ends where the keyboard starts, which keeps the line being typed and its bar of keys in sight.
    partial void OnAttachedTo(TopLevel top)
    {
        if (this.Content is Control content and not InputPaneAwareDecorator)
        {
            this.Content = null;
            this.Content = new InputPaneAwareDecorator { Behavior = InputPaneAwareBehavior.Resize, Child = content };
        }

        // Once per window: Android gives the app a new one when it comes back after Back took it away.
        if (top.InputPane is { } keyboard && !ReferenceEquals(this.keyboardWatched, top))
        {
            this.keyboardWatched = top;
            keyboard.StateChanged += (_, e) =>
            {
                // Once laid out at its new height, what is being typed in is scrolled back into sight.
                if (e.NewState == InputPaneState.Open)
                {
                    DispatcherTimer.RunOnce(
                        () =>
                        {
                            if (this.sheet?.View.TextEditor is { } editor && editor.TextArea.IsKeyboardFocusWithin)
                            {
                                editor.TextArea.Caret.BringCaretToView();
                            }
                            else if (top.FocusManager?.GetFocusedElement() is Control focused)
                            {
                                focused.BringIntoView();
                            }
                        },
                        e.AnimationDuration + TimeSpan.FromMilliseconds(50));
                }
            };
        }
    }

    private TopLevel? keyboardWatched;
}
