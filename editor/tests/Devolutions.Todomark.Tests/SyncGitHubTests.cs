namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Devolutions.Todomark.Sync;
using Devolutions.Todomark.Sync.GitHub;

public sealed class SyncGitHubTests
{
    private const string Api = "https://api.github.com/repos/me/tasks";

    [Fact]
    public void BlobShaIsGitsOwn() =>
        // git hash-object of "hello\n"
        Assert.Equal("ce013625030ba8dba906f756967f9e9ca394464a", GitHubSyncProvider.BlobSha(Encoding.UTF8.GetBytes("hello\n")));

    [Fact]
    public async Task ListsTheLibraryUnderItsFolderAndAsksWithAnETagAfterwards()
    {
        var github = new FakeGitHub();
        github.On("GET", "/git/ref/heads/main", _ => Json("""{"object":{"sha":"c1"}}""", etag: "\"e1\""));
        github.On("GET", "/git/commits/c1", _ => Json("""{"tree":{"sha":"t1"}}"""));
        github.On("GET", "/git/trees/t1?recursive=1", _ => Json("""
            {"truncated":false,"tree":[
              {"path":"todo/a.todomark","type":"blob","sha":"s1","size":5},
              {"path":"todo/a.assets","type":"tree","sha":"x"},
              {"path":"README.md","type":"blob","sha":"s2","size":3}]}
            """));
        var provider = github.Provider(folder: "todo");

        var snapshot = await provider.GetSnapshotAsync(null, TestContext.Current.CancellationToken);
        Assert.Equal("c1", snapshot!.Revision);
        Assert.Equal([new RemoteEntry("a.todomark", "s1", 5)], snapshot.Entries);

        github.On("GET", "/git/ref/heads/main", request =>
        {
            Assert.Equal("\"e1\"", string.Join(",", request.Headers.GetValues("If-None-Match")));
            return new HttpResponseMessage(HttpStatusCode.NotModified);
        });
        Assert.Null(await provider.GetSnapshotAsync("c1", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CommitsTextInlineAndImagesAsBlobsInOneCommit()
    {
        var github = new FakeGitHub();
        JsonObject? tree = null;
        github.On("GET", "/git/commits/c1", _ => Json("""{"tree":{"sha":"t1"}}"""));
        github.On("POST", "/git/blobs", _ => Json("""{"sha":"b1"}"""));
        github.On("POST", "/git/trees", request => { tree = Body(request); return Json("""{"sha":"t2"}"""); });
        github.On("POST", "/git/commits", request =>
        {
            var body = Body(request);
            Assert.Equal("laptop: a.todomark +1 -0", (string?)body["message"]);
            Assert.Equal("c1", (string?)body["parents"]![0]);
            return Json("""{"sha":"c2"}""");
        });
        github.On("PATCH", "/git/refs/heads/main", request =>
        {
            Assert.False((bool?)Body(request)["force"]);
            return Json("""{"object":{"sha":"c2"}}""");
        });

        var text = Encoding.UTF8.GetBytes("[ ] one\n");
        var result = await github.Provider().CommitAsync("c1", [new SyncChange("a.todomark", text), new SyncChange("a.assets/p.png", [0xFF, 0xD8]), new SyncChange("old.todomark", null)], "laptop: a.todomark +1 -0", TestContext.Current.CancellationToken);

        Assert.Equal("c2", result.Revision);
        Assert.Equal(GitHubSyncProvider.BlobSha(text), result.Versions["a.todomark"]);
        Assert.Equal("b1", result.Versions["a.assets/p.png"]);
        var items = tree!["tree"]!.AsArray();
        Assert.Equal("t1", (string?)tree["base_tree"]);
        Assert.Equal("[ ] one\n", (string?)items[0]!["content"]);
        Assert.Equal("b1", (string?)items[1]!["sha"]);
        Assert.Null(items[2]!["sha"]);
        Assert.True(items[2]!.AsObject().ContainsKey("sha"));
    }

    [Fact]
    public async Task ABranchMovedByAnotherDeviceIsAConflict()
    {
        var github = new FakeGitHub();
        github.On("GET", "/git/commits/c1", _ => Json("""{"tree":{"sha":"t1"}}"""));
        github.On("POST", "/git/trees", _ => Json("""{"sha":"t2"}"""));
        github.On("POST", "/git/commits", _ => Json("""{"sha":"c2"}"""));
        github.On("PATCH", "/git/refs/heads/main", _ => new HttpResponseMessage(HttpStatusCode.UnprocessableEntity));

        await Assert.ThrowsAsync<SyncConflictException>(() => github.Provider().CommitAsync("c1", [new SyncChange("a.todomark", [65])], "m", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AnEmptyRepositoryIsStartedWithAHiddenMarker()
    {
        var github = new FakeGitHub();
        github.On("GET", "/git/ref/heads/main", _ => new HttpResponseMessage(HttpStatusCode.Conflict));
        github.On("PUT", "/contents/.todomark-library", _ => Json("""{"commit":{"sha":"c0","tree":{"sha":"t0"}}}"""));
        github.On("POST", "/git/trees", request => { Assert.Equal("t0", (string?)Body(request)["base_tree"]); return Json("""{"sha":"t1"}"""); });
        github.On("POST", "/git/commits", _ => Json("""{"sha":"c1"}"""));
        github.On("PATCH", "/git/refs/heads/main", _ => Json("{}"));
        var provider = github.Provider();

        var snapshot = await provider.GetSnapshotAsync(null, TestContext.Current.CancellationToken);
        Assert.Null(snapshot!.Revision);
        var result = await provider.CommitAsync(null, [new SyncChange("a.todomark", [65])], "m", TestContext.Current.CancellationToken);
        Assert.Equal("c1", result.Revision);
    }

    [Fact]
    public async Task ABranchGitHubCantFindIsAnErrorNotAnEmptyLibrary()
    {
        var github = new FakeGitHub();
        github.On("GET", "/git/ref/heads/main", _ => new HttpResponseMessage(HttpStatusCode.NotFound));
        await Assert.ThrowsAsync<SyncAuthException>(() => github.Provider().GetSnapshotAsync(null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ARefusedTokenAndTheRateLimitAreTold()
    {
        var github = new FakeGitHub();
        github.On("GET", "/git/blobs/s1", _ => new HttpResponseMessage(HttpStatusCode.Unauthorized));
        await Assert.ThrowsAsync<SyncAuthException>(() => github.Provider().ReadAsync(new RemoteEntry("a", "s1", 1), TestContext.Current.CancellationToken));

        github.On("GET", "/git/blobs/s1", _ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Forbidden);
            response.Headers.Add("x-ratelimit-remaining", "0");
            response.Headers.Add("x-ratelimit-reset", "2000000000");
            return response;
        });
        var limit = await Assert.ThrowsAsync<SyncRateLimitException>(() => github.Provider().ReadAsync(new RemoteEntry("a", "s1", 1), TestContext.Current.CancellationToken));
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(2000000000), limit.RetryAfter);
    }

    [Fact]
    public void TheRegistryCreatesGitHubFromSettingsAndTheSecretStore()
    {
        var settings = new SyncSettings { ProviderId = "github" };
        settings.Options["owner"] = "me";
        settings.Options["repository"] = "tasks";
        var secrets = new MemorySecrets();
        secrets.Set(GitHubSyncProvider.TokenSecret, "token");

        var provider = SyncProviderRegistry.Default.Create(settings, secrets, new HttpClient());
        Assert.Equal("github", provider.ProviderId);
        Assert.Equal("me/tasks#(default):", provider.AccountKey);

        secrets.Set(GitHubSyncProvider.TokenSecret, null);
        Assert.Throws<SyncAuthException>(() => SyncProviderRegistry.Default.Create(settings, secrets, new HttpClient()));
    }

    private static HttpResponseMessage Json(string json, string? etag = null)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        if (etag is not null)
        {
            response.Headers.ETag = System.Net.Http.Headers.EntityTagHeaderValue.Parse(etag);
        }

        return response;
    }

    private static JsonObject Body(HttpRequestMessage request) => JsonNode.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult())!.AsObject();

    private sealed class MemorySecrets : ISecretStore
    {
        private readonly Dictionary<string, string> values = [];

        public string? Get(string key) => values.TryGetValue(key, out var value) ? value : null;

        public void Set(string key, string? value)
        {
            if (value is null)
            {
                values.Remove(key);
            }
            else
            {
                values[key] = value;
            }
        }
    }

    private sealed class FakeGitHub : HttpMessageHandler
    {
        private readonly Dictionary<string, Func<HttpRequestMessage, HttpResponseMessage>> routes = [];

        public void On(string method, string path, Func<HttpRequestMessage, HttpResponseMessage> answer) => routes[method + " " + Api + path] = answer;

        public GitHubSyncProvider Provider(string? folder = null) => new(new HttpClient(this), "token", "me", "tasks", "main", folder);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("Bearer token", request.Headers.Authorization?.ToString());
            var key = request.Method.Method + " " + request.RequestUri;
            return routes.TryGetValue(key, out var answer)
                ? Task.FromResult(answer(request))
                : throw new InvalidOperationException("Unexpected call " + key + "; known: " + string.Join(", ", routes.Keys.Select(k => k)));
        }
    }
}
