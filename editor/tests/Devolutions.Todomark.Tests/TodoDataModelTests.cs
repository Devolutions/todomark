namespace Devolutions.Todomark.Tests;

using System.Linq;
using System.Text.Json.Nodes;

public class TodoDataModelTests
{
    private const string Sheet = "---\ntodomark 0.1\nstatus ! blocked active\nview Waiting = [>] | @waiting\nset inbox = Capture\nlanes section\n---\n# This week\n"
        + "[-] Kitchen renovation @house @@home #marc !! <- 2027-01-05 -> 2027-01-15 ~3d << ^plm ^r4k https://example.com/quote @due=2030-01-01\n"
        + "    > 2027-01-12 ana: waiting for the figures\n"
        + "    ticket:: ABC-1234\n"
        + "    A continuation line.\n"
        + "    [ ] Sub [[work#^r4k|the cert task]]\n"
        + "\n"
        + "Some text\n";

    private static JsonNode Project(string text) => JsonNode.Parse(TodoDataModel.ToJson(TodoParser.Parse(text)))!;

    [Fact]
    public void HeaderAndLinesFollowTheSpecExample()
    {
        JsonNode root = Project(Sheet);
        JsonNode header = root["header"]!;

        Assert.Equal("0.1", (string?)header["version"]);
        Assert.Equal("!", (string?)header["statuses"]![0]!["char"]);
        Assert.Equal("blocked", (string?)header["statuses"]![0]!["name"]);
        Assert.Equal("active", (string?)header["statuses"]![0]!["kind"]);
        Assert.Equal("Waiting", (string?)header["views"]![0]!["name"]);
        Assert.Equal("[>] | @waiting", (string?)header["views"]![0]!["query"]);
        Assert.Equal("Capture", (string?)header["settings"]!["inbox"]);
        Assert.Equal("section", (string?)header["settings"]!["lanes"]);
        Assert.Equal(
            ["header", "header", "header", "header", "header", "header", "header", "heading", "task", "note", "property", "description", "task", "blank", "text"],
            root["lines"]!.AsArray().Select(static n => (string?)n));
    }

    [Fact]
    public void TasksCarryTheDocumentedFields()
    {
        JsonNode task = Project(Sheet)["tasks"]![0]!;

        Assert.Equal(9, (int?)task["line"]);
        Assert.Equal("-", (string?)task["status"]);
        Assert.Equal("active", (string?)task["kind"]);
        Assert.Equal("Kitchen renovation", (string?)task["title"]);
        Assert.Equal("This week", (string?)task["section"]);
        Assert.Equal("r4k", (string?)task["id"]);
        Assert.Equal("2027-01-15", (string?)task["due"]);
        Assert.Equal("2027-01-05", (string?)task["start"]);
        Assert.Equal(2, (int?)task["priority"]);
        Assert.Equal(1440, (int?)task["estimate"]);
        Assert.Equal("home", (string?)task["category"]);
        Assert.Equal(["marc"], task["people"]!.AsArray().Select(static n => (string?)n));
        Assert.Equal(["plm"], task["after"]!.AsArray().Select(static n => (string?)n));
        Assert.Equal(1, task["tags"]!.AsArray().Count);
        Assert.Equal("house", (string?)task["tags"]![0]!["name"]);
        Assert.Null(task["tags"]![0]!["value"]);
        Assert.Equal(["https://example.com/quote"], task["links"]!.AsArray().Select(static n => (string?)n));
        Assert.Equal("2027-01-12", (string?)task["notes"]![0]!["date"]);
        Assert.Equal("ana", (string?)task["notes"]![0]!["who"]);
        Assert.Equal("waiting for the figures", (string?)task["notes"]![0]!["text"]);
        Assert.Equal("ticket", (string?)task["properties"]![0]!["name"]);
        Assert.Equal("ABC-1234", (string?)task["properties"]![0]!["value"]);
        Assert.Equal(["A continuation line."], task["description"]!.AsArray().Select(static n => (string?)n));
        Assert.Empty(task["sheetLinks"]!.AsArray());
    }

    [Fact]
    public void SubtasksNestWithTheSameShapeAndAbsentValuesAreNull()
    {
        JsonNode child = Project(Sheet)["tasks"]![0]!["children"]![0]!;

        Assert.Equal(13, (int?)child["line"]);
        Assert.Equal(" ", (string?)child["status"]);
        Assert.Equal("open", (string?)child["kind"]);
        Assert.Equal("Sub the cert task", (string?)child["title"]);
        Assert.Equal("This week", (string?)child["section"]);
        Assert.Null(child["id"]);
        Assert.Null(child["due"]);
        Assert.Null(child["priority"]);
        Assert.Null(child["estimate"]);
        Assert.Null(child["category"]);
        Assert.Empty(child["children"]!.AsArray());
        Assert.Equal("work", (string?)child["sheetLinks"]![0]!["file"]);
        Assert.Null(child["sheetLinks"]![0]!["heading"]);
        Assert.Equal("r4k", (string?)child["sheetLinks"]![0]!["id"]);
        Assert.Equal("the cert task", (string?)child["sheetLinks"]![0]!["label"]);
    }

    [Fact]
    public void AFileWithoutAHeaderHasANullHeaderAndALinkWithoutTextHasANullLabel()
    {
        JsonNode root = Project("# A\n[ ] go [[work#Next week]]\nplain text\n");

        Assert.Null(root["header"]);
        Assert.Equal(["heading", "task", "text"], root["lines"]!.AsArray().Select(static n => (string?)n));
        Assert.Null(root["tasks"]![0]!["sheetLinks"]![0]!["label"]);
        Assert.Equal("Next week", (string?)root["tasks"]![0]!["sheetLinks"]![0]!["heading"]);
    }
}
