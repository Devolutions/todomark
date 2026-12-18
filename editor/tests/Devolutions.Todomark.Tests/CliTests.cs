namespace Devolutions.Todomark.Tests;

using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Devolutions.Todomark.Cli;

public sealed class CliTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 14, 10, 0, 0); // a Monday

    private const string Sheet = "---\r\nstatus ? review active\r\n---\r\n\r\n# Work\r\n[ ] Write report   @@ops ^rep\r\n    > 2026-12-01 me: started\r\n[ ] Call Bob\r\n[x] Call Alice\r\n\r\n# Inbox\r\n[ ] Buy milk\r\n";

    private readonly string path = Path.Combine(Path.GetTempPath(), "todomark-cli-" + Guid.NewGuid().ToString("N") + ".todo");

    public CliTests()
    {
        File.WriteAllText(this.path, Sheet);
    }

    public void Dispose()
    {
        File.Delete(this.path);
    }

    private (int Code, string Out, string Err) Run(params string[] args)
    {
        StringWriter output = new();
        StringWriter error = new();
        int code = TodoCli.Run([.. args, "--file", this.path], output, error, Now);
        return (code, output.ToString(), error.ToString());
    }

    private string Text => File.ReadAllText(this.path);

    [Fact]
    public void AddGoesToInboxAndKeepsOtherBytes()
    {
        Assert.Equal(0, this.Run("add", "Pay rent").Code);
        Assert.Equal(Sheet.Replace("[ ] Buy milk\r\n", "[ ] Buy milk\r\n[ ] Pay rent\r\n"), this.Text);
    }

    [Fact]
    public void AddConvertsTypedDateAndCreatesSection()
    {
        Assert.Equal(0, this.Run("add", "Plan trip friday", "--section", "Home", "--today").Code);
        Assert.EndsWith("[ ] Buy milk\r\n\r\n# Home\r\n[ ] Plan trip -> 2026-12-18 @day=2026-12-14\r\n", this.Text);
    }

    [Fact]
    public void AddUnderTaskAddsIndentedSubtaskAfterChildren()
    {
        Assert.Equal(0, this.Run("add", "Draft outline", "--under", "^rep", "--due", "tomorrow").Code);
        Assert.Contains("    > 2026-12-01 me: started\r\n    [ ] Draft outline -> 2026-12-15\r\n[ ] Call Bob", this.Text);
    }

    [Fact]
    public void AddFollowsTheInboxSettingWithoutCase()
    {
        File.WriteAllText(this.path, "---\nset inbox = Capture\n---\n# Work\n[ ] A\n\n# capture\n[ ] B\n\n# Later\n[ ] C\n");

        Assert.Equal(0, this.Run("add", "New").Code);

        Assert.Equal("---\nset inbox = Capture\n---\n# Work\n[ ] A\n\n# capture\n[ ] B\n[ ] New\n\n# Later\n[ ] C\n", this.Text);
    }

    [Fact]
    public void AddCreatesTheNamedInboxAtTheEndWhenMissing()
    {
        File.WriteAllText(this.path, "---\nset inbox = Capture\n---\n# Work\n[ ] A\n");

        Assert.Equal(0, this.Run("add", "New").Code);

        Assert.Equal("---\nset inbox = Capture\n---\n# Work\n[ ] A\n\n# Capture\n[ ] New\n", this.Text);
    }

    [Fact]
    public void ASectionOptionBeatsTheInboxSetting()
    {
        File.WriteAllText(this.path, "---\nset inbox = Capture\n---\n# Work\n[ ] A\n# Capture\n");

        Assert.Equal(0, this.Run("add", "New", "--section", "work").Code);

        Assert.Equal("---\nset inbox = Capture\n---\n# Work\n[ ] A\n[ ] New\n# Capture\n", this.Text);
    }

    [Fact]
    public void QuickAddAndAddAgree()
    {
        const string Text = "---\nset inbox = Capture\n---\n# Work\n[ ] A\n";
        TodoDocument doc = TodoParser.Parse(Text);
        File.WriteAllText(this.path, Text);

        Assert.Equal(0, this.Run("add", "New").Code);

        Assert.Equal(string.Join("\n", TodoActions.QuickAdd(doc, "New", Now)), this.Text);
    }

    [Fact]
    public void ParsePrintsTheDataModelAndLeavesTheFileAlone()
    {
        (int code, string output, string _) = this.Run("parse");

        Assert.Equal(0, code);
        Assert.Equal(TodoDataModel.ToJson(TodoParser.Parse(Sheet), indented: true) + Environment.NewLine, output);
        JsonElement root = JsonDocument.Parse(output).RootElement;
        Assert.Equal("review", root.GetProperty("header").GetProperty("statuses")[0].GetProperty("name").GetString());
        Assert.Equal(4, root.GetProperty("tasks").GetArrayLength());
        Assert.Equal(Sheet, this.Text);
        Assert.Equal(2, this.Run("parse", "extra").Code);
    }

    [Fact]
    public void DoneClosesOnlyThatLine()
    {
        Assert.Equal(0, this.Run("done", "bob").Code);
        Assert.Equal(Sheet.Replace("[ ] Call Bob", "[x] Call Bob"), this.Text);
    }

    [Fact]
    public void DoneOnRecurringTaskReopensWithNote()
    {
        File.WriteAllText(this.path, "[ ] Water plants @every=week -> 2026-12-14\n");
        Assert.Equal(0, this.Run("done", "line:1", "--who", "claude").Code);
        Assert.Equal("[ ] Water plants @every=week -> 2026-12-21\n    > 2026-12-14 claude: done, next 2026-12-21\n", this.Text);
    }

    [Fact]
    public void NoteAppendsDatedLineUnderTask()
    {
        Assert.Equal(0, this.Run("note", "^rep", "halfway there").Code);
        Assert.Equal(Sheet.Replace("me: started\r\n", "me: started\r\n    > 2026-12-14 agent: halfway there\r\n"), this.Text);
    }

    [Fact]
    public void AmbiguousSelectorFailsAndListsCandidates()
    {
        (int code, string _, string err) = this.Run("done", "L");
        Assert.Equal(1, code);
        Assert.Contains("8 [ ] Call Bob", err);
        Assert.Contains("12 [ ] Buy milk", err);
        Assert.DoesNotContain("Call Alice", err); // closed tasks are not candidates
        Assert.Equal(Sheet, this.Text);
    }

    [Fact]
    public void ReopenSearchesClosedTasks()
    {
        Assert.Equal(0, this.Run("reopen", "call").Code);
        Assert.Equal(Sheet.Replace("[x] Call Alice", "[ ] Call Alice"), this.Text);
    }

    [Fact]
    public void ListJsonReportsFields()
    {
        (int code, string output, string _) = this.Run("list", "--open", "--section", "work", "--json");
        Assert.Equal(0, code);
        JsonElement[] tasks = JsonDocument.Parse(output).RootElement.EnumerateArray().ToArray();
        Assert.Equal(2, tasks.Length);
        Assert.Equal(6, tasks[0].GetProperty("line").GetInt32());
        Assert.Equal("rep", tasks[0].GetProperty("id").GetString());
        Assert.Equal("ops", tasks[0].GetProperty("category").GetString());
        Assert.Equal("Work", tasks[0].GetProperty("section").GetString());
    }

    [Fact]
    public void ListWithAViewReportsUnsupportedFiltersOnStderr()
    {
        File.WriteAllText(this.path, "---\nview Mixed = open est>2h\n---\n[ ] A\n[x] B\n");

        (int code, string output, string err) = this.Run("list", "--view", "Mixed");

        Assert.Equal(0, code);
        Assert.Contains("est>2h", err);
        Assert.Contains("[ ] A", output);
        Assert.DoesNotContain("[x] B", output);
    }

    [Fact]
    public void ListWithAnOutOfRangeDueOffsetReportsItWithoutFailing()
    {
        File.WriteAllText(this.path, "---\nview Mixed = open due<=+999999999999999999999\n---\n[ ] A\n[x] B\n");

        (int code, string output, string err) = this.Run("list", "--view", "Mixed");

        Assert.Equal(0, code);
        Assert.Contains("due<=+999999999999999999999", err);
        Assert.Contains("[ ] A", output);
        Assert.DoesNotContain("[x] B", output);
    }

    [Fact]
    public void StatusAtWritesDoing()
    {
        File.WriteAllText(this.path, "[ ] A\n");

        Assert.Equal(0, this.Run("status", "line:1", "@").Code);
        Assert.Equal("[-] A\n", this.Text);
    }

    [Fact]
    public void EditAndRemoveTouchOnlyTheirLines()
    {
        Assert.Equal(0, this.Run("edit", "milk", "Buy oat milk").Code);
        Assert.Equal(0, this.Run("remove", "^rep").Code);
        Assert.Equal(Sheet.Replace("[ ] Write report   @@ops ^rep\r\n    > 2026-12-01 me: started\r\n", string.Empty).Replace("Buy milk", "Buy oat milk"), this.Text);
    }

    [Fact]
    public void UsageAndNotFoundCodes()
    {
        Assert.Equal(2, this.Run("frobnicate").Code);
        Assert.Equal(2, this.Run("add").Code);
        Assert.Equal(1, this.Run("done", "nothing like this").Code);
        Assert.Equal(1, this.Run("show", "line:2").Code);
    }
}
