namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Linq;

// Three-way line merge of a sheet: the version both sides started from, ours (the editor) and theirs (the disk, written
// by a sync client, an agent or another editor). Edits to different lines combine; two insertions at the same place
// keep both (ours first), which covers the common case of two people adding tasks at the end of a section.
public static class TodoMerge
{
    private sealed record Hunk(int Start, int End, IReadOnlyList<string> Lines);

    // Returns the merged text, or null when both sides changed the same lines differently.
    public static string? Merge(string baseText, string ours, string theirs)
    {
        if (ours == theirs || theirs == baseText)
        {
            return ours;
        }

        if (ours == baseText)
        {
            // No edit here: the other version as it is, its line ending included.
            return theirs;
        }

        string eol = TodoLineEndings.Of(ours.Contains('\n') ? ours : theirs);
        string[] b = Split(baseText);
        string[] o = Split(ours);
        string[] t = Split(theirs);
        List<Hunk> mine = Diff(b, o);
        List<Hunk> other = Diff(b, t);

        List<string> result = [];
        int position = 0;
        int i = 0;
        int j = 0;
        while (i < mine.Count || j < other.Count)
        {
            Hunk? x = i < mine.Count ? mine[i] : null;
            Hunk? y = j < other.Count ? other[j] : null;
            Hunk next = y == null || (x != null && x.Start <= y.Start) ? x! : y;
            result.AddRange(b[position..next.Start]);
            position = next.Start;

            if (x != null && y != null && Overlaps(x, y))
            {
                if (x.Start == x.End && y.Start == y.End)
                {
                    // Both inserted at the same place.
                    result.AddRange(x.Lines.SequenceEqual(y.Lines) ? x.Lines : x.Lines.Concat(y.Lines));
                }
                else if (x.Start == y.Start && x.End == y.End && x.Lines.SequenceEqual(y.Lines))
                {
                    result.AddRange(x.Lines);
                }
                else
                {
                    return null;
                }

                position = Math.Max(x.End, y.End);
                i++;
                j++;
                continue;
            }

            result.AddRange(next.Lines);
            position = next.End;
            if (ReferenceEquals(next, x))
            {
                i++;
            }
            else
            {
                j++;
            }
        }

        result.AddRange(b[position..]);
        return string.Join(eol, result);
    }

    private static bool Overlaps(Hunk x, Hunk y)
    {
        if (x.Start == x.End && y.Start == y.End)
        {
            return x.Start == y.Start;
        }

        // An insertion touching the edge of a change still conflicts with it: its place is ambiguous.
        return x.Start <= y.End && y.Start <= x.End;
    }

    private static string[] Split(string text) => [.. TodoLineEndings.Lines(text)];

    // Hunks turning a into c, in order, from a longest common subsequence of the lines.
    private static List<Hunk> Diff(string[] a, string[] c)
    {
        int prefix = 0;
        while (prefix < a.Length && prefix < c.Length && a[prefix] == c[prefix])
        {
            prefix++;
        }

        int suffix = 0;
        while (suffix < a.Length - prefix && suffix < c.Length - prefix && a[a.Length - 1 - suffix] == c[c.Length - 1 - suffix])
        {
            suffix++;
        }

        int n = a.Length - prefix - suffix;
        int m = c.Length - prefix - suffix;
        int[,] lcs = new int[n + 1, m + 1];
        for (int x = n - 1; x >= 0; x--)
        {
            for (int y = m - 1; y >= 0; y--)
            {
                lcs[x, y] = a[prefix + x] == c[prefix + y] ? lcs[x + 1, y + 1] + 1 : Math.Max(lcs[x + 1, y], lcs[x, y + 1]);
            }
        }

        List<Hunk> hunks = [];
        int ai = 0;
        int ci = 0;
        int start = -1;
        List<string> added = [];
        while (ai < n || ci < m)
        {
            if (ai < n && ci < m && a[prefix + ai] == c[prefix + ci])
            {
                Flush();
                ai++;
                ci++;
            }
            else if (ci < m && (ai == n || lcs[ai, ci + 1] >= lcs[ai + 1, ci]))
            {
                start = start < 0 ? ai : start;
                added.Add(c[prefix + ci]);
                ci++;
            }
            else
            {
                start = start < 0 ? ai : start;
                ai++;
            }
        }

        Flush();
        return hunks;

        void Flush()
        {
            if (start >= 0)
            {
                hunks.Add(new Hunk(prefix + start, prefix + ai, [.. added]));
                start = -1;
                added.Clear();
            }
        }
    }

    // Lines added or removed between two versions, so a moved block counts as unchanged: what a reload reports.
    public static int ChangedLineCount(string before, string after)
    {
        Dictionary<string, int> counts = [];
        foreach (string line in before.Replace("\r\n", "\n").Split('\n'))
        {
            counts[line] = counts.GetValueOrDefault(line) + 1;
        }

        int added = 0;
        foreach (string line in after.Replace("\r\n", "\n").Split('\n'))
        {
            if (counts.GetValueOrDefault(line) > 0)
            {
                counts[line]--;
            }
            else
            {
                added++;
            }
        }

        return Math.Max(added, counts.Values.Sum());
    }
}