namespace Devolutions.Todomark.Sync;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

public sealed record MergeResult(byte[] Content, int Conflicts);

// Three-way line merge. A sheet is one task per line, so changes on two devices almost always touch different lines
// and merge with nothing to ask. When both changed the same lines, both versions are kept and the other device's
// lines get a @conflict=<this device> tag the user can find and settle.
public static class TextMerge
{
    // Above this many cells the middle of the file is treated as one changed block instead of being diffed.
    private const long MaxDiffCells = 4_000_000;

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static MergeResult Merge(byte[]? baseContent, byte[] local, byte[] remote, string localDevice)
    {
        var (localText, bom) = Decode(local);
        var (remoteText, _) = Decode(remote);
        var (baseText, _) = Decode(baseContent ?? []);
        var newline = localText.Contains("\r\n", StringComparison.Ordinal) || (!localText.Contains('\n') && remoteText.Contains("\r\n", StringComparison.Ordinal)) ? "\r\n" : "\n";

        var result = Merge(Split(baseText), Split(localText), Split(remoteText), localDevice, out var conflicts);
        var text = string.Join(newline, result);
        var bytes = Utf8.GetBytes(text);
        if (bom)
        {
            bytes = [.. Encoding.UTF8.GetPreamble(), .. bytes];
        }

        return new MergeResult(bytes, conflicts);
    }

    internal static List<string> Merge(string[] baseLines, string[] local, string[] remote, string localDevice, out int conflicts)
    {
        var toLocal = Match(baseLines, local);
        var toRemote = Match(baseLines, remote);
        var output = new List<string>();
        conflicts = 0;

        int b = 0, l = 0, r = 0;
        while (true)
        {
            // Next base line both sides kept: everything before it is one chunk to settle.
            var next = b;
            while (next < baseLines.Length && (toLocal[next] < 0 || toRemote[next] < 0))
            {
                next++;
            }

            var endLocal = next < baseLines.Length ? toLocal[next] : local.Length;
            var endRemote = next < baseLines.Length ? toRemote[next] : remote.Length;
            conflicts += Settle(baseLines[b..next], local[l..endLocal], remote[r..endRemote], localDevice, output);

            if (next >= baseLines.Length)
            {
                break;
            }

            output.Add(baseLines[next]);
            b = next + 1;
            l = endLocal + 1;
            r = endRemote + 1;
        }

        return output;
    }

    private static int Settle(string[] baseChunk, string[] local, string[] remote, string localDevice, List<string> output)
    {
        if (local.SequenceEqual(remote) || remote.SequenceEqual(baseChunk))
        {
            output.AddRange(local);
            return 0;
        }

        if (local.SequenceEqual(baseChunk))
        {
            output.AddRange(remote);
            return 0;
        }

        // Removed on one side, changed on the other: the change wins, nothing is lost.
        if (local.Length == 0 || remote.Length == 0)
        {
            output.AddRange(local.Length == 0 ? remote : local);
            return 0;
        }

        // One side only added lines before or after the base (a new task under one just ticked on the other device):
        // the other side's change applies to the base, and the additions stay.
        if (baseChunk.Length > 0)
        {
            var n = baseChunk.Length;
            if (local.Length > n && local.AsSpan(0, n).SequenceEqual(baseChunk))
            {
                output.AddRange(remote);
                output.AddRange(local[n..]);
                return 0;
            }

            if (remote.Length > n && remote.AsSpan(0, n).SequenceEqual(baseChunk))
            {
                output.AddRange(local);
                output.AddRange(remote[n..]);
                return 0;
            }

            if (local.Length > n && local.AsSpan(local.Length - n).SequenceEqual(baseChunk))
            {
                output.AddRange(local[..^n]);
                output.AddRange(remote);
                return 0;
            }

            if (remote.Length > n && remote.AsSpan(remote.Length - n).SequenceEqual(baseChunk))
            {
                output.AddRange(remote[..^n]);
                output.AddRange(local);
                return 0;
            }
        }

        // Neighbouring lines changed on each side (tick one task here, edit the next one there): with the same number
        // of lines on all three, settle them one by one so only a line changed on both is a conflict.
        if (baseChunk.Length > 1 && baseChunk.Length == local.Length && baseChunk.Length == remote.Length)
        {
            var conflicted = 0;
            for (var i = 0; i < baseChunk.Length; i++)
            {
                conflicted += Settle([baseChunk[i]], [local[i]], [remote[i]], localDevice, output);
            }

            return Math.Min(conflicted, 1);
        }

        // Both added lines and touched nothing of the base (a new task on each device): keep both, no question.
        // Otherwise the other device's version stays as it is and this device's own lines follow it, tagged with
        // its name: the one name the engine knows for sure.
        // Both sides only added, and one added around the other (a line twice here, once there): the longer holds both.
        if (baseChunk.Length == 0 && IsSubsequence(remote, local))
        {
            output.AddRange(local);
            return 0;
        }

        if (baseChunk.Length == 0 && IsSubsequence(local, remote))
        {
            output.AddRange(remote);
            return 0;
        }

        output.AddRange(remote);
        var pureAdditions = baseChunk.Length == 0;
        var conflict = 0;
        // Counted, so a line written twice here and once there keeps its second copy.
        var kept = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in remote)
        {
            kept[line] = kept.GetValueOrDefault(line) + 1;
        }

        // Read as the header parser and the sync read it, failing closed: "on", "on=", a typo, even "default" (the library
        // default isn't known here) all count as wanting encryption, so they win over this device's readable line.
        var remoteEncrypts = remote.Any(static l => IsSetting(l, TodoSettings.SyncEncrypt) && SyncSensitivity.Decide(SettingValue(l), encryptByDefault: true));
        foreach (var line in local)
        {
            if (kept.GetValueOrDefault(line) > 0)
            {
                kept[line]--;
                continue;
            }

            if (line.TrimStart().StartsWith("set ", StringComparison.Ordinal))
            {
                // A setting never takes a tag: it would become part of its value ("on @conflict=laptop"). This
                // device's line comes last and wins, except that encryption asked for on the other device stays.
                if (!(remoteEncrypts && IsSetting(line, TodoSettings.SyncEncrypt) && !SyncSensitivity.Decide(SettingValue(line), encryptByDefault: false)))
                {
                    output.Add(line);
                }

                conflict = 1;
                continue;
            }

            if (pureAdditions || line.Trim().Length == 0 || line.TrimStart().StartsWith('#'))
            {
                output.Add(line);
            }
            else
            {
                output.Add(line + " @conflict=" + Tag(localDevice));
                conflict = 1;
            }
        }

        return conflict;
    }

    private static bool IsSubsequence(IReadOnlyList<string> shorter, IReadOnlyList<string> longer)
    {
        var at = 0;
        foreach (var line in longer)
        {
            if (at < shorter.Count && string.Equals(shorter[at], line, StringComparison.Ordinal))
            {
                at++;
            }
        }

        return at == shorter.Count;
    }

    private static string SettingValue(string line) => line.IndexOf('=') is var at and >= 0 ? line[(at + 1)..].Trim() : string.Empty;

    private static bool IsSetting(string line, string name)
    {
        var text = line.TrimStart();
        return text.StartsWith("set ", StringComparison.Ordinal) && text[4..].TrimStart().StartsWith(name, StringComparison.OrdinalIgnoreCase);
    }

    // Tag values can't hold spaces.
    private static string Tag(string device)
    {
        var builder = new StringBuilder();
        foreach (var c in device)
        {
            builder.Append(char.IsWhiteSpace(c) ? '-' : c);
        }

        return builder.Length == 0 ? "other" : builder.ToString();
    }

    // For each base line, the index of the same line in other, or -1: a longest common subsequence after trimming the
    // common start and end, which is all most edits touch.
    private static int[] Match(string[] baseLines, string[] other)
    {
        var map = new int[baseLines.Length];
        Array.Fill(map, -1);

        var start = 0;
        while (start < baseLines.Length && start < other.Length && baseLines[start] == other[start])
        {
            map[start] = start;
            start++;
        }

        var endBase = baseLines.Length;
        var endOther = other.Length;
        while (endBase > start && endOther > start && baseLines[endBase - 1] == other[endOther - 1])
        {
            endBase--;
            endOther--;
            map[endBase] = endOther;
        }

        var n = endBase - start;
        var m = endOther - start;
        if (n == 0 || m == 0 || (long)n * m > MaxDiffCells)
        {
            return map;
        }

        var lengths = new int[n + 1, m + 1];
        for (var i = n - 1; i >= 0; i--)
        {
            for (var j = m - 1; j >= 0; j--)
            {
                lengths[i, j] = baseLines[start + i] == other[start + j]
                    ? lengths[i + 1, j + 1] + 1
                    : Math.Max(lengths[i + 1, j], lengths[i, j + 1]);
            }
        }

        int x = 0, y = 0;
        while (x < n && y < m)
        {
            if (baseLines[start + x] == other[start + y])
            {
                map[start + x] = start + y;
                x++;
                y++;
            }
            else if (lengths[x + 1, y] >= lengths[x, y + 1])
            {
                x++;
            }
            else
            {
                y++;
            }
        }

        return map;
    }

    private static string[] Split(string text) => text.Length == 0 ? [] : text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

    private static (string Text, bool Bom) Decode(byte[] content)
    {
        var preamble = Encoding.UTF8.GetPreamble();
        var bom = content.AsSpan().StartsWith(preamble);
        return (Utf8.GetString(bom ? content[preamble.Length..] : content), bom);
    }
}
