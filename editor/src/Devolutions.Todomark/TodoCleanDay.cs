namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Linq;

public static class TodoCleanDay
{
    // With "set clean-day = on", drops @day tags dated before today; every other line and marker stays as written.
    public static List<string>? Run(TodoDocument doc, DateTime now)
    {
        if (!TodoSettings.IsOn(doc, TodoSettings.CleanDay))
        {
            return null;
        }

        string today = TodoPlanning.Today(now);
        List<string> lines = [.. doc.Lines];
        bool changed = false;
        foreach (TodoTask task in doc.AllTasks())
        {
            if (!task.Tags.Any(m => IsOld(m, today)))
            {
                continue;
            }

            string text = TodoEdits.RemoveMarkers(task.Text, m => IsOld(m, today));
            lines = TodoEdits.SetText(lines, task.Line, text);
            changed = true;
        }

        return changed ? lines : null;
    }

    private static bool IsOld(TodoMarker marker, string today)
    {
        return marker.Type == TodoMarkerType.Tag
            && string.Equals(marker.Name, "day", StringComparison.OrdinalIgnoreCase)
            && TodoPlanning.DayOf(marker.Value) is { } day
            && string.CompareOrdinal(day, today) < 0;
    }
}
