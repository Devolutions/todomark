namespace Devolutions.Todomark.Tests;

using System;
using System.IO;
using System.Text;
using Xunit;

public sealed class TodoFileEncodingTests : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), "todomark-enc-" + Guid.NewGuid().ToString("N") + ".txt");

    public void Dispose() => File.Delete(this.path);

    private string RoundTrip(byte[] bytes, Func<string, string> edit)
    {
        File.WriteAllBytes(this.path, bytes);
        using TodoFileStore store = new(this.path);
        string text = store.Load();
        Assert.True(store.Save(edit(text)));
        return text;
    }

    [Fact]
    public void Windows1252KeepsItsAccents()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Encoding ansi = Encoding.GetEncoding(1252);
        string read = this.RoundTrip(ansi.GetBytes("[ ] Réviser le café\n"), static t => t + "[ ] Été\n");
        Assert.Equal("[ ] Réviser le café\n", read);
        Assert.Equal(ansi.GetBytes("[ ] Réviser le café\n[ ] Été\n"), File.ReadAllBytes(this.path));
    }

    [Fact]
    public void Windows1252MovesToUtf8OnlyForACharacterItCannotHold()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        this.RoundTrip(Encoding.GetEncoding(1252).GetBytes("[ ] café\n"), static t => t + "[ ] 🎉\n");
        Assert.Equal("[ ] café\n[ ] 🎉\n", new UTF8Encoding(false, true).GetString(File.ReadAllBytes(this.path)));
    }

    [Fact]
    public void Utf8BomIsKept()
    {
        this.RoundTrip([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("[ ] é\n")], static t => t + "[ ] b\n");
        Assert.Equal([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("[ ] é\n[ ] b\n")], File.ReadAllBytes(this.path));
    }

    [Fact]
    public void PlainUtf8StaysWithoutABom()
    {
        this.RoundTrip(Encoding.UTF8.GetBytes("[ ] é\n"), static t => t + "[ ] b\n");
        Assert.Equal(Encoding.UTF8.GetBytes("[ ] é\n[ ] b\n"), File.ReadAllBytes(this.path));
    }
}
