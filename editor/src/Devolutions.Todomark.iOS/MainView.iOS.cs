namespace Devolutions.Todomark.Mobile;

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Devolutions.Todomark.Mobile.Resources;

// The iOS side of the main view: documents are files the system granted access to, found again by their bookmark.
public sealed partial class MainView
{
    // The document open at the last stop. Its bookmark is resolved by the window's storage provider, which exists only
    // once the view is on screen: until then the app's own sheet shows.
    private string? pendingBookmark;

    private partial bool TryOpenLastDocument(string last)
    {
        if (last.StartsWith(StorageDocument.BookmarkPrefix, StringComparison.Ordinal))
        {
            this.pendingBookmark = last[StorageDocument.BookmarkPrefix.Length..];
        }

        return false;
    }

    private partial void OpenPending()
    {
        if (this.pendingBookmark == null)
        {
            return;
        }

        Dispatcher.UIThread.Post(async () =>
        {
            // Null by now when a file was opened meanwhile (the app was started by "Open with"): that one stays.
            if (this.pendingBookmark is not { } bookmark)
            {
                return;
            }

            this.pendingBookmark = null;
            try
            {
                if (TopLevel.GetTopLevel(this)?.StorageProvider is { } storage && await storage.OpenFileBookmarkAsync(bookmark) is { } file)
                {
                    this.OpenFile(file, bookmark);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException || MobilePlatform.IsError(ex))
            {
                // Deleted, or its access was taken back: the app's own sheet stays.
            }
        });
    }

    // A file from the picker, from "Open with" or found again by its bookmark.
    public void OpenFile(IStorageFile file, string? bookmark = null)
    {
        this.pendingBookmark = null;
        try
        {
            // One of the app's own sheets, tapped in the Files app: opened as the sheet it is.
            if (OwnSheetName(file) is { } own)
            {
                this.OpenLocal(own);
                this.SetScreen(Screen.List);
                return;
            }

            StorageDocument document = new(file, bookmark ?? Bookmark(file));
            if (!document.IsSheet)
            {
                this.Status(string.Format(CultureInfo.CurrentCulture, AppStrings.Status_NotASheet, document.Name));
                return;
            }

            this.Show(MobileSheet.OpenDocument(document, this.settings.Me));
            this.settings.LastSheet = document.Uri ?? this.settings.LastSheet;
            this.settings.Save();

            // Picked or opened from another app: shown. Found again at the start, by its bookmark: Home stays first.
            if (bookmark == null)
            {
                this.SetScreen(Screen.List);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException || MobilePlatform.IsError(ex))
        {
            this.Status(string.Format(CultureInfo.CurrentCulture, AppStrings.Status_OpenFailed, ex.Message));
        }
    }

    // What finds the file again at the next start. None for a file the system only lent for this run.
    private static string? Bookmark(IStorageFile file)
    {
        try
        {
            return file.CanBookmark ? file.SaveBookmarkAsync().GetAwaiter().GetResult() : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException || MobilePlatform.IsError(ex))
        {
            return null;
        }
    }

    private static string? OwnSheetName(IStorageFile file)
    {
        if (file.TryGetLocalPath() is not { Length: > 0 } path || !path.EndsWith(".todomark", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return SameFolder(Path.GetDirectoryName(path), MobileSettings.SheetsFolder) ? Path.GetFileName(path) : null;
    }

    // The same folder is /var/... to one call and /private/var/... to another.
    private static bool SameFolder(string? one, string? other)
    {
        static string Plain(string? folder)
        {
            string trimmed = (folder ?? string.Empty).TrimEnd('/');
            return trimmed.StartsWith("/private/", StringComparison.Ordinal) ? trimmed["/private".Length..] : trimmed;
        }

        return Plain(one) == Plain(other);
    }

    // iOS draws the keyboard over the app (Android resizes the window instead): the view's content ends where the
    // keyboard starts, so the status bar and the line being typed stay in sight. Around the content rather than as
    // this view's own padding, which the window sets to keep clear of the notch and the home indicator.
    partial void OnAttachedTo(TopLevel top)
    {
        if (this.Content is Control content and not InputPaneAwareDecorator)
        {
            this.Content = null;
            this.Content = new InputPaneAwareDecorator { Behavior = InputPaneAwareBehavior.Resize, Child = content };
        }

        if (top.InputPane is { } keyboard && !ReferenceEquals(this.keyboardWatched, top))
        {
            this.keyboardWatched = top;
            keyboard.StateChanged += (_, e) =>
            {
                // Once laid out at its new height, the line with the caret is scrolled back into sight.
                if (e.NewState == InputPaneState.Open && this.sheet?.View.TextEditor is { } editor && editor.TextArea.IsKeyboardFocusWithin)
                {
                    DispatcherTimer.RunOnce(editor.TextArea.Caret.BringCaretToView, e.AnimationDuration + TimeSpan.FromMilliseconds(50));
                }
            };
        }
    }

    private TopLevel? keyboardWatched;

    // Whatever holds the keyboard lets go of it, even when the focus is already off the text.
    partial void PutKeyboardAway() =>
        UIKit.UIApplication.SharedApplication.SendAction(new ObjCRuntime.Selector("resignFirstResponder"), null, null, null);

    private partial void OpenPicked(IStorageFile file) => this.OpenFile(file);

    // The system's picker: the camera, or the photo library where there is none (the simulator).
    private partial Task<byte[]?> TakePhoto()
    {
        UIKit.UIViewController? host = UIKit.UIApplication.SharedApplication.ConnectedScenes.OfType<UIKit.UIWindowScene>()
            .SelectMany(static s => s.Windows).FirstOrDefault(static w => w.IsKeyWindow)?.RootViewController;
        if (host == null)
        {
            return Task.FromResult<byte[]?>(null);
        }

        while (host.PresentedViewController is { } above)
        {
            host = above;
        }

        TaskCompletionSource<byte[]?> done = new();
        UIKit.UIImagePickerController picker = new()
        {
            SourceType = UIKit.UIImagePickerController.IsSourceTypeAvailable(UIKit.UIImagePickerControllerSourceType.Camera)
                ? UIKit.UIImagePickerControllerSourceType.Camera
                : UIKit.UIImagePickerControllerSourceType.PhotoLibrary,
            AllowsEditing = false,
        };
        picker.FinishedPickingMedia += (_, e) =>
        {
            UIKit.UIImage? image = e.OriginalImage;
            picker.DismissViewController(true, null);
            done.TrySetResult(image == null ? null : Jpeg(image));
        };
        picker.Canceled += (_, _) =>
        {
            picker.DismissViewController(true, null);
            done.TrySetResult(null);
        };
        host.PresentViewController(picker, true, null);
        return done.Task;
    }

    // Drawn again upright (a photo keeps how the phone was held as a flag), at most 1600 points across, as JPEG.
    private static byte[]? Jpeg(UIKit.UIImage image)
    {
        double width = (double)image.Size.Width;
        double height = (double)image.Size.Height;
        double scale = Math.Min(1, 1600 / Math.Max(width, height));
        CoreGraphics.CGSize size = new(Math.Round(width * scale), Math.Round(height * scale));
        UIKit.UIGraphicsImageRendererFormat format = UIKit.UIGraphicsImageRendererFormat.DefaultFormat;
        format.Scale = 1;
        using UIKit.UIGraphicsImageRenderer renderer = new(size, format);
        UIKit.UIImage upright = renderer.CreateImage(_ => image.Draw(new CoreGraphics.CGRect(0, 0, size.Width, size.Height)));
        return upright.AsJPEG(0.85f)?.ToArray();
    }

    private partial ISheetDocument DocumentOf(IStorageFile file) => new StorageDocument(file, null);

    private partial string WriteCopy(IStorageFile target, string text)
    {
        StorageDocument.WriteCopy(target, text);
        return new StorageDocument(target, null).Name;
    }
}
