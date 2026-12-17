namespace Devolutions.Todomark.Desktop;

using System;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Devolutions.Todomark.Desktop.Resources;

public sealed class AboutWindow : Window
{
    public const string SpecVersion = "draft 0.1";

    private const string ProjectUrl = "https://github.com/Devolutions/todomark";

    public AboutWindow()
        : this(null, null, null, null, false)
    {
    }

    // Check runs an update check and returns the line to show; status is what the last check found. UpdateLabel names
    // what Update does when a newer version is out ("Update and restart", "Download"), null when there is none.
    // CheckOnOpen follows the "Check for new versions" setting.
    public AboutWindow(Func<Task<string>>? check, string? status, Func<string?>? updateLabel, Action? update, bool checkOnOpen)
    {
        this.Title = DialogStrings.About_Title;
        this.Width = 440;
        this.SizeToContent = SizeToContent.Height;
        this.CanResize = false;
        this.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.ShowInTaskbar = false;

        // The theme's own surfaces: without them a dark theme shows the platform's black instead of the navy.
        Res(this, BackgroundProperty, "fill-100");

        string version = Version;
        string runtime = ".NET " + Environment.Version + " · " + RuntimeInformation.OSArchitecture;

        // What a bug report needs, copied in one click.
        string details = "Todomark " + version + Environment.NewLine
            + "Format: spec " + SpecVersion + Environment.NewLine
            + ".NET " + Environment.Version + " · " + RuntimeInformation.OSDescription + " · " + RuntimeInformation.OSArchitecture;

        // Header: the logo, the name and the version on a soft band.
        TextBlock name = new() { Text = "Todomark", FontSize = 22, FontWeight = FontWeight.Bold };
        Res(name, TextBlock.ForegroundProperty, "text-400");
        TextBlock tagline = new() { Text = DialogStrings.About_Tagline, FontSize = 13, TextWrapping = TextWrapping.Wrap };
        Res(tagline, TextBlock.ForegroundProperty, "text-200");
        SelectableTextBlock versionText = new() { Text = string.Format(CultureInfo.CurrentCulture, DialogStrings.About_Version, version), FontSize = 12, FontWeight = FontWeight.SemiBold, [AutomationProperties.NameProperty] = DialogStrings.About_Version_Name };
        Res(versionText, SelectableTextBlock.ForegroundProperty, "text-brand");
        Border versionPill = new()
        {
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(9, 2),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 6, 0, 0),
            Child = versionText,
        };
        Res(versionPill, Border.BackgroundProperty, "accent-brand-100");

        Grid header = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(24, 24, 24, 20) };
        Image logo = new()
        {
            Source = new Bitmap(AssetLoader.Open(new Uri("avares://Todomark/Assets/logo-64.png"))),
            Width = 56,
            Height = 56,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 0, 16, 0),
        };
        StackPanel title = new() { Spacing = 2, Children = { name, tagline, versionPill } };
        Grid.SetColumn(title, 1);
        header.Children.Add(logo);
        header.Children.Add(title);

        // Facts: label and value rows in a quiet card, values selectable for bug reports.
        Grid facts = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto"), Margin = new Thickness(14, 10) };
        AddFact(facts, 0, DialogStrings.About_Fact_Format, "Todomark spec " + SpecVersion);
        AddFact(facts, 1, DialogStrings.About_Fact_Runtime, runtime);
        AddFact(facts, 2, DialogStrings.About_Fact_System, RuntimeInformation.OSDescription);
        Border card = new() { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Margin = new Thickness(24, 0), Child = facts };
        Res(card, Border.BackgroundProperty, "fill-200");
        Res(card, Border.BorderBrushProperty, "border-200");

        Button project = new()
        {
            Content = "github.com/Devolutions/todomark",
            Classes = { "ghost" },
            Padding = new Thickness(0),
            MinWidth = 0,
            MinHeight = 0,
            HorizontalAlignment = HorizontalAlignment.Left,
            Cursor = new Cursor(StandardCursorType.Hand),
            [ToolTip.TipProperty] = DialogStrings.About_Project_Tip,
        };
        Res(project, Button.ForegroundProperty, "text-brand");
        project.Click += async (_, _) => await this.Launcher.LaunchUriAsync(new Uri(ProjectUrl));

        TextBlock copyright = new() { Text = "© Devolutions inc. · MIT licence", FontSize = 12 };
        Res(copyright, TextBlock.ForegroundProperty, "text-200");
        StackPanel links = new() { Margin = new Thickness(24, 14, 24, 20), Spacing = 4, Children = { project, copyright } };

        // Updates: what the last check found, and a button to ask GitHub now.
        StackPanel? updates = null;
        if (check != null)
        {
            TextBlock line = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            Button checkNow = new() { Content = DialogStrings.About_CheckForUpdates, FontSize = 12, Padding = new Thickness(10, 4) };
            Button updateNow = new() { FontSize = 12, Padding = new Thickness(10, 4), Classes = { "accent" }, IsVisible = false };
            Grid row = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            Border band = new() { CornerRadius = new CornerRadius(8), Margin = new Thickness(24, 12, 24, 0), Child = row };

            // A newer version stands out: a tinted band, the line in bold and the button that gets it, in place of
            // "Check for updates".
            void Show(string text)
            {
                string? label = updateLabel?.Invoke();
                bool newer = label != null && update != null;
                line.Text = text;
                line.FontWeight = newer ? FontWeight.SemiBold : FontWeight.Normal;
                line.FontSize = newer ? 13 : 12;
                Res(line, TextBlock.ForegroundProperty, newer ? "text-400" : "text-300");
                updateNow.Content = label;
                updateNow.IsVisible = newer;
                checkNow.IsVisible = !newer;
                band.Padding = newer ? new Thickness(12, 8) : default;
                if (newer)
                {
                    Res(band, Border.BackgroundProperty, "accent-brand-100");
                }
                else
                {
                    band.Background = null;
                }
            }

            async Task CheckAsync()
            {
                checkNow.IsEnabled = false;
                if (!updateNow.IsVisible)
                {
                    line.Text = DialogStrings.About_Checking;
                }

                Show(await check());
                checkNow.IsEnabled = true;
            }

            checkNow.Click += async (_, _) => await CheckAsync();
            updateNow.Click += (_, _) =>
            {
                this.Close();
                update?.Invoke();
            };
            Grid.SetColumn(checkNow, 1);
            Grid.SetColumn(updateNow, 1);
            row.Children.Add(line);
            row.Children.Add(checkNow);
            row.Children.Add(updateNow);
            updates = new StackPanel { Children = { band } };
            Show(status ?? string.Empty);
            if (checkOnOpen)
            {
                this.Opened += async (_, _) => await CheckAsync();
            }
        }

        // Footer: the actions on the window's chrome colour, like the settings window.
        Button copy = new() { Content = DialogStrings.About_Copy, [ToolTip.TipProperty] = DialogStrings.About_Copy_Tip };
        copy.Click += async (_, _) =>
        {
            if (this.Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(details);
                copy.Content = DialogStrings.About_Copied;
            }
        };

        Button close = new() { Content = DialogStrings.About_Close, IsDefault = true, IsCancel = true, MinWidth = 88, HorizontalContentAlignment = HorizontalAlignment.Center, Classes = { "accent" } };
        close.Click += (_, _) => this.Close();

        Border footer = new()
        {
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(24, 12),
            Child = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { copy, close } },
        };
        Res(footer, Border.BackgroundProperty, "fill-300");
        Res(footer, Border.BorderBrushProperty, "border-200");

        StackPanel content = new() { Children = { header, card } };
        if (updates != null)
        {
            content.Children.Add(updates);
        }

        content.Children.Add(links);
        content.Children.Add(footer);
        this.Content = content;

        this.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                this.Close();
            }
        };
    }

    public static string Version => typeof(AboutWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? DialogStrings.About_Unknown;

    // The version without +build metadata, for people.
    public static string ShortVersion => Version.Split('+')[0];

    private static void AddFact(Grid grid, int row, string label, string value)
    {
        TextBlock name = new() { Text = label, FontSize = 12, Margin = new Thickness(0, 3, 16, 3), VerticalAlignment = VerticalAlignment.Center };
        Res(name, TextBlock.ForegroundProperty, "text-200");
        SelectableTextBlock text = new() { Text = value, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3), VerticalAlignment = VerticalAlignment.Center };
        Res(text, SelectableTextBlock.ForegroundProperty, "text-400");
        Grid.SetRow(name, row);
        Grid.SetRow(text, row);
        Grid.SetColumn(text, 1);
        grid.Children.Add(name);
        grid.Children.Add(text);
    }

    // Colour tokens are Colors in the resources: a binding made in code turns them into brushes.
    private static void Res(AvaloniaObject target, AvaloniaProperty property, string key)
    {
        if (target is Control control)
        {
            control.Bind(property, control.GetResourceObservable(key, static v => v is Color c ? new SolidColorBrush(c) : v));
        }
    }
}
