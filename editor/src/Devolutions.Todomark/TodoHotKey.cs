namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;

// A system-wide shortcut as people write it ("Win+Alt+N", "ctrl + shift + f9"): modifiers, then one key. VirtualKey is
// the Windows key code, the only platform with a global shortcut.
public sealed record TodoHotKey(bool Ctrl, bool Alt, bool Shift, bool Win, string Key, uint VirtualKey)
{
    public const string Default = "Win+Alt+N";

    // Letters, digits, F1 to F24 and Space, with Ctrl, Alt or Win (Shift alone would take a plain capital letter away
    // from every app); a function key may stand alone.
    public static bool TryParse(string? text, out TodoHotKey? hotKey)
    {
        hotKey = null;
        bool ctrl = false, alt = false, shift = false, win = false;
        string? key = null;
        uint code = 0;
        bool function = false;
        foreach (string raw in (text ?? string.Empty).Split('+'))
        {
            string part = raw.Trim();
            if (part.Length == 0 || key != null)
            {
                return false;
            }

            switch (part.ToUpperInvariant())
            {
                case "CTRL" or "CONTROL" when !ctrl:
                    ctrl = true;
                    break;
                case "ALT" when !alt:
                    alt = true;
                    break;
                case "SHIFT" when !shift:
                    shift = true;
                    break;
                case "WIN" or "WINDOWS" or "META" when !win:
                    win = true;
                    break;
                case "SPACE":
                    (key, code) = ("Space", 0x20);
                    break;
                case { Length: 1 } one when char.IsAsciiLetterOrDigit(one[0]):
                    (key, code) = (one, one[0]);
                    break;
                case { Length: 2 or 3 } name when name[0] == 'F' && name[1] != '0' && name.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0 && int.TryParse(name[1..], out int n) && n is >= 1 and <= 24:
                    (key, code, function) = (name, (uint)(0x70 + n - 1), true);
                    break;
                default:
                    return false;
            }
        }

        if (key == null || !(ctrl || alt || win || function))
        {
            return false;
        }

        hotKey = new TodoHotKey(ctrl, alt, shift, win, key, code);
        return true;
    }

    public override string ToString()
    {
        List<string> parts = [];
        if (this.Ctrl)
        {
            parts.Add("Ctrl");
        }

        if (this.Win)
        {
            parts.Add("Win");
        }

        if (this.Alt)
        {
            parts.Add("Alt");
        }

        if (this.Shift)
        {
            parts.Add("Shift");
        }

        parts.Add(this.Key);
        return string.Join('+', parts);
    }
}
