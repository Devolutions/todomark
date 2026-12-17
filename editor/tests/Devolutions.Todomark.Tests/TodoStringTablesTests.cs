namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

// The app's string tables (editor/src/*/Resources/*.resx): every translation has every English key, with the same
// placeholders, and the C# class beside each table matches it (editor/scripts/Update-Strings.ps1 writes it).
public sealed partial class TodoStringTablesTests
{
    private static readonly string[] Languages = ["fr", "de"];

    public static TheoryData<string> Tables()
    {
        TheoryData<string> data = [];
        foreach (string table in EnglishTables())
        {
            data.Add(Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(table))!) + "/" + Path.GetFileNameWithoutExtension(table));
        }

        return data;
    }

    [Fact]
    public void TheAppHasStringTables()
    {
        Assert.NotEmpty(EnglishTables());
    }

    [Theory]
    [MemberData(nameof(Tables))]
    public void EveryTranslationHasEveryKeyWithTheSamePlaceholders(string name)
    {
        string english = Find(name);
        Dictionary<string, string> en = Read(english);
        foreach (string language in Languages)
        {
            string path = Path.ChangeExtension(english, null) + "." + language + ".resx";
            Assert.True(File.Exists(path), path + " is missing");
            Dictionary<string, string> translated = Read(path);
            Assert.Empty(en.Keys.Except(translated.Keys).Select(k => language + " lacks " + k));
            Assert.Empty(translated.Keys.Except(en.Keys).Select(k => language + " has a key English lacks: " + k));
            foreach ((string key, string text) in en)
            {
                Assert.False(string.IsNullOrWhiteSpace(translated[key]), language + " " + key + " is empty");
                // A value cut short (a quote mark taken for the end of a string) ends in a space.
                Assert.False(translated[key] != translated[key].TrimEnd(), language + " " + key + " ends in a space: " + translated[key]);
                Assert.Equal(Placeholders(text), Placeholders(translated[key]));
            }
        }
    }

    [Theory]
    [MemberData(nameof(Tables))]
    public void TheClassMatchesItsTable(string name)
    {
        string english = Find(name);
        string code = File.ReadAllText(Path.ChangeExtension(english, ".cs"));
        List<string> inCode = [.. PropertyRegex().Matches(code).Select(static m => m.Groups[1].Value)];
        Assert.Equal(Read(english).Keys.ToList(), inCode);
    }

    private static string Find(string name) => EnglishTables().Single(t => t.Replace('\\', '/').EndsWith("/" + name.Split('/')[0] + "/Resources/" + name.Split('/')[1] + ".resx", StringComparison.Ordinal));

    private static List<string> EnglishTables()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string src = Path.Combine(dir.FullName, "editor", "src");
            if (Directory.Exists(src))
            {
                return [.. Directory.GetFiles(src, "*.resx", SearchOption.AllDirectories)
                    .Where(static f => Path.GetFileName(Path.GetDirectoryName(f)) == "Resources" && !Path.GetFileNameWithoutExtension(f).Contains('.'))
                    .Order(StringComparer.Ordinal)];
            }
        }

        return [];
    }

    private static Dictionary<string, string> Read(string path) =>
        XDocument.Load(path).Root!.Elements("data").ToDictionary(static d => (string)d.Attribute("name")!, static d => (string?)d.Element("value") ?? string.Empty);

    private static string Placeholders(string text) => string.Join(",", PlaceholderRegex().Matches(text).Select(static m => m.Value).Distinct().Order(StringComparer.Ordinal));

    [GeneratedRegex(@"\{\d+(?:[,:][^}]*)?\}")]
    private static partial Regex PlaceholderRegex();

    [GeneratedRegex(@"public static string (\w+) => Get\(")]
    private static partial Regex PropertyRegex();
}
