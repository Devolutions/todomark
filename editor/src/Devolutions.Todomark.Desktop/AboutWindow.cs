namespace Devolutions.Todomark.Desktop;

using System;
using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

public sealed class AboutWindow : Window
{
    public const string SpecVersion = "draft 0.1";

    public AboutWindow()
    {
        this.Title = "About Todomark";
        this.Width = 420;
        this.SizeToContent = SizeToContent.Height;
        this.CanResize = false;
        this.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.ShowInTaskbar = false;

        string version = Version;

        // What a bug report needs, copied in one click.
        string details = "Todomark " + version + Environment.NewLine
            + "Format: spec " + SpecVersion + Environment.NewLine
            + ".NET " + Environment.Version + " · " + RuntimeInformation.OSDescription + " · " + RuntimeInformation.OSArchitecture;

        Button copy = new() { Content = "Copy details" };
        copy.Click += async (_, _) =>
        {
            if (this.Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(details);
                copy.Content = "Copied";
            }
        };

        Button close = new() { Content = "Close", IsDefault = true, IsCancel = true, MinWidth = 80 };
        close.Click += (_, _) => this.Close();

        this.Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 4,
            Children =
            {
                new Image
                {
                    Source = new Bitmap(AssetLoader.Open(new Uri("avares://Todomark/Assets/logo-64.png"))),
                    Width = 64,
                    Height = 64,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(0, 0, 0, 8),
                },
                new TextBlock { Text = "Todomark", FontSize = 20, FontWeight = FontWeight.Bold },
                new SelectableTextBlock { Text = "Version " + version, [AutomationProperties.NameProperty] = "Version" },
                new TextBlock { Text = "Plain-text to-do format, spec " + SpecVersion, Opacity = 0.75 },
                new TextBlock { Text = ".NET " + Environment.Version + " · " + RuntimeInformation.OSArchitecture, Opacity = 0.75 },
                new TextBlock { Text = "Copyright © Devolutions inc.", Opacity = 0.75, Margin = new Thickness(0, 8, 0, 0) },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Margin = new Thickness(0, 16, 0, 0),
                    Children = { copy, close },
                },
            },
        };

        this.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                this.Close();
            }
        };
    }

    public static string Version => typeof(AboutWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
}
