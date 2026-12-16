namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

// A published release: its version (the tag without the v), its page, and the file this install would download.
public sealed record TodoRelease(string Version, string PageUrl, string? DownloadUrl);

// Reads GitHub's "latest release" answer for the Todomark repository. JsonDocument only, so NativeAOT builds keep it.
public static class TodoUpdates
{
    public const string LatestReleaseApi = "https://api.github.com/repos/Devolutions/todomark/releases/latest";

    public const string ReleasesPage = "https://github.com/Devolutions/todomark/releases/latest";

    // Kind is how this copy was installed (msi, zip, msix, dmg, deb, rpm, tar): it picks the file to offer.
    public static TodoRelease? Parse(string json, string rid, string kind)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || IsTrue(root, "draft") || IsTrue(root, "prerelease"))
            {
                return null;
            }

            string? tag = Text(root, "tag_name");
            if (string.IsNullOrWhiteSpace(tag) || ToVersion(tag) == null)
            {
                return null;
            }

            List<(string Name, string Url)> assets = [];
            if (root.TryGetProperty("assets", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement asset in list.EnumerateArray())
                {
                    if (Text(asset, "name") is { } name && Text(asset, "browser_download_url") is { } url)
                    {
                        assets.Add((name, url));
                    }
                }
            }

            return new TodoRelease(tag.Trim().TrimStart('v', 'V'), Text(root, "html_url") ?? ReleasesPage, PickAsset(assets, rid, kind));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // The package that upgrades this kind of install, then the portable archive of the same platform as a fallback.
    public static string? PickAsset(IEnumerable<(string Name, string Url)> assets, string rid, string kind)
    {
        string[] order = kind switch
        {
            "msi" => [".msi", ".zip"],

            // Only its own package updates an MSIX in place; the MSI would install a second Todomark beside it.
            "msix" => [".msix"],
            "zip" => [".zip", ".msi"],
            "dmg" => [".dmg", ".tar.gz"],
            "deb" => [".deb", ".tar.gz"],
            "rpm" => [".rpm", ".tar.gz"],
            _ => [".tar.gz", ".zip"],
        };
        List<(string Name, string Url)> mine = [.. assets.Where(a => a.Name.StartsWith("Devolutions.Todomark-", StringComparison.OrdinalIgnoreCase))];
        foreach (string extension in order)
        {
            if (mine.FirstOrDefault(a => a.Name.EndsWith("-" + rid + extension, StringComparison.OrdinalIgnoreCase)) is { Url: { } url })
            {
                return url;
            }
        }

        return null;
    }

    private const string ReleaseFiles = "/Devolutions/todomark/releases/download/";

    // The only addresses the app downloads a package from: a file of this repository's releases, over https from
    // github.com, with the name the release workflow gives it (so it is also safe as a file name and in a script).
    public static bool IsReleaseFile(string? url) => ReleaseFileName(url) != null;

    public static string? ReleaseFileName(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps
            || !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
            || !uri.AbsolutePath.StartsWith(ReleaseFiles, StringComparison.OrdinalIgnoreCase)
            || uri.Query.Length > 0 || uri.Fragment.Length > 0)
        {
            return null;
        }

        string[] parts = uri.AbsolutePath[ReleaseFiles.Length..].Split('/');
        if (parts.Length != 2 || !parts[1].StartsWith("Devolutions.Todomark-", StringComparison.Ordinal))
        {
            return null;
        }

        foreach (char c in parts[0] + parts[1])
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '.' or '-'))
            {
                return null;
            }
        }

        return parts[1];
    }

    // SHA256SUMS.txt sits beside every file of a release.
    public static string? ChecksumsUrl(string? downloadUrl) =>
        ReleaseFileName(downloadUrl) is { } name ? downloadUrl![..^name.Length] + "SHA256SUMS.txt" : null;

    // The SHA-256 of one file in a SHA256SUMS.txt ("<64 hex>  <name>" per line), lower case; null when it is not listed.
    public static string? FindChecksum(string sums, string fileName)
    {
        foreach (string raw in sums.Split('\n'))
        {
            string line = raw.Trim();
            int space = line.IndexOf(' ');
            if (space != 64 || !string.Equals(line[space..].TrimStart(' ', '*'), fileName, StringComparison.Ordinal))
            {
                continue;
            }

            string hash = line[..64];
            return hash.All(Uri.IsHexDigit) ? hash.ToLowerInvariant() : null;
        }

        return null;
    }

    // True when latest is a higher version than current. A leading v, a -suffix and +build metadata are ignored.
    public static bool IsNewer(string latest, string current) =>
        ToVersion(latest) is { } a && ToVersion(current) is { } b && Normalize(a) > Normalize(b);

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));

    private static Version? ToVersion(string text)
    {
        string s = text.Trim().TrimStart('v', 'V');
        int cut = s.IndexOfAny(['+', '-', ' ']);
        return Version.TryParse(cut >= 0 ? s[..cut] : s, out Version? version) ? version : null;
    }

    private static bool IsTrue(JsonElement element, string name) => element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.True;

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
