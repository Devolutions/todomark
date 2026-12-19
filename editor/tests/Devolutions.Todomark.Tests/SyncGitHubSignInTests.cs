namespace Devolutions.Todomark.Tests;

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Devolutions.Todomark.Sync;
using Devolutions.Todomark.Sync.GitHub;
using Xunit;

public sealed class SyncGitHubSignInTests
{
    private static readonly GitHubDeviceCode Code = new("dev", "ABCD-1234", new Uri("https://github.com/login/device"), TimeSpan.FromMinutes(15), TimeSpan.Zero);

    public SyncGitHubSignInTests() => Environment.SetEnvironmentVariable("TODOMARK_GITHUB_CLIENT_ID", "test-client");

    [Fact]
    public void APastedTokenAndASignInBothRoundTrip()
    {
        Assert.Equal(new GitHubToken("github_pat_x"), GitHubToken.Parse("github_pat_x"));
        Assert.Equal("github_pat_x", new GitHubToken("github_pat_x").Serialize());

        var signedIn = new GitHubToken("ghu_a", "ghr_b", DateTimeOffset.FromUnixTimeSeconds(1_900_000_000));
        Assert.Equal(signedIn, GitHubToken.Parse(signedIn.Serialize()));
        Assert.True(signedIn.IsDue(DateTimeOffset.FromUnixTimeSeconds(1_900_000_000 - 60)));
        Assert.False(signedIn.IsDue(DateTimeOffset.FromUnixTimeSeconds(1_900_000_000 - 3600)));
        Assert.False(new GitHubToken("github_pat_x").IsDue(DateTimeOffset.MaxValue));
    }

    [Fact]
    public async Task WaitingKeepsAskingUntilTheUserApproves()
    {
        var github = new Answers(
            """{"error":"authorization_pending"}""",
            """{"error":"slow_down","interval":0}""",
            """{"access_token":"ghu_a","refresh_token":"ghr_b","expires_in":28800,"token_type":"bearer"}""");
        var token = await GitHubSignIn.WaitAsync(new HttpClient(github), Code, TimeProvider.System, TestContext.Current.CancellationToken);
        Assert.Equal("ghu_a", token.Access);
        Assert.Equal("ghr_b", token.Refresh);
        Assert.Equal(3, github.Requests.Count);
        Assert.All(github.Requests, body => Assert.Contains("client_id=test-client", body, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("access_denied")]
    [InlineData("expired_token")]
    public async Task ARefusedOrExpiredCodeStops(string error)
    {
        var github = new Answers("{\"error\":\"" + error + "\"}");
        await Assert.ThrowsAsync<SyncAuthException>(() => GitHubSignIn.WaitAsync(new HttpClient(github), Code, TimeProvider.System, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AFailedRefreshAsksToSignInAgain()
    {
        var github = new Answers("""{"error":"bad_refresh_token"}""");
        var ex = await Assert.ThrowsAsync<SyncAuthException>(() => GitHubSignIn.RefreshAsync(new HttpClient(github), new GitHubToken("a", "r", DateTimeOffset.UnixEpoch), TimeProvider.System, TestContext.Current.CancellationToken));
        Assert.Contains("Sign in again", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheLibraryRepositoryIsCreatedPrivateWhenMissing()
    {
        var github = new Answers(
            (HttpStatusCode.OK, """{"login":"me"}"""),
            (HttpStatusCode.NotFound, "{}"),
            (HttpStatusCode.Created, """{"full_name":"me/todomark-library"}"""));
        var (owner, repository, created) = await GitHubSignIn.PrepareRepositoryAsync(new HttpClient(github), new GitHubToken("a"), GitHubSignIn.DefaultRepository, TestContext.Current.CancellationToken);
        Assert.Equal(("me", "todomark-library", true), (owner, repository, created));
        Assert.Contains("\"private\":true", github.Requests[2], StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnExistingLibraryRepositoryIsReused()
    {
        var github = new Answers((HttpStatusCode.OK, """{"login":"me"}"""), (HttpStatusCode.OK, """{"private":true}"""));
        var (_, _, created) = await GitHubSignIn.PrepareRepositoryAsync(new HttpClient(github), new GitHubToken("a"), GitHubSignIn.DefaultRepository, TestContext.Current.CancellationToken);
        Assert.False(created);
        Assert.Equal(2, github.Requests.Count);
    }

    [Fact]
    public async Task APublicLibraryRepositoryIsRefused()
    {
        var github = new Answers((HttpStatusCode.OK, """{"login":"me"}"""), (HttpStatusCode.OK, """{"private":false}"""));
        var error = await Assert.ThrowsAsync<SyncException>(() => GitHubSignIn.PrepareRepositoryAsync(new HttpClient(github), new GitHubToken("a"), GitHubSignIn.DefaultRepository, TestContext.Current.CancellationToken));
        Assert.Contains("public", error.Message, StringComparison.Ordinal);
    }

    private sealed class Answers : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode, string)> answers = new();

        public Answers(params string[] bodies)
        {
            foreach (var body in bodies)
            {
                answers.Enqueue((HttpStatusCode.OK, body));
            }
        }

        public Answers(params (HttpStatusCode, string)[] replies)
        {
            foreach (var reply in replies)
            {
                answers.Enqueue(reply);
            }
        }

        public List<string> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.Content is null ? request.RequestUri!.ToString() : await request.Content.ReadAsStringAsync(cancellationToken));
            var (status, body) = answers.Dequeue();
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
