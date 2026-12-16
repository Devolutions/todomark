namespace Devolutions.Todomark;

using System;
using System.Globalization;
using System.Linq;

// How a task looks on a card, kept in the file as two reserved tags: @color=green and @progress=40%.
public static class TodoTaskStyle
{
    // In the order of the board's 1…6 keys.
    public static readonly string[] Colors = ["green", "yellow", "orange", "red", "purple", "blue"];

    public static bool IsColor(string? value) => value != null && Colors.Contains(value, StringComparer.OrdinalIgnoreCase);

    // 0 to 100, with or without the % sign. -1 for anything else.
    public static int ProgressOf(string? value)
    {
        string digits = value != null && value.EndsWith('%') ? value[..^1] : value ?? string.Empty;
        return digits.Length is > 0 and <= 3 && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int percent) && percent <= 100 ? percent : -1;
    }

    public static string? Color(TodoTask task) => TodoPlanning.Tag(task, "color")?.ToLowerInvariant();

    // The percent written on the task, or null.
    public static int? Progress(TodoTask task) => TodoPlanning.Tag(task, "progress") is { } value && ProgressOf(value) is >= 0 and int percent ? percent : null;

    // What a card shows: the written percent, else the share of closed subtasks, else nothing.
    public static int? ShownProgress(TodoTask task)
    {
        if (Progress(task) is { } written)
        {
            return written;
        }

        return task.Children.Count == 0 ? null : (int)Math.Round(100.0 * task.Children.Count(static c => c.IsClosed) / task.Children.Count);
    }

    public static string SetColor(string text, string? color) => Set(text, "color", color);

    public static string SetProgress(string text, int? percent) =>
        Set(text, "progress", percent is { } p ? Math.Clamp(p, 0, 100).ToString(CultureInfo.InvariantCulture) + "%" : null);

    // Changes the tag that counts (the first with a valid value) where it is, or adds one at the end. A tag of that
    // name with another value (@color=pink) is the user's own tag and is left alone, like the rest of the line.
    private static string Set(string text, string name, string? value)
    {
        TodoMarker? current = TodoParser.ParseMarkers(text).FirstOrDefault(m => m.Type == TodoMarkerType.Tag
            && string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase) && TodoPlanning.IsValidReservedValue(name, m.Value));
        string written = "@" + name + "=" + value;
        if (current == null)
        {
            return value == null ? text : text.Length > 0 ? text + " " + written : written;
        }

        return value == null ? TodoEdits.CutMarker(text, current) : text[..current.Start] + written + text[current.End..];
    }
}
