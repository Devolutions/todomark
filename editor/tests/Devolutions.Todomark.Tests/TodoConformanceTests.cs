namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

// Every spec/conformance/**/*.todomark is parsed and projected to the data model, then compared with the .json beside it.
// The folder is found by walking up from the test assembly; with no folder or no files there are no cases.
public class TodoConformanceTests
{
    private const string NoCases = "";

    public static TheoryData<string> Cases()
    {
        string? root = FindRoot();
        List<string> files = root == null
            ? []
            : Directory.EnumerateFiles(root, "*.todomark", SearchOption.AllDirectories)
                .Select(p => Path.GetRelativePath(root, p).Replace('\\', '/'))
                .Order(StringComparer.Ordinal)
                .ToList();
        if (files.Count == 0)
        {
            files.Add(NoCases);
        }

        TheoryData<string> data = new();
        foreach (string file in files)
        {
            data.Add(file);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void ReadingMatchesTheExpectedJson(string relativePath)
    {
        if (relativePath == NoCases)
        {
            return;
        }

        string root = FindRoot()!;
        string sourcePath = Path.Combine(root, relativePath);
        string expectedPath = Path.ChangeExtension(sourcePath, ".json");
        Assert.True(File.Exists(expectedPath), "missing expected file " + relativePath[..^".todomark".Length] + ".json");

        // GetString keeps a byte order mark as a character, which is how a reader sees the file.
        string text = new UTF8Encoding(false).GetString(File.ReadAllBytes(sourcePath));
        string actualJson = TodoDataModel.ToJson(TodoParser.Parse(text), true);
        JsonNode? expected = JsonNode.Parse(File.ReadAllText(expectedPath));
        JsonNode? actual = JsonNode.Parse(actualJson);

        List<string> differences = [];
        Compare("$", expected, actual, differences);
        Assert.True(differences.Count == 0, relativePath + " differs:\n" + string.Join("\n", differences) + "\n\nactual:\n" + actualJson);
    }

    [Fact]
    public void TheComparisonReportsPathsOfDifferences()
    {
        List<string> differences = [];
        Compare("$", JsonNode.Parse("{\"a\":[1,{\"b\":null}],\"c\":\"x\"}"), JsonNode.Parse("{\"a\":[1,{\"b\":2},3],\"d\":true}"), differences);

        Assert.Equal(
            ["$.a: expected 2 items, found 3", "$.a[1].b: expected null, found 2", "$.c: expected \"x\", found nothing", "$.d: expected nothing, found true"],
            differences);
    }

    private static string? FindRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "spec", "conformance");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static string Show(JsonNode? node) => node == null ? "null" : node.ToJsonString();

    private static void Compare(string path, JsonNode? expected, JsonNode? actual, List<string> differences)
    {
        if (expected is JsonObject expectedObject && actual is JsonObject actualObject)
        {
            foreach (string key in expectedObject.Select(static p => p.Key).Union(actualObject.Select(static p => p.Key)))
            {
                bool inExpected = expectedObject.ContainsKey(key);
                bool inActual = actualObject.ContainsKey(key);
                if (inExpected && inActual)
                {
                    Compare(path + "." + key, expectedObject[key], actualObject[key], differences);
                }
                else
                {
                    differences.Add(path + "." + key + ": expected " + (inExpected ? Show(expectedObject[key]) : "nothing") + ", found " + (inActual ? Show(actualObject[key]) : "nothing"));
                }
            }
        }
        else if (expected is JsonArray expectedArray && actual is JsonArray actualArray)
        {
            if (expectedArray.Count != actualArray.Count)
            {
                differences.Add(path + ": expected " + expectedArray.Count + " items, found " + actualArray.Count);
            }

            for (int i = 0; i < Math.Min(expectedArray.Count, actualArray.Count); i++)
            {
                Compare(path + "[" + i + "]", expectedArray[i], actualArray[i], differences);
            }
        }
        else if (!JsonElement.DeepEquals(ToElement(expected), ToElement(actual)))
        {
            differences.Add(path + ": expected " + Show(expected) + ", found " + Show(actual));
        }
    }

    private static JsonElement ToElement(JsonNode? node) => JsonDocument.Parse(Show(node)).RootElement;
}
