namespace Devolutions.Todomark.Views;

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

// Timings for performance work, written only when TODOMARK_PERF_LOG names a file.
public static class TodoPerfLog
{
    private static readonly string? Path = Environment.GetEnvironmentVariable("TODOMARK_PERF_LOG");

    public static bool IsOn => Path != null;

    public static void Note(string what)
    {
        if (Path != null)
        {
            File.AppendAllText(Path, what + Environment.NewLine);
        }
    }

    public static void Write(string what, params (string Name, long From, long To)[] parts)
    {
        if (Path == null)
        {
            return;
        }

        string line = what + "\t" + string.Join("\t", parts.Select(static p => p.Name + "=" + Stopwatch.GetElapsedTime(p.From, p.To).TotalMilliseconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)));
        File.AppendAllText(Path, line + Environment.NewLine);
    }
}
