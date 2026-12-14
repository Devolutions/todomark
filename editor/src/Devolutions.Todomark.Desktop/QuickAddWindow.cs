namespace Devolutions.Todomark.Desktop;

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Devolutions.Todomark.Views;

// The small box the tray icon and the global hotkey open: one line, Enter adds it to the inbox of the target sheet.
public sealed class QuickAddWindow : Window
{
    private readonly Func<string, string?> add;

    private readonly TextBox box;

    private readonly TextBlock status;

    private bool closing;

    public QuickAddWindow(string target, Func<string, string?> add)
    {
        this.add = add;
        this.Title = "Quick add";
        this.Width = 480;
        this.SizeToContent = SizeToContent.Height;
        this.CanResize = false;
        this.ShowInTaskbar = false;
        this.Topmost = true;
        this.WindowDecorations = WindowDecorations.BorderOnly;
        this.ExtendClientAreaToDecorationsHint = true;
        this.ExtendClientAreaTitleBarHeightHint = -1;
        this.Background = this.Brush("fill-100");

        this.box = new TextBox
        {
            Classes = { "field" },
            PlaceholderText = "Add a task, e.g. Call the ISP friday !! @@ops ~30m",
            FontSize = 14,
            InnerLeftContent = new TodoIcon { Kind = "plus", Margin = new Thickness(10, 0, 2, 0), Foreground = this.Brush("text-brand") },
        };
        this.status = new TextBlock { Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center };
        this.SetTarget(target);

        this.Content = new StackPanel
        {
            Margin = new Thickness(14, 12, 14, 10),
            Spacing = 8,
            Children =
            {
                this.box,
                new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                    Children =
                    {
                        this.status,
                        new TextBlock { [Grid.ColumnProperty] = 1, Classes = { "caption" }, Text = "Enter add  ·  Shift+Enter add another  ·  Esc close" },
                    },
                },
            },
        };

        this.Opened += (_, _) => this.box.Focus();
        this.Deactivated += (_, _) => this.CloseOnce();
    }

    public void SetTarget(string target) => this.status.Text = "To Inbox in " + target;

    // From the hotkey: centred in the upper third of the screen, like a launcher.
    public void PlaceCentered()
    {
        if (this.Screens.Primary is not { } screen)
        {
            return;
        }

        PixelRect area = screen.WorkingArea;
        int width = (int)(this.Width * screen.Scaling);
        this.Position = new PixelPoint(area.X + ((area.Width - width) / 2), area.Y + (area.Height / 3));
    }

    // From the tray: bottom-right of the work area, above the tray, like the system flyouts.
    public void PlaceNearTray()
    {
        Avalonia.Platform.Screen? screen = this.Screens.Primary;
        if (screen == null)
        {
            return;
        }

        PixelRect area = screen.WorkingArea;
        double scale = screen.Scaling;
        int width = (int)(this.Width * scale);
        int height = (int)(110 * scale);
        this.Position = new PixelPoint(area.Right - width - (int)(12 * scale), area.Bottom - height - (int)(12 * scale));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            this.CloseOnce();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            string text = this.box.Text?.Trim() ?? string.Empty;
            if (text.Length > 0)
            {
                string? error = this.add(text);
                if (error != null)
                {
                    this.status.Text = error;
                    e.Handled = true;
                    return;
                }

                this.box.Text = string.Empty;
                this.status.Text = "Added  ·  " + (this.status.Text ?? string.Empty).Replace("Added  ·  ", string.Empty);
            }

            if (e.KeyModifiers != KeyModifiers.Shift)
            {
                this.CloseOnce();
            }

            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    private void CloseOnce()
    {
        if (!this.closing)
        {
            this.closing = true;
            this.Close();
        }
    }

    private IBrush? Brush(string key) => this.TryFindResource(key, this.ActualThemeVariant, out object? value) switch
    {
        _ when value is IBrush brush => brush,
        _ when value is Color color => new SolidColorBrush(color),
        _ => null,
    };
}
