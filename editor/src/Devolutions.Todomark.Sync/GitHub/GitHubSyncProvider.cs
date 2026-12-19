namespace Devolutions.Todomark.Sync.GitHub;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

// A private GitHub repository as the library, through the Git Data API: one commit per sync, whatever the number of
// files, so the repository's history is the library's history. Text goes inline in the tree; only images need a
// blob call each. The branch is checked with an ETag, and GitHub doesn't count a 304 against the rate limit.
public sealed class GitHubSyncProvider : ISyncProvider
{
    public const string Id = "github";
    public const string TokenSecret = "github-token";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly HttpClient http;
    private GitHubToken token;
    private readonly Func<GitHubToken, CancellationToken, Task>? saveToken;
    private readonly TimeProvider time;
    private readonly string owner;
    private readonly string repository;
    private readonly string prefix;
    private string? branch;
    private readonly string? configuredBranch;
    private string? refETag;
    private string? refSha;
    private readonly Dictionary<string, string> treeOfCommit = new(StringComparer.Ordinal);

    public GitHubSyncProvider(HttpClient http, string token, string owner, string repository, string? branch = null, string? folder = null)
        : this(http, new GitHubToken(token), owner, repository, branch, folder, null, null)
    {
    }

    // saveToken keeps a refreshed sign-in (an 8-hour token renewed with its refresh token) in the secret store.
    public GitHubSyncProvider(HttpClient http, GitHubToken token, string owner, string repository, string? branch, string? folder, Func<GitHubToken, CancellationToken, Task>? saveToken, TimeProvider? time)
    {
        this.http = http;
        this.token = token;
        this.saveToken = saveToken;
        this.time = time ?? TimeProvider.System;
        this.owner = owner;
        this.repository = repository;
        this.branch = branch;
        configuredBranch = string.IsNullOrWhiteSpace(branch) ? null : branch;
        var trimmed = (folder ?? "").Trim('/');
        prefix = trimmed.Length == 0 ? "" : trimmed + "/";
    }

    public static SyncProviderDescriptor Descriptor { get; } = new(
        Id,
        "GitHub",
        SyncCapabilities.AtomicCommit | SyncCapabilities.History | SyncCapabilities.BinaryFiles,
        ["owner", "repository", "branch", "folder"],
        [TokenSecret],
        context =>
        {
            var settings = context.Settings;
            var token = GitHubToken.Parse(context.Secrets.Get(TokenSecret) ?? throw new SyncAuthException("Sign in to GitHub in Settings > Sync."));
            var owner = settings.Option("owner") ?? throw new SyncException("The GitHub owner is missing.");
            var repository = settings.Option("repository") ?? throw new SyncException("The GitHub repository is missing.");
            return new GitHubSyncProvider(context.Http, token, owner, repository, settings.Option("branch"), settings.Option("folder"), (fresh, _) =>
            {
                context.Secrets.Set(TokenSecret, fresh.Serialize());
                return Task.CompletedTask;
            }, null);
        });

    public string ProviderId => Id;

    // Owner and repository are case-insensitive on GitHub; branch and folder aren't. The branch is the one configured
    // (or "(default)"), never the one resolved later, so the identity doesn't change after the first sync.
    public string AccountKey => $"{owner.ToLowerInvariant()}/{repository.ToLowerInvariant()}#{configuredBranch ?? "(default)"}:{prefix}";

    public SyncCapabilities Capabilities => Descriptor.Capabilities;

    private string Api => $"https://api.github.com/repos/{owner}/{repository}";

    public async Task<RemoteSnapshot?> GetSnapshotAsync(string? knownRevision, CancellationToken cancellationToken)
    {
        await FreshAsync(cancellationToken).ConfigureAwait(false);
        var name = await BranchAsync(cancellationToken).ConfigureAwait(false);
        using var request = Request(HttpMethod.Get, $"{Api}/git/ref/heads/{name}");
        if (refETag is not null && knownRevision is not null && knownRevision == refSha)
        {
            request.Headers.TryAddWithoutValidation("If-None-Match", refETag);
        }

        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotModified)
        {
            return null;
        }

        // 409: the repository has no commit yet. A 404 is not "empty": GitHub answers it for a deleted branch, and for a
        // private repository the token can no longer reach, and reading it as empty would remove every sheet.
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            throw new SyncAuthException($"GitHub can't find the branch {name} of {owner}/{repository}, or the token can no longer reach it.");
        }

        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            refETag = null;
            refSha = null;
            return new RemoteSnapshot(null, []);
        }

        var json = await ReadJsonAsync(response, cancellationToken).ConfigureAwait(false);
        var sha = (string?)json["object"]?["sha"] ?? throw new SyncException("GitHub returned a branch without a commit.");
        refETag = response.Headers.ETag?.ToString();
        refSha = sha;
        if (sha == knownRevision)
        {
            return null;
        }

        var tree = await TreeOfAsync(sha, cancellationToken).ConfigureAwait(false);
        using var treeRequest = Request(HttpMethod.Get, $"{Api}/git/trees/{tree}?recursive=1");
        using var treeResponse = await http.SendAsync(treeRequest, cancellationToken).ConfigureAwait(false);
        var treeJson = await ReadJsonAsync(treeResponse, cancellationToken).ConfigureAwait(false);
        if ((bool?)treeJson["truncated"] == true)
        {
            throw new SyncException("The repository has too many files for one listing. Use a repository for Todomark only.");
        }

        var entries = new List<RemoteEntry>();
        foreach (var node in treeJson["tree"]?.AsArray() ?? [])
        {
            if ((string?)node?["type"] != "blob")
            {
                continue;
            }

            var path = (string?)node!["path"] ?? "";
            if (!path.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            entries.Add(new RemoteEntry(path[prefix.Length..], (string?)node["sha"] ?? "", (long?)node["size"] ?? 0));
        }

        return new RemoteSnapshot(sha, entries);
    }

    public async Task<byte[]> ReadAsync(RemoteEntry entry, CancellationToken cancellationToken)
    {
        await FreshAsync(cancellationToken).ConfigureAwait(false);
        using var request = Request(HttpMethod.Get, $"{Api}/git/blobs/{entry.Version}");
        request.Headers.Accept.Clear();
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github.raw+json"));
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureAsync(response, cancellationToken).ConfigureAwait(false);
        return await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<CommitResult> CommitAsync(string? baseRevision, IReadOnlyList<SyncChange> changes, string message, CancellationToken cancellationToken)
    {
        await FreshAsync(cancellationToken).ConfigureAwait(false);
        var name = await BranchAsync(cancellationToken).ConfigureAwait(false);
        var parent = baseRevision ?? await StartAsync(name, cancellationToken).ConfigureAwait(false);
        var baseTree = await TreeOfAsync(parent, cancellationToken).ConfigureAwait(false);

        var items = new JsonArray();
        var versions = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var change in changes)
        {
            var item = new JsonObject { ["path"] = prefix + change.Path, ["mode"] = "100644", ["type"] = "blob" };
            if (change.Content is null)
            {
                item["sha"] = null;
            }
            else if (SyncPaths.IsText(change.Path) && TryText(change.Content, out var text))
            {
                item["content"] = text;
                versions[change.Path] = BlobSha(change.Content);
            }
            else
            {
                var blob = await PostAsync($"{Api}/git/blobs", new JsonObject { ["content"] = Convert.ToBase64String(change.Content), ["encoding"] = "base64" }, cancellationToken).ConfigureAwait(false);
                var sha = (string?)blob["sha"] ?? throw new SyncException("GitHub returned a blob without a SHA.");
                item["sha"] = sha;
                versions[change.Path] = sha;
            }

            items.Add(item);
        }

        var tree = await PostAsync($"{Api}/git/trees", new JsonObject { ["base_tree"] = baseTree, ["tree"] = items }, cancellationToken).ConfigureAwait(false);
        var treeSha = (string?)tree["sha"] ?? throw new SyncException("GitHub returned a tree without a SHA.");
        var commit = await PostAsync($"{Api}/git/commits", new JsonObject { ["message"] = message, ["tree"] = treeSha, ["parents"] = new JsonArray(parent) }, cancellationToken).ConfigureAwait(false);
        var commitSha = (string?)commit["sha"] ?? throw new SyncException("GitHub returned a commit without a SHA.");
        treeOfCommit[commitSha] = treeSha;

        // Not forced: if another device moved the branch since parent, GitHub refuses and the engine merges again.
        using var update = Request(HttpMethod.Patch, $"{Api}/git/refs/heads/{name}");
        update.Content = Json(new JsonObject { ["sha"] = commitSha, ["force"] = false });
        using var response = await http.SendAsync(update, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.UnprocessableEntity)
        {
            throw new SyncConflictException("Another device synced first.");
        }

        await EnsureAsync(response, cancellationToken).ConfigureAwait(false);
        refETag = null;
        refSha = commitSha;
        return new CommitResult(commitSha, versions);
    }

    // Git's own id of a file: the SHA-1 of "blob <size>\0" and the bytes. Lets a sync know the version it wrote
    // without asking GitHub again.
    public static string BlobSha(byte[] content)
    {
        var header = Encoding.ASCII.GetBytes($"blob {content.Length.ToString(CultureInfo.InvariantCulture)}\0");
        byte[] all = [.. header, .. content];
#pragma warning disable CA5350 // Git object ids are SHA-1 by definition.
        return Convert.ToHexStringLower(SHA1.HashData(all));
#pragma warning restore CA5350
    }

    private static bool TryText(byte[] content, out string text)
    {
        text = "";
        // A BOM would be lost on the way through a JSON string: send those as a blob.
        if (content.AsSpan().StartsWith(Encoding.UTF8.GetPreamble()))
        {
            return false;
        }

        try
        {
            text = StrictUtf8.GetString(content);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    // The Git Data API can't write to an empty repository: the first commit goes through the Contents API, with a
    // hidden marker the library itself ignores.
    private async Task<string> StartAsync(string name, CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Put, $"{Api}/contents/{prefix}.todomark-library");
        request.Content = Json(new JsonObject
        {
            ["message"] = "Start the Todomark library",
            ["content"] = Convert.ToBase64String(Encoding.UTF8.GetBytes("This repository holds a Todomark library.\n")),
            ["branch"] = name,
        });
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.UnprocessableEntity)
        {
            // Another device started it first, or the marker exists: sync again from what is there.
            throw new SyncConflictException("The library was started by another device.");
        }

        var json = await ReadJsonAsync(response, cancellationToken).ConfigureAwait(false);
        var sha = (string?)json["commit"]?["sha"] ?? throw new SyncException("GitHub returned no commit for the first file.");
        var tree = (string?)json["commit"]?["tree"]?["sha"];
        if (tree is not null)
        {
            treeOfCommit[sha] = tree;
        }

        return sha;
    }

    private async Task<string> TreeOfAsync(string commit, CancellationToken cancellationToken)
    {
        if (treeOfCommit.TryGetValue(commit, out var known))
        {
            return known;
        }

        using var request = Request(HttpMethod.Get, $"{Api}/git/commits/{commit}");
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var json = await ReadJsonAsync(response, cancellationToken).ConfigureAwait(false);
        var tree = (string?)json["tree"]?["sha"] ?? throw new SyncException("GitHub returned a commit without a tree.");
        treeOfCommit[commit] = tree;
        return tree;
    }

    private async Task<string> BranchAsync(CancellationToken cancellationToken)
    {
        if (branch is not null)
        {
            return branch;
        }

        using var request = Request(HttpMethod.Get, Api);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var json = await ReadJsonAsync(response, cancellationToken).ConfigureAwait(false);
        branch = (string?)json["default_branch"] ?? "main";
        return branch;
    }

    private async Task<JsonObject> PostAsync(string url, JsonObject body, CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Post, url);
        request.Content = Json(body);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        return await ReadJsonAsync(response, cancellationToken).ConfigureAwait(false);
    }

    // A sign-in token renewed a few minutes before it lapses, and saved, so no sync fails halfway on an expired token.
    private async Task FreshAsync(CancellationToken cancellationToken)
    {
        if (!token.IsDue(time.GetUtcNow()))
        {
            return;
        }

        token = await GitHubSignIn.RefreshAsync(http, token, time, cancellationToken).ConfigureAwait(false);
        if (saveToken is not null)
        {
            await saveToken(token, cancellationToken).ConfigureAwait(false);
        }
    }

    private HttpRequestMessage Request(HttpMethod method, string url)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Access);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Todomark", null));
        return request;
    }

    private static StringContent Json(JsonObject body) => new(body.ToJsonString(), Encoding.UTF8, "application/json");

    private static async Task<JsonObject> ReadJsonAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await EnsureAsync(response, cancellationToken).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return JsonNode.Parse(text) as JsonObject ?? throw new SyncException("GitHub returned an unexpected answer.");
    }

    private static async Task EnsureAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var remaining = Header(response, "x-ratelimit-remaining");
        if ((response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests) && (remaining == "0" || response.Headers.RetryAfter is not null))
        {
            var reset = long.TryParse(Header(response, "x-ratelimit-reset"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
                ? DateTimeOffset.FromUnixTimeSeconds(seconds)
                : DateTimeOffset.UtcNow + (response.Headers.RetryAfter?.Delta ?? TimeSpan.FromMinutes(1));
            throw new SyncRateLimitException("GitHub asks to wait before the next sync.", reset);
        }

        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
        {
            throw new SyncAuthException("GitHub refused the token, or it has no access to this repository.");
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        throw new SyncException($"GitHub answered {(int)response.StatusCode}: {body}");
    }

    private static string? Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? string.Join(",", values) : null;
}
