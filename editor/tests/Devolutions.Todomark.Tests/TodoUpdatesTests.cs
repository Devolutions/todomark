namespace Devolutions.Todomark.Tests;

using Xunit;

public class TodoUpdatesTests
{
    private const string Latest = """
        {
          "tag_name": "v2027.2.0.0",
          "html_url": "https://github.com/Devolutions/todomark/releases/tag/v2027.2.0.0",
          "draft": false,
          "prerelease": false,
          "assets": [
            { "name": "Devolutions.Todomark-2027.2.0.0-win-x64.msi", "browser_download_url": "https://x/win-x64.msi" },
            { "name": "Devolutions.Todomark-2027.2.0.0-win-x64.zip", "browser_download_url": "https://x/win-x64.zip" },
            { "name": "Devolutions.Todomark-2027.2.0.0-win-arm64.msi", "browser_download_url": "https://x/win-arm64.msi" },
            { "name": "Devolutions.Todomark-2027.2.0.0-win-x64.msix", "browser_download_url": "https://x/win-x64.msix" },
            { "name": "Devolutions.Todomark-win-x64.appinstaller", "browser_download_url": "https://x/feed" },
            { "name": "Devolutions.Todomark-2027.2.0.0-osx-arm64.dmg", "browser_download_url": "https://x/osx-arm64.dmg" },
            { "name": "Devolutions.Todomark-2027.2.0.0-linux-x64.deb", "browser_download_url": "https://x/linux-x64.deb" },
            { "name": "Devolutions.Todomark-2027.2.0.0-linux-x64.tar.gz", "browser_download_url": "https://x/linux-x64.tar.gz" },
            { "name": "SHA256SUMS.txt", "browser_download_url": "https://x/sums" }
          ]
        }
        """;

    [Theory]
    [InlineData("win-x64", "msi", "https://x/win-x64.msi")]
    [InlineData("win-x64", "zip", "https://x/win-x64.zip")]
    [InlineData("win-x64", "msix", "https://x/win-x64.msix")]
    [InlineData("win-arm64", "msix", null)]
    [InlineData("win-arm64", "zip", "https://x/win-arm64.msi")]
    [InlineData("osx-arm64", "dmg", "https://x/osx-arm64.dmg")]
    [InlineData("linux-x64", "deb", "https://x/linux-x64.deb")]
    [InlineData("linux-x64", "rpm", "https://x/linux-x64.tar.gz")]
    [InlineData("osx-x64", "dmg", null)]
    public void TheDownloadMatchesThePlatformAndTheWayItWasInstalled(string rid, string kind, string? expected)
    {
        TodoRelease? release = TodoUpdates.Parse(Latest, rid, kind);

        Assert.NotNull(release);
        Assert.Equal("2027.2.0.0", release.Version);
        Assert.Equal("https://github.com/Devolutions/todomark/releases/tag/v2027.2.0.0", release.PageUrl);
        Assert.Equal(expected, release.DownloadUrl);
    }

    [Theory]
    [InlineData("""{ "tag_name": "v2027.3", "draft": true }""")]
    [InlineData("""{ "tag_name": "v2027.3", "prerelease": true }""")]
    [InlineData("""{ "tag_name": "nightly" }""")]
    [InlineData("""{ "message": "Not Found" }""")]
    [InlineData("<html>rate limited</html>")]
    public void DraftsPreReleasesAndOddAnswersAreNoRelease(string json) => Assert.Null(TodoUpdates.Parse(json, "win-x64", "zip"));

    [Theory]
    [InlineData("2027.2.0.0", "2027.1.0.0", true)]
    [InlineData("v2027.1.0.1", "2027.1.0.0+abc123", true)]
    [InlineData("2027.1", "2027.1.0.0", false)]
    [InlineData("2027.1.0.0", "2027.1.0.0", false)]
    [InlineData("2026.9.0.0", "2027.1.0.0", false)]
    [InlineData("2027.2.0.0", "unknown", false)]
    public void OnlyAHigherVersionIsNewer(string latest, string current, bool newer) => Assert.Equal(newer, TodoUpdates.IsNewer(latest, current));

    private const string Msi = "https://github.com/Devolutions/todomark/releases/download/v2027.1.4/Devolutions.Todomark-2027.1.4-win-x64.msi";

    [Theory]
    [InlineData(Msi, "Devolutions.Todomark-2027.1.4-win-x64.msi")]
    [InlineData("http://github.com/Devolutions/todomark/releases/download/v2027.1.4/Devolutions.Todomark-2027.1.4-win-x64.msi", null)]
    [InlineData("https://github.com.evil.example/Devolutions/todomark/releases/download/v2027.1.4/Devolutions.Todomark-2027.1.4-win-x64.msi", null)]
    [InlineData("https://github.com/someone/todomark/releases/download/v2027.1.4/Devolutions.Todomark-2027.1.4-win-x64.msi", null)]
    [InlineData("https://github.com/Devolutions/todomark/releases/download/v2027.1.4/other.msi", null)]
    [InlineData("https://github.com/Devolutions/todomark/releases/download/v2027.1.4/Devolutions.Todomark-1%26calc.msi", null)]
    [InlineData("https://github.com/Devolutions/todomark/releases/download/v2027.1.4/x/Devolutions.Todomark-2027.1.4-win-x64.msi", null)]
    [InlineData(Msi + "?a=b", null)]
    [InlineData("https://x/win-x64.msi", null)]
    [InlineData(null, null)]
    public void OnlyAFileOfThisRepositorysReleasesIsDownloaded(string? url, string? name)
    {
        Assert.Equal(name, TodoUpdates.ReleaseFileName(url));
        Assert.Equal(name != null, TodoUpdates.IsReleaseFile(url));
    }

    [Fact]
    public void TheChecksumListSitsBesideTheFile()
    {
        Assert.Equal("https://github.com/Devolutions/todomark/releases/download/v2027.1.4/SHA256SUMS.txt", TodoUpdates.ChecksumsUrl(Msi));
        Assert.Null(TodoUpdates.ChecksumsUrl("https://x/win-x64.msi"));
    }

    [Fact]
    public void AChecksumIsReadForTheExactFileName()
    {
        string a = new('a', 64);
        string b = new('B', 64);
        string sums = a + "  Devolutions.Todomark-2027.1.4-win-x64.msi\r\n" + b + "  Devolutions.Todomark-2027.1.4-win-x64.zip\n" + new string('z', 64) + "  bad.zip\nshort  x.msi\n";

        Assert.Equal(a, TodoUpdates.FindChecksum(sums, "Devolutions.Todomark-2027.1.4-win-x64.msi"));
        Assert.Equal(b.ToLowerInvariant(), TodoUpdates.FindChecksum(sums, "Devolutions.Todomark-2027.1.4-win-x64.zip"));
        Assert.Null(TodoUpdates.FindChecksum(sums, "bad.zip"));
        Assert.Null(TodoUpdates.FindChecksum(sums, "x.msi"));
        Assert.Null(TodoUpdates.FindChecksum(sums, "Devolutions.Todomark-2027.1.4-win-x64"));
    }
}
