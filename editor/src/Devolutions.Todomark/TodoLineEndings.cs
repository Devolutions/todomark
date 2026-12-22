namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Linq;

// "\n" or "\r\n": a sheet keeps the one it has. One that mixes them (edited on two systems, or by a tool that writes its
// own) is read as if it had only the one most of its lines use, and is written that way at its next save.
public static class TodoLineEndings
{
    // For a text that has none yet: a new sheet, a single line. The apps set the system's own.
    public static string Default { get; set; } = "\n";

    // The ending most lines use; "\n" when as many use each.
    public static string Of(string text)
    {
        (int crlf, int lf, _) = Count(text);
        return crlf > lf ? "\r\n" : lf > 0 ? "\n" : Default;
    }

    // The same text with one line ending; the text itself when it has one already.
    public static string Normalize(string text) => Normalize(text, null);

    // The same, with the ending a mixed text gets; null for the one most of its lines use.
    public static string Normalize(string text, string? eol)
    {
        (int crlf, int lf, int cr) = Count(text);
        return cr == 0 && (crlf == 0 || lf == 0) ? text : Convert(text, eol ?? Of(text));
    }

    public static string Convert(string text, string eol) => string.Join(eol, Lines(text));

    // A "\r" on its own (a file from an old Mac, or damaged) ends a line too, as in the editor.
    public static List<string> Lines(string text)
    {
        if (Count(text).Cr > 0)
        {
            text = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        }

        return text.Split('\n').Select(static l => l.EndsWith('\r') ? l[..^1] : l).ToList();
    }

    private static (int CrLf, int Lf, int Cr) Count(string text)
    {
        ReadOnlySpan<char> span = text;
        int crlf = span.Count("\r\n");
        return (crlf, span.Count('\n') - crlf, span.Count('\r') - crlf);
    }
}
