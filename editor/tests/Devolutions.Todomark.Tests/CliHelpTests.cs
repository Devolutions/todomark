namespace Devolutions.Todomark.Tests;

using System;
using System.IO;
using Devolutions.Todomark.Cli;

public sealed class CliHelpTests : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), "todomark-help-" + Guid.NewGuid().ToString("N") + ".todo");

    public CliHelpTests()
    {
        File.WriteAllText(this.path, "# Inbox\n[ ] Buy milk\n[ ] Call Bob\n");
    }

    public void Dispose()
    {
        File.Delete(this.path);
    }

    private static (int Code, string Out, string Err) Run(Action<string, int>? open, params string[] args)
    {
        StringWriter output = new();
        StringWriter error = new();
        int code = TodoCli.Run(args, output, error, new DateTime(2026, 12, 14), open);
        return (code, output.ToString(), error.ToString());
    }

    [Theory]
    [InlineData("--version")]
    [InlineData("version")]
    public void VersionPrintsTheProductVersion(string arg)
    {
        (int code, string output, _) = Run(null, arg);
        Assert.Equal(TodoCli.Ok, code);
        Assert.StartsWith("Todomark ", output);
    }

    [Fact]
    public void NoArgumentsPrintsTheShortUsage()
    {
        (int code, _, string error) = Run(null);
        Assert.Equal(TodoCli.UsageError, code);
        Assert.Contains("Todomark help <command>", error);
    }

    [Theory]
    [InlineData("help", "add")]
    [InlineData("add", "--help")]
    public void HelpOnACommandShowsOnlyThatCommandWithExamples(string first, string second)
    {
        (int code, string output, _) = Run(null, first, second);
        Assert.Equal(TodoCli.Ok, code);
        Assert.StartsWith("Todomark add ", output);
        Assert.DoesNotContain("reopen", output);
    }

    [Fact]
    public void FullHelpHasExamples()
    {
        Assert.Contains("examples:", Run(null, "help").Out);
    }

    [Fact]
    public void MistypedCommandSuggestsTheClosestOne()
    {
        (int code, _, string error) = Run(null, "lst");
        Assert.Equal(TodoCli.UsageError, code);
        Assert.Contains("did you mean 'list'?", error);
        Assert.StartsWith("Todomark: ", error);
    }

    [Fact]
    public void FarOffCommandGetsNoSuggestion()
    {
        Assert.DoesNotContain("did you mean", Run(null, "xyzzyplugh").Err);
    }

    [Fact]
    public void OpenHandsTheFileAndTaskLineToTheApp()
    {
        (string File, int Line)? opened = null;
        (int code, _, _) = Run((f, l) => opened = (f, l), "open", "bob", "--file", this.path);
        Assert.Equal(TodoCli.Ok, code);
        Assert.Equal((Path.GetFullPath(this.path), 2), opened);
    }

    [Fact]
    public void OpenWithoutTheAppIsAUsageError()
    {
        Assert.Equal(TodoCli.UsageError, Run(null, "open", "bob", "--file", this.path).Code);
    }

    [Fact]
    public void ImportNeedsAnExplicitFile()
    {
        (int code, _, string error) = Run(null, "import");
        Assert.Equal(TodoCli.UsageError, code);
        Assert.Contains("import needs --file", error);
    }

    [Theory]
    [InlineData("list", true)]
    [InlineData("open", true)]
    [InlineData("--version", true)]
    [InlineData("notes.todomark", false)]
    public void IsCommandTellsCommandsFromFiles(string arg, bool expected)
    {
        Assert.Equal(expected, TodoCli.IsCommand(arg));
    }
}
