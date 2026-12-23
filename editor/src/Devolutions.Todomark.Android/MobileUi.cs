namespace Devolutions.Todomark.Mobile;

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Devolutions.Todomark.Views;

// The small pieces every phone screen is built from, so the list, the details sheet, the sheets screen and the bars
// share one look: the desktop's line icons, its colour tokens, and the platform's shapes (iOS capsules and glass,
// Android's squared chips and flat surfaces).
internal static class MobileUi
{
    public static bool IsApple => OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst();

    // Room left under a scrolling page for what sits over its end: the floating capsule on iOS or the navigation bar on
    // Android, so the last row can scroll clear of it.
    public static double BarRoom => IsApple ? 122 : 112;

    // What the board leaves at the bottom for the bar of screens, which it does not scroll under.
    public static double BoardRoom => IsApple ? 102 : 88;

    public static T Res<T>(this T control, AvaloniaProperty property, string key)
        where T : AvaloniaObject
    {
        control[!property] = new DynamicResourceExtension(key);
        return control;
    }

    // The app's icon (Assets/logo.svg of the desktop app) as shapes: sharp at any size, and no picture to ship.
    public static Control Logo(double size)
    {
        IBrush blue = new SolidColorBrush(Color.Parse("#146EF5"));
        Avalonia.Controls.Shapes.Rectangle back = new() { Width = 186, Height = 186, RadiusX = 30, RadiusY = 30, Fill = blue };
        Canvas.SetLeft(back, 64);
        Canvas.SetTop(back, 64);
        Avalonia.Controls.Shapes.Rectangle sheet = new() { Width = 202, Height = 202, RadiusX = 34, RadiusY = 34, Fill = Brushes.White, Stroke = blue, StrokeThickness = 22 };
        Canvas.SetLeft(sheet, 6);
        Canvas.SetTop(sheet, 6);
        Avalonia.Controls.Shapes.Path check = new()
        {
            Data = Geometry.Parse("M58 110 L93 145 L156 76"),
            Stroke = blue,
            StrokeThickness = 26,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
        };
        return new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 256, Height = 256, Children = { back, sheet, check } } };
    }

    public static TodoIcon Icon(string kind, double size = 20, string? brush = null)
    {
        TodoIcon icon = new() { Kind = kind, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        return brush == null ? icon : icon.Res(TodoIcon.ForegroundProperty, brush);
    }

    public static TextBlock Text(string text, double size = 15, string brush = "text-400", FontWeight? weight = null) =>
        new TextBlock { Text = text, FontSize = Native(size), FontWeight = weight ?? FontWeight.Normal, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }
            .Res(TextBlock.ForegroundProperty, brush);

    // Sizes are written on Material 3's scale (body 16, subhead 14); iOS sets its text a point larger (body 17, subhead 15).
    public static double Native(double size) => IsApple && size >= 14 ? size + 1 : size;

    // A round button that only shows its icon: 44 px to hit, as both platforms ask.
    public static Button IconButton(string kind, string tip, Action click, double size = 22)
    {
        Button button = new()
        {
            Classes = { "ghost" },
            Width = 44,
            Height = 44,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(22),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = Icon(kind, size, "text-300"),
        };
        ToolTip.SetTip(button, tip);
        Avalonia.Automation.AutomationProperties.SetName(button, tip);
        button.Click += (_, _) => click();
        return button;
    }

    // Android: Material 3's filter chip, 32 tall, outlined when off, tinted with a check when on.
    // iOS: a capsule, grey when off, tinted when on, never outlined.
    public static Button Chip(string text, bool on, Action click, string? icon = null)
    {
        StackPanel content = new() { Orientation = Orientation.Horizontal, Spacing = IsApple ? 5 : 8 };
        string? leading = !IsApple && on ? "check" : icon;
        if (leading != null)
        {
            content.Children.Add(Icon(leading, IsApple ? 15 : 18, on ? "text-brand" : "text-300"));
        }

        content.Children.Add(Text(text, 14, on ? "text-brand" : IsApple ? "text-400" : "text-300", on || !IsApple ? FontWeight.Medium : FontWeight.Normal));
        Button chip = new()
        {
            Content = content,
            Padding = IsApple ? new Thickness(14, 7) : new Thickness(leading != null ? 8 : 16, 0, 16, 0),
            Height = IsApple ? 34 : 32,
            CornerRadius = new CornerRadius(IsApple ? 17 : 8),
            BorderThickness = new Thickness(IsApple || on ? 0 : 1),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        chip.Res(Button.BackgroundProperty, on ? "accent-brand-100" : IsApple ? "fill-300" : "fill-100");
        chip.Res(Button.BorderBrushProperty, "border-200");
        chip.Click += (_, _) => click();
        return chip;
    }

    // A row of chips that scrolls sideways instead of wrapping.
    public static ScrollViewer ChipRow(Panel chips) => new()
    {
        Content = chips,
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
        VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
    };

    // A plain row of a list screen (the sheets screen, a details field): an icon, a label, a value at the right.
    public static Button ListRow(string? icon, string label, string? value, Action click, string labelBrush = "text-400")
    {
        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), MinHeight = 48 };
        if (icon != null)
        {
            TodoIcon i = Icon(icon, 20, "text-300");
            i.Margin = new Thickness(0, 0, 14, 0);
            grid.Children.Add(i);
        }

        TextBlock name = Text(label, 16, labelBrush);
        Grid.SetColumn(name, 1);
        grid.Children.Add(name);
        if (value != null)
        {
            TextBlock right = Text(value, 15, "text-brand");
            right.Margin = new Thickness(12, 0, 0, 0);
            Grid.SetColumn(right, 2);
            grid.Children.Add(right);
        }

        Button row = new()
        {
            Classes = { "ghost" },
            Content = grid,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(4, 2),
            CornerRadius = new CornerRadius(0),
            // A hairline between rows on iOS; Material 3 lists have none.
            BorderThickness = new Thickness(0, 0, 0, IsApple ? 0.5 : 0),
        };
        row.Res(Button.BorderBrushProperty, "border-200");
        row.Click += (_, _) => click();
        return row;
    }

    // A text box that keeps the surface it sits on when it has the focus, instead of the theme's solid fill.
    public static T Flat<T>(this T box)
        where T : TextBox
    {
        // App.axaml styles TextBox.flat: Fluent's focus style sets its border's fill itself, past any resource on the box.
        box.Classes.Add("flat");

        return box;
    }

    public static TextBlock SectionLabel(string text) =>
        new TextBlock { Text = text, FontSize = 13, FontWeight = FontWeight.Bold, Margin = new Thickness(4, 18, 0, 4) }.Res(TextBlock.ForegroundProperty, "text-200");

    // A floating surface: see-through on iOS, where the content scrolls on under it (Liquid Glass), opaque on Android
    // (Material). Avalonia has no blur on phones, so the glass is a light veil, not a frosted one.
    public static Border Floating(Control child, double radius)
    {
        Border veil = new() { CornerRadius = new CornerRadius(radius), Opacity = IsApple ? 0.86 : 1 };
        veil.Res(Border.BackgroundProperty, IsApple ? "fill-100" : "fill-200");
        Border border = new()
        {
            Child = new Panel { Children = { veil, child } },
            CornerRadius = new CornerRadius(radius),
            BorderThickness = new Thickness(IsApple ? 0.5 : 1),
            BoxShadow = BoxShadows.Parse(IsApple ? "0 6 24 0 #2E000000" : "0 6 20 0 #1F000000"),
        };
        border.Res(Border.BorderBrushProperty, "border-200");
        return border;
    }
}
