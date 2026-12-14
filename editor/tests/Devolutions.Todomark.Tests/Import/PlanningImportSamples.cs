namespace Devolutions.Todomark.Tests.Import;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Devolutions.Todomark.Import;

// Runs an importer on tests/import/<folder>/<file>; TODOMARK_UPDATE_SAMPLES=1 rewrites the .todomark and .notes.tsv beside it.
internal static class PlanningImportSamples
{
    // A Monday, so "this Friday" style dates are easy to read.
    public static readonly DateTime Now = new(2026, 12, 14, 9, 30, 0);

    public static string FindFolder(string folder)
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "tests", "import", folder);
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("tests/import/" + folder);
    }

    public static string ToTsv(IReadOnlyList<TodoImportNote> notes)
    {
        static string Clean(string value) => value.Replace('\t', ' ').Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", " / ", StringComparison.Ordinal);

        StringBuilder sb = new();
        sb.Append("SourceLine\tFeature\tFidelity\tSource\tResult\tWhy\n");
        foreach (TodoImportNote n in notes)
        {
            sb.Append(n.SourceLine).Append('\t').Append(n.Feature).Append('\t').Append(n.Fidelity).Append('\t').Append(Clean(n.Source)).Append('\t').Append(Clean(n.Result)).Append('\t').Append(Clean(n.Why)).Append('\n');
        }

        return sb.ToString();
    }

    public static TodoImportResult Run(ITodoImporter importer, string folder, string file)
    {
        string dir = FindFolder(folder);
        string source = File.ReadAllText(Path.Combine(dir, file));
        TodoImportResult result = importer.Import(source, Now);
        string baseName = Path.GetFileNameWithoutExtension(file);
        string todomarkPath = Path.Combine(dir, baseName + ".todomark");
        string tsvPath = Path.Combine(dir, baseName + ".notes.tsv");
        UTF8Encoding utf8 = new(false);
        if (Environment.GetEnvironmentVariable("TODOMARK_UPDATE_SAMPLES") == "1")
        {
            File.WriteAllText(todomarkPath, result.Text, utf8);
            File.WriteAllText(tsvPath, ToTsv(result.Notes), utf8);
        }
        else
        {
            Assert.Equal(File.ReadAllText(todomarkPath).Replace("\r\n", "\n", StringComparison.Ordinal), result.Text);
            Assert.Equal(File.ReadAllText(tsvPath).Replace("\r\n", "\n", StringComparison.Ordinal), ToTsv(result.Notes));
        }

        return result;
    }

    // Rules every importer keeps: one Exact note per feature, and no note without a reason.
    public static void AssertNoteRules(TodoImportResult result)
    {
        List<string> exact = result.Notes.Where(static n => n.Fidelity == TodoImportFidelity.Exact).Select(static n => n.Feature).ToList();
        Assert.Equal(exact.Distinct().Count(), exact.Count);
        Assert.All(result.Notes, static n =>
        {
            Assert.False(string.IsNullOrWhiteSpace(n.Why));
            Assert.Matches("^[a-z]+(-[a-z]+)*$", n.Feature);
            Assert.True(n.SourceLine >= 1);
        });
    }

    public static TodoTask Single(TodoDocument doc, string titleStart)
    {
        return doc.AllTasks().Single(t => t.Title.StartsWith(titleStart, StringComparison.Ordinal));
    }
}
