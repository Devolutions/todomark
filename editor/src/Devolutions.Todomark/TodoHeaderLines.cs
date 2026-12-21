namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

// One foreign header line: a setting this editor doesn't know, kept as written for the tool that uses it.
public sealed record TodoForeignLine(string Key, string Line);

// Edits the lines between the header's two --- lines one setting at a time, for the settings window. Every line it is
// not asked to change stays as written and where it was, including those of other tools.
public static partial class TodoHeaderLines
{
    [GeneratedRegex(@"^set\s+([a-z][a-z0-9.\-]*)\s*=")]
    private static partial Regex SetNameRegex();

    [GeneratedRegex(@"^(lanes|archive|weekstart)\s")]
    private static partial Regex OldNameRegex();

    [GeneratedRegex(@"^status\s(.)\s")]
    private static partial Regex StatusCharRegex();

    [GeneratedRegex(@"^view\s+(.+?)\s+=\s")]
    private static partial Regex ViewNameRegex();

    [GeneratedRegex(@"^[a-z][a-z0-9.-]*")]
    private static partial Regex KeyRegex();

    // The header these lines make, read as the parser reads it.
    public static TodoHeader Parse(IReadOnlyList<string> lines) => TodoParser.Parse(string.Join("\n", ["---", .. lines, "---"])).Header;

    // The value the lines set, or null when they leave the setting at its default.
    public static string? Value(IReadOnlyList<string> lines, string name) => Parse(lines).Settings.TryGetValue(name, out string? value) ? value : null;

    // Writes "set name = value" in place of the setting's line, or at the end; a null or empty value removes it, which
    // gives the setting back its default. The older bare lanes, archive and weekstart lines become set lines.
    public static List<string> Set(IReadOnlyList<string> lines, string name, string? value)
    {
        List<string> result = [.. lines];
        List<int> found = [.. Enumerable.Range(0, result.Count).Where(i => SettingName(result[i]) is { } n && n.Equals(name, StringComparison.OrdinalIgnoreCase))];
        string? line = string.IsNullOrWhiteSpace(value) ? null : "set " + name + " = " + value.Trim();
        for (int i = found.Count - 1; i >= 0; i--)
        {
            if (i == 0 && line != null)
            {
                result[found[i]] = line;
            }
            else
            {
                result.RemoveAt(found[i]);
            }
        }

        if (found.Count == 0 && line != null)
        {
            result.Add(line);
        }

        return result;
    }

    // Adds a status line, or replaces the one for the same character.
    public static List<string> SetStatus(IReadOnlyList<string> lines, char c, string name, TodoStatusKind kind)
    {
        List<string> result = [.. lines];
        string line = "status " + c + " " + name.Trim() + " " + kind.ToString().ToLowerInvariant();
        int at = result.FindIndex(l => StatusChar(l) == c);
        if (at >= 0)
        {
            result[at] = line;
        }
        else
        {
            // After the other status lines, so the header reads in order.
            int last = result.FindLastIndex(l => StatusChar(l) != null);
            result.Insert(last >= 0 ? last + 1 : result.Count, line);
        }

        return result;
    }

    public static List<string> RemoveStatus(IReadOnlyList<string> lines, char c) => [.. lines.Where(l => StatusChar(l) != c)];

    // Adds a saved view at the end of the views, or replaces the one called oldName; null when the name is taken.
    public static List<string>? SetView(IReadOnlyList<string> lines, string? oldName, string name, string query)
    {
        name = name.Replace(" = ", " ").Trim();
        query = query.Trim();
        if (name.Length == 0 || query.Length == 0
            || lines.Any(l => ViewName(l) is { } n && n.Equals(name, StringComparison.OrdinalIgnoreCase) && !n.Equals(oldName, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        List<string> result = [.. lines];
        string line = "view " + name + " = " + query;
        int at = oldName == null ? -1 : result.FindIndex(l => ViewName(l) == oldName);
        if (at >= 0)
        {
            result[at] = line;
        }
        else
        {
            int last = result.FindLastIndex(l => ViewName(l) != null);
            result.Insert(last >= 0 ? last + 1 : result.Count, line);
        }

        return result;
    }

    public static List<string> RemoveView(IReadOnlyList<string> lines, string name) => [.. lines.Where(l => ViewName(l) != name)];

    // Swaps a view with the one before (-1) or after (+1) it, which is its order in the side panel.
    public static List<string> MoveView(IReadOnlyList<string> lines, string name, int step)
    {
        List<string> result = [.. lines];
        List<int> views = [.. Enumerable.Range(0, result.Count).Where(i => ViewName(result[i]) != null)];
        int at = views.FindIndex(i => ViewName(result[i]) == name);
        int to = at + Math.Sign(step);
        if (at >= 0 && to >= 0 && to < views.Count)
        {
            (result[views[at]], result[views[to]]) = (result[views[to]], result[views[at]]);
        }

        return result;
    }

    // Lines another tool or a newer draft wrote: settings this editor doesn't know, and keys it doesn't read.
    public static List<TodoForeignLine> Foreign(IReadOnlyList<string> lines)
    {
        List<TodoForeignLine> foreign = [];
        foreach (string line in lines)
        {
            string t = line.Trim();
            if (t.Length == 0 || StatusChar(t) != null || ViewName(t) != null || t.StartsWith("todomark ", StringComparison.Ordinal) || TodoParser.SectionLineRegex().IsMatch(t))
            {
                continue;
            }

            if (SettingName(t) is { } name)
            {
                if (!TodoSettings.Known.Any(k => k.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                {
                    foreign.Add(new TodoForeignLine(name, line));
                }
            }
            else
            {
                foreign.Add(new TodoForeignLine(KeyRegex().Match(t).Value, line));
            }
        }

        return foreign;
    }

    // How many lines differ between two versions of the header: added or removed, a changed line counting once.
    public static int Changes(IReadOnlyList<string> before, IReadOnlyList<string> after)
    {
        List<string> left = [.. before.Where(static l => l.Trim().Length > 0)];
        int added = 0;
        foreach (string line in after.Where(static l => l.Trim().Length > 0))
        {
            int at = left.IndexOf(line);
            if (at >= 0)
            {
                left.RemoveAt(at);
            }
            else
            {
                added++;
            }
        }

        return Math.Max(added, left.Count);
    }

    private static string? SettingName(string line)
    {
        string t = line.Trim();
        return SetNameRegex().Match(t) is { Success: true } m ? m.Groups[1].Value : OldNameRegex().Match(t) is { Success: true } o ? o.Groups[1].Value : null;
    }

    private static char? StatusChar(string line) => StatusCharRegex().Match(line.Trim()) is { Success: true } m ? m.Groups[1].Value[0] : null;

    private static string? ViewName(string line) => ViewNameRegex().Match(line.Trim()) is { Success: true } m ? m.Groups[1].Value : null;
}
