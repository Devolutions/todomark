namespace Devolutions.Todomark.Desktop;

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Devolutions.Todomark.Desktop.Resources;
using Devolutions.Todomark.Sync;
using Devolutions.Todomark.Sync.Encryption;
using Devolutions.Todomark.Sync.GitHub;

// Settings > Sync > Add a phone: a QR code that holds the repository and the passphrase, and the key to the repository
// when asked, so nothing has to be typed on the phone. The code holds secrets: it shows for a minute, only while this
// window is in front, and is never copied anywhere.
internal sealed class SyncPhoneDialog : Window
{
    private static readonly TimeSpan Shown = TimeSpan.FromSeconds(60);

    private readonly QrView code = new() { Width = 300, Height = 300, [AutomationProperties.NameProperty] = SyncStrings.Phone_Code };
    private readonly StackPanel hidden = new() { Spacing = 8, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly DispatcherTimer timer = new() { Interval = Shown };
    private readonly RadioButton withoutKey = new() { GroupName = "phone", IsChecked = true, Content = Wrapped(SyncStrings.Phone_WithoutKey) };
    private readonly RadioButton withKey = new() { GroupName = "phone", Content = Wrapped(SyncStrings.Phone_WithKey) };
    private readonly DesktopSync sync;
    private readonly string owner;
    private readonly string repository;

    public SyncPhoneDialog(DesktopSync sync, DesktopSettings settings)
    {
        this.sync = sync;
        this.owner = settings.SyncOptions.GetValueOrDefault("owner") ?? string.Empty;
        this.repository = settings.SyncOptions.GetValueOrDefault("repository") ?? string.Empty;
        this.Title = SyncStrings.Phone_Title;
        this.Width = 460;
        this.SizeToContent = SizeToContent.Height;
        this.CanResize = false;
        this.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.ShowInTaskbar = false;

        Button show = new() { Content = SyncStrings.Phone_Show, HorizontalAlignment = HorizontalAlignment.Center };
        show.Click += (_, _) => this.ShowCode();
        this.hidden.Children.Add(new TextBlock { Text = SyncStrings.Phone_Hidden, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center });
        this.hidden.Children.Add(show);

        // The phone still needs a key when this computer has none to give (a sign-in kept elsewhere).
        this.withKey.IsEnabled = sync.Secrets.Has(GitHubSyncProvider.TokenSecret);
        this.withoutKey.IsCheckedChanged += (_, _) => this.ShowCode();

        TextBlock warning = new() { Text = SyncStrings.Phone_Warning, FontSize = 12, TextWrapping = TextWrapping.Wrap };
        warning.Bind(TextBlock.ForegroundProperty, warning.GetResourceObservable("text-danger", static v => v is Color c ? new SolidColorBrush(c) : v));
        Button close = new() { Content = SyncStrings.Phone_Close, IsDefault = true, IsCancel = true, MinWidth = 88, HorizontalAlignment = HorizontalAlignment.Right, HorizontalContentAlignment = HorizontalAlignment.Center, Classes = { "accent" } };
        close.Click += (_, _) => this.Close();

        this.Content = new StackPanel
        {
            Margin = new Thickness(22, 18),
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = string.Format(System.Globalization.CultureInfo.CurrentCulture, SyncStrings.Phone_Heading, this.owner + "/" + this.repository), FontSize = 17, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = SyncStrings.Phone_Intro, TextWrapping = TextWrapping.Wrap },
                this.withoutKey,
                this.withKey,
                new Border { Background = Brushes.White, CornerRadius = new CornerRadius(8), Width = 300, Height = 300, HorizontalAlignment = HorizontalAlignment.Center, Child = new Panel { Children = { this.code, this.hidden } } },
                warning,
                close,
            },
        };

        this.timer.Tick += (_, _) => this.HideCode();
        this.Opened += (_, _) => this.ShowCode();
        this.Deactivated += (_, _) => this.HideCode();
        this.Closed += (_, _) => this.HideCode();
    }

    private static TextBlock Wrapped(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };

    private void ShowCode()
    {
        string? passphrase = this.sync.Secrets.TryGet(EncryptedSyncProvider.PassphraseSecret);
        string? token = this.withKey.IsChecked == true ? this.sync.Secrets.TryGet(GitHubSyncProvider.TokenSecret) : null;
        this.code.Code = QrCode.Encode(new SyncInvite(this.owner, this.repository, passphrase, token).ToLink());
        this.code.IsVisible = true;
        this.hidden.IsVisible = false;
        this.timer.Stop();
        this.timer.Start();
    }

    // Nothing of it stays in memory to be drawn again.
    private void HideCode()
    {
        this.timer.Stop();
        this.code.Code = null;
        this.code.IsVisible = false;
        this.hidden.IsVisible = true;
    }

    // Dark squares on white, whatever the theme: that is what a camera reads best. The standard asks for four light
    // modules around the code.
    private sealed class QrView : Control
    {
        private const int Quiet = 4;

        private QrCode? shown;

        public QrCode? Code
        {
            get => this.shown;
            set
            {
                this.shown = value;
                this.InvalidateVisual();
            }
        }

        public override void Render(DrawingContext context)
        {
            if (this.shown is not { } qr)
            {
                return;
            }

            // Whole pixels per module: a blurred edge is harder to read than a smaller code.
            double scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
            int count = qr.Size + (2 * Quiet);
            double module = Math.Max(1, Math.Floor(Math.Min(this.Bounds.Width, this.Bounds.Height) * scale / count)) / scale;
            double left = (this.Bounds.Width - (module * qr.Size)) / 2;
            double top = (this.Bounds.Height - (module * qr.Size)) / 2;
            for (int y = 0; y < qr.Size; y++)
            {
                for (int x = 0; x < qr.Size; x++)
                {
                    if (qr[x, y])
                    {
                        context.FillRectangle(Brushes.Black, new Rect(left + (x * module), top + (y * module), module, module));
                    }
                }
            }
        }
    }
}
