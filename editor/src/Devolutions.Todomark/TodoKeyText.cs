namespace Devolutions.Todomark;

using System;
using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;

// The texts name their shortcuts the Windows way ("Ctrl+Z"). On a Mac they are shown with the Mac's own signs ("⌘Z").
public static partial class TodoKeyText
{
    private static readonly ConcurrentDictionary<string, string> Seen = new(StringComparer.Ordinal);

    // Every text of the app passes here; off the Mac it comes back as it is.
    public static string Here(string text) =>
        OperatingSystem.IsMacOS() && text.Contains('+', StringComparison.Ordinal) ? Seen.GetOrAdd(text, ForMac) : text;

    public static string ForMac(string text) => Shortcut().Replace(text, static match =>
    {
        // "Win+Alt+N" is the Windows-wide shortcut: it has no Mac form and is only shown on Windows.
        if (match.Groups["win"].Success)
        {
            return match.Value;
        }

        string key = match.Groups["key"].Value;
        bool control = false, option = false, shift = false, command = false;
        foreach (Capture name in match.Groups["mod"].Captures)
        {
            switch (name.Value)
            {
                case "Alt":
                    option = true;
                    break;
                case "Shift" or "Maj" or "Umschalt":
                    shift = true;
                    break;
                default:
                    // Switching tabs stays on Control on a Mac, as in its browsers.
                    control |= key == "Tab";
                    command |= key != "Tab";
                    break;
            }
        }

        // ⌘H hides the app on a Mac: Replace is on ⌥⌘F there.
        if (key == "H" && command && !option && !shift)
        {
            return "⌥⌘F";
        }

        // The order macOS writes them in its own menus.
        StringBuilder signs = new();
        signs.Append(control ? "⌃" : string.Empty).Append(option ? "⌥" : string.Empty).Append(shift ? "⇧" : string.Empty).Append(command ? "⌘" : string.Empty);

        // "⌘Z" for a key, "⌘-click" for a word.
        return signs + (key.Length > 1 && char.IsLower(key[^1]) && key is not ("Tab" or "Enter" or "Entrée" or "Eingabe") ? "-" : string.Empty) + key;
    });

    [GeneratedRegex(@"(?<![\p{L}+])(?<win>Win\+)?(?:(?<mod>Ctrl|Strg|Alt|Shift|Maj|Umschalt)\+)+(?<key>[\p{L}\p{N}]*)")]
    private static partial Regex Shortcut();
}
