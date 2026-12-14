namespace Devolutions.Todomark.Import;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

// Lists kept by hand often name a group in braces at the start of a task: "[ ] {AD Console} counters".
// Todomark has categories for that, so "{AD Console}" becomes "@@ad-console" at the end of the line.
public static partial class TodoBracePrefixes
{
    [GeneratedRegex(@"^(?<lead>[ \t]*\[.\] )\{(?<name>[^{}\r\n]{1,40})\}[ \t]*(?<rest>.*)$")]
    private static partial Regex PrefixRegex();

    [GeneratedRegex(@"(^| )@@[\p{L}\p{N}_]")]
    private static partial Regex CategoryRegex();

    public static bool HasAny(IEnumerable<string> lines) => lines.Any(static l => PrefixRegex().IsMatch(l));

    // The line unchanged when it has no brace prefix or the name gives no usable category name.
    public static string Convert(string line)
    {
        Match match = PrefixRegex().Match(line);
        string name = match.Success ? TodoCompletion.ToName(match.Groups["name"].Value) : string.Empty;
        if (name.Length == 0)
        {
            return line;
        }

        string rest = match.Groups["rest"].Value.TrimEnd();

        // One category per task: a task that already has one keeps the group as an ordinary tag.
        string marker = (CategoryRegex().IsMatch(rest) ? "@" : "@@") + name;
        return match.Groups["lead"].Value + (rest.Length == 0 ? marker : rest + " " + marker);
    }

    public static IReadOnlyList<string> ConvertAll(IEnumerable<string> lines) => lines.Select(Convert).ToList();
}
