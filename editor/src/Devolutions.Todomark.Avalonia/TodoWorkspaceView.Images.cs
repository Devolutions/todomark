namespace Devolutions.Todomark.Views;

using System;
using System.IO;
using System.Threading.Tasks;
using Devolutions.Todomark.Views.Resources;
using static Devolutions.Todomark.Views.ViewText;
using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Controls.Primitives;
using global::Avalonia.Input.Platform;
using global::Avalonia.Layout;
using global::Avalonia.Media;
using global::Avalonia.Media.Imaging;
using global::Avalonia.Platform.Storage;

// Images: a pasted picture is saved beside the sheet ("set images") and linked as [[folder/paste-….png]]; opening such a
// link shows the picture in a popup instead of looking for a sheet.
public partial class TodoWorkspaceView
{
    private async Task PasteImage(IClipboard clipboard)
    {
        if (this.viewModel == null)
        {
            return;
        }

        using Bitmap? bitmap = await clipboard.TryGetBitmapAsync();
        if (bitmap == null)
        {
            return;
        }

        if (this.viewModel.FilePath is not { } sheet)
        {
            this.viewModel.Status = ViewStrings.Status_SaveSheetFirst;
            return;
        }

        this.viewModel.SetText(this.Editor.Text);
        (string path, string link) = TodoImages.PastePath(this.viewModel.Document, sheet, this.viewModel.Now, File.Exists);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await using (FileStream stream = new(path, FileMode.CreateNew, FileAccess.Write))
            {
                bitmap.Save(stream, PngBitmapEncoderOptions.Default);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            this.viewModel.Status = Fmt(ViewStrings.Status_ImageNotSaved, ex.Message);
            return;
        }

        // A space keeps the link apart from text typed right before it.
        int at = this.Editor.SelectionStart;
        string before = at > 0 ? this.Editor.Document.GetText(at - 1, 1) : string.Empty;
        string insert = (before.Length > 0 && !char.IsWhiteSpace(before[0]) ? " " : string.Empty) + link;
        this.Editor.Document.Replace(at, this.Editor.SelectionLength, insert);
        this.Editor.TextArea.Caret.BringCaretToView();
        this.viewModel.Status = Fmt(ViewStrings.Status_ImageSaved, Path.GetFileName(path));
    }

    // The full path of the image a link points to, when it is an image that exists.
    private string? ImageFile(TodoSheetLink link) =>
        TodoImages.ImageTarget(link) is { } target && this.viewModel != null ? TodoLinks.ResolveFile(target, this.viewModel.FilePath) : null;

    private static Bitmap? LoadImage(string path, int width)
    {
        try
        {
            return DecodeAtMost(path, width);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    // Decoded at its own size, or down to width pixels when wider: DecodeToWidth alone would enlarge a small picture.
    internal static Bitmap DecodeAtMost(string path, int width)
    {
        using (FileStream probe = File.OpenRead(path))
        {
            Bitmap natural = new(probe);
            if (natural.PixelSize.Width <= width)
            {
                return natural;
            }

            natural.Dispose();
        }

        using FileStream stream = File.OpenRead(path);
        return Bitmap.DecodeToWidth(stream, width);
    }

    // A picture no wider than maxWidth, for a tooltip, a card or the preview popup; null when the file cannot be read.
    internal static Control? ImageControl(string path, double maxWidth, double maxHeight)
    {
        Bitmap? bitmap = LoadImage(path, (int)Math.Ceiling(maxWidth * 2));
        // Shrunk to fit, never blown up past its own size.
        return bitmap == null ? null : new Image { Source = bitmap, MaxWidth = maxWidth, MaxHeight = maxHeight, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left };
    }

    private void ShowImagePreview(string path)
    {
        // Within the flyout's own maximum width, which would otherwise crop a wide picture.
        Control? image = ImageControl(path, 420, 360);
        Button open = new() { Content = ViewStrings.Image_OpenDefault };
        TextBlock name = new() { Text = Path.GetFileName(path), FontSize = 12, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        Flyout flyout = new()
        {
            Placement = PlacementMode.Pointer,
            Content = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    image ?? new TextBlock { Text = ViewStrings.Image_Unreadable },
                    new DockPanel { Children = { name, open } },
                },
            },
        };
        open.Click += (_, _) =>
        {
            flyout.Hide();
            _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchFileInfoAsync(new FileInfo(path));
        };
        flyout.ShowAt(this.Editor.TextArea.TextView, showAtPointer: true);
    }
}
