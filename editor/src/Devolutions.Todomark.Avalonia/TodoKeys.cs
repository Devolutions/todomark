namespace Devolutions.Todomark.Views;

using System;
using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Input;
using global::Avalonia.Input.Platform;

public static class TodoKeys
{
    // The shortcut modifier people expect: ⌘ on macOS, Ctrl elsewhere.
    public static readonly KeyModifiers Command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    // Menus are written with Ctrl; on macOS every shortcut a menu item shows is turned into its ⌘ form.
    public static void UsePlatformGestures()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        MenuItem.InputGestureProperty.Changed.AddClassHandler<MenuItem>(static (item, _) =>
        {
            if (item.InputGesture is { } gesture && gesture.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                item.InputGesture = new KeyGesture(gesture.Key, (gesture.KeyModifiers & ~KeyModifiers.Control) | KeyModifiers.Meta);
            }
        });
    }

    // Menus write their shortcuts with English key names whatever the language (Avalonia's converter ignores the
    // culture), so each menu item's shortcut text is rewritten with the language's names when its template is applied.
    public static void UseKeyNames(string ctrl, string shift)
    {
        if (OperatingSystem.IsMacOS() || (ctrl == "Ctrl" && shift == "Shift"))
        {
            return;
        }

        KeyGestureFormatInfo names = new(new System.Collections.Generic.Dictionary<Key, string>(), "Win", ctrl, "Alt", shift);
        MenuItem.TemplateAppliedEvent.AddClassHandler<MenuItem>((item, e) =>
        {
            if (item.InputGesture is { } gesture && e.NameScope.Find<TextBlock>("PART_InputGestureText") is { } text)
            {
                text.Text = gesture.ToString("p", names);
            }
        });
    }
}
