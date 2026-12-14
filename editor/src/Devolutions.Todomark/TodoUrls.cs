namespace Devolutions.Todomark;

using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

// A short, readable name for a web link, so a long pasted URL does not drown the task text.
// It is display only: the file keeps the URL exactly as written.
public static partial class TodoUrls
{
    private const int MaxLabel = 40;

    [GeneratedRegex(@"(?:^|[/=])([A-Z][A-Z0-9]{1,9}-\d+)(?:$|[/?&#])")]
    private static partial Regex IssueKeyRegex();

    [GeneratedRegex(@"[?&]topicid=(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex TopicIdRegex();

    public static string ShortLabel(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Scheme is not ("http" or "https") || uri.Host.Length == 0)
        {
            return url;
        }

        string[] segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToArray();

        // Issue trackers (Jira, YouTrack, Linear): the key says it all.
        Match key = IssueKeyRegex().Match(uri.AbsolutePath + uri.Query);
        if (key.Success)
        {
            return key.Groups[1].Value;
        }

        string host = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
        if (host.Equals("github.com", StringComparison.OrdinalIgnoreCase) && segments.Length >= 2)
        {
            string repo = segments[0] + "/" + segments[1];
            return segments.Length >= 4 && segments[2] is "issues" or "pull" or "discussions" && int.TryParse(segments[3], out _)
                ? repo + "#" + segments[3]
                : repo;
        }

        string site = SiteName(host);
        Match topic = TopicIdRegex().Match(uri.Query);
        if (topic.Success)
        {
            return site + " · topic " + topic.Groups[1].Value;
        }

        // The last segment that reads as words (a slug), skipping ids and file names.
        string? slug = segments.Reverse().FirstOrDefault(static s => s.Any(char.IsLetter) && !s.Contains('.') && (s.Contains('-') || s.Contains('_') || s.All(char.IsLetter)));
        if (slug == null)
        {
            return site;
        }

        string words = slug.Replace('-', ' ').Replace('_', ' ').Trim().ToLower(CultureInfo.InvariantCulture);
        string label = site + " · " + words;
        return label.Length <= MaxLabel ? label : label[..(MaxLabel - 1)].TrimEnd() + "…";
    }

    // forum.example.net -> forum, docs.example.com -> docs, example.com -> example.
    private static string SiteName(string host)
    {
        string[] parts = host.Split('.');
        if (parts.Length <= 1)
        {
            return host;
        }

        return parts.Length > 2 ? parts[0] : parts[^2];
    }
}
