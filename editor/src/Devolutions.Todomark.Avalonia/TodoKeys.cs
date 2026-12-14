namespace Devolutions.Todomark.Views;

using System;
using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Input;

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
}
