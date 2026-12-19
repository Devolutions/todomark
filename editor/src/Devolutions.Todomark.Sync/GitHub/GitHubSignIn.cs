namespace Devolutions.Todomark.Sync.GitHub;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

// A GitHub token as kept in the secret store: a fine-grained token pasted by the user (Access alone), or one from
// "Sign in with GitHub", which expires after 8 hours and comes with a refresh token good for 6 months of disuse.
public sealed record GitHubToken(string Access, string? Refresh = null, DateTimeOffset? ExpiresAt = null)
{
    public bool CanRefresh => Refresh is not null;

    // Due for a refresh: a few minutes early, so a sync never starts with a token about to lapse.
    public bool IsDue(DateTimeOffset now) => CanRefresh && ExpiresAt is { } at && at - now < TimeSpan.FromMinutes(5);

    public string Serialize() => Refresh is null && ExpiresAt is null
        ? Access
        : new JsonObject
        {
            ["access"] = Access,
            ["refresh"] = Refresh,
            ["expires"] = ExpiresAt?.ToUnixTimeSeconds(),
        }.ToJsonString();

    // A plain string is a pasted token, as kept before sign-in existed.
    public static GitHubToken Parse(string stored)
    {
        if (!stored.StartsWith('{'))
        {
            return new GitHubToken(stored);
        }

        try
        {
            var json = JsonNode.Parse(stored)!.AsObject();
            var expires = (long?)json["expires"];
            return new GitHubToken((string?)json["access"] ?? string.Empty, (string?)json["refresh"], expires is { } s ? DateTimeOffset.FromUnixTimeSeconds(s) : null);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or FormatException)
        {
            throw new SyncAuthException("The saved GitHub sign-in is damaged. Sign in again.");
        }
    }
}

// What GitHub gives to show the user: a code to type at VerificationUri, good for ExpiresIn.
public sealed record GitHubDeviceCode(string DeviceCode, string UserCode, Uri VerificationUri, TimeSpan ExpiresIn, TimeSpan Interval);

// "Sign in with GitHub" by the device flow (as the GitHub CLI and VS Code do): no secret in the app, no web page of
// ours, no redirect. The user types a short code on github.com, signed in to whichever account they choose; Todomark
// then creates or finds a private repository there for the library.
public static class GitHubSignIn
{
    // The Devolutions OAuth App ("Todomark", device flow on). Public by design: the device flow has no secret.
    // Empty until it is registered; TODOMARK_GITHUB_CLIENT_ID stands in for testing with an app of one's own.
    public const string RegisteredClientId = "";

    // Private repositories need "repo", which covers every repository of the account: said on the sign-in screen,
    // and why a fine-grained token stays offered for those who want one repository only.
    public const string Scope = "repo";

    public const string DefaultRepository = "todomark-library";

    private const string Web = "https://github.com";
    private const string Api = "https://api.github.com";

    public static string? ClientId => Environment.GetEnvironmentVariable("TODOMARK_GITHUB_CLIENT_ID") is { Length: > 0 } id ? id : RegisteredClientId.Length > 0 ? RegisteredClientId : null;

    public static bool IsAvailable => ClientId is not null;

    public static async Task<GitHubDeviceCode> StartAsync(HttpClient http, CancellationToken cancellationToken)
    {
        var json = await PostFormAsync(http, Web + "/login/device/code", new() { ["client_id"] = RequireClientId(), ["scope"] = Scope }, cancellationToken).ConfigureAwait(false);
        Fail(json);
        return new GitHubDeviceCode(
            (string?)json["device_code"] ?? throw new SyncException("GitHub didn't send a sign-in code."),
            (string?)json["user_code"] ?? throw new SyncException("GitHub didn't send a sign-in code."),
            new Uri((string?)json["verification_uri"] ?? Web + "/login/device"),
            TimeSpan.FromSeconds((int?)json["expires_in"] ?? 900),
            TimeSpan.FromSeconds((int?)json["interval"] ?? 5));
    }

    // Asks until the user approved, refused, or the code ran out; never faster than GitHub allows.
    public static async Task<GitHubToken> WaitAsync(HttpClient http, GitHubDeviceCode code, TimeProvider time, CancellationToken cancellationToken)
    {
        var interval = code.Interval;
        var deadline = time.GetUtcNow() + code.ExpiresIn;
        while (true)
        {
            await Task.Delay(interval, time, cancellationToken).ConfigureAwait(false);
            if (time.GetUtcNow() > deadline)
            {
                throw new SyncAuthException("The sign-in code expired. Start again.");
            }

            var json = await PostFormAsync(http, Web + "/login/oauth/access_token", new()
            {
                ["client_id"] = RequireClientId(),
                ["device_code"] = code.DeviceCode,
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code",
            }, cancellationToken).ConfigureAwait(false);

            switch ((string?)json["error"])
            {
                case null:
                    return TokenFrom(json, time);
                case "authorization_pending":
                    continue;
                case "slow_down":
                    // GitHub sends the new interval; at least 5 seconds more, as its docs say.
                    interval = (int?)json["interval"] is { } seconds ? TimeSpan.FromSeconds(seconds) : interval + TimeSpan.FromSeconds(5);
                    continue;
                case "expired_token":
                    throw new SyncAuthException("The sign-in code expired. Start again.");
                case "access_denied":
                    throw new SyncAuthException("The sign-in was cancelled on GitHub.");
                default:
                    Fail(json);
                    break;
            }
        }
    }

    // A new access token from the refresh token; the device flow needs no secret for it either.
    public static async Task<GitHubToken> RefreshAsync(HttpClient http, GitHubToken token, TimeProvider time, CancellationToken cancellationToken)
    {
        var json = await PostFormAsync(http, Web + "/login/oauth/access_token", new()
        {
            ["client_id"] = RequireClientId(),
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = token.Refresh ?? throw new SyncAuthException("Sign in to GitHub again."),
        }, cancellationToken).ConfigureAwait(false);
        if (json["error"] is not null)
        {
            // Unused for 6 months, or revoked on github.com: only a new sign-in helps.
            throw new SyncAuthException("The GitHub sign-in has expired. Sign in again in Settings > Sync.");
        }

        return TokenFrom(json, time);
    }

    // The signed-in account's login, and its library repository: found when it is there, created private otherwise.
    public static async Task<(string Owner, string Repository, bool Created)> PrepareRepositoryAsync(HttpClient http, GitHubToken token, string name, CancellationToken cancellationToken)
    {
        var user = await SendAsync(http, token, HttpMethod.Get, Api + "/user", null, cancellationToken).ConfigureAwait(false);
        var login = (string?)user.Json?["login"] ?? throw new SyncAuthException("GitHub didn't say which account signed in.");
        var existing = await SendAsync(http, token, HttpMethod.Get, $"{Api}/repos/{login}/{name}", null, cancellationToken).ConfigureAwait(false);
        if (existing.Status == HttpStatusCode.OK)
        {
            // A public one would show readable sheets to anyone: never used as it is.
            if (existing.Json?["private"]?.GetValue<bool>() != true)
            {
                throw new SyncException($"{login}/{name} is public on GitHub. Make it private in its settings, or delete it so Todomark creates a private one.");
            }

            return (login, name, false);
        }

        var body = new JsonObject
        {
            ["name"] = name,
            ["private"] = true,
            ["auto_init"] = false,
            ["description"] = "Todomark sheets, kept in step by Todomark sync",
        };
        var created = await SendAsync(http, token, HttpMethod.Post, Api + "/user/repos", body, cancellationToken).ConfigureAwait(false);
        if (created.Status != HttpStatusCode.Created)
        {
            throw new SyncException($"GitHub couldn't create the private repository {login}/{name} ({(int)created.Status}).");
        }

        return (login, name, true);
    }

    private static string RequireClientId() => ClientId ?? throw new SyncException("Sign in with GitHub isn't set up in this build yet. Use a token instead.");

    private static GitHubToken TokenFrom(JsonObject json, TimeProvider time)
    {
        var access = (string?)json["access_token"] ?? throw new SyncAuthException("GitHub didn't send a token.");
        var expires = (int?)json["expires_in"];
        return new GitHubToken(access, (string?)json["refresh_token"], expires is { } s ? time.GetUtcNow().AddSeconds(s) : null);
    }

    private static void Fail(JsonObject json)
    {
        if ((string?)json["error"] is { } error)
        {
            throw error == "device_flow_disabled"
                ? new SyncException("Sign in with GitHub is turned off for this app on GitHub. Use a token instead.")
                : new SyncAuthException("GitHub refused the sign-in: " + ((string?)json["error_description"] ?? error));
        }
    }

    private static async Task<JsonObject> PostFormAsync(HttpClient http, string url, Dictionary<string, string> form, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(form) };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.UserAgent.ParseAdd("Todomark");
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return JsonNode.Parse(text)?.AsObject() ?? throw new SyncException("GitHub sent an empty answer.");
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException)
        {
            throw new SyncException($"GitHub sent an unexpected answer ({((int)response.StatusCode).ToString(CultureInfo.InvariantCulture)}).");
        }
    }

    private static async Task<(HttpStatusCode Status, JsonObject? Json)> SendAsync(HttpClient http, GitHubToken token, HttpMethod method, string url, JsonObject? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Access);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.UserAgent.ParseAdd("Todomark");
        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.Unauthorized)
        {
            throw new SyncAuthException("GitHub refused the sign-in. Sign in again.");
        }

        var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        JsonObject? json = null;
        try
        {
            json = text.Length > 0 ? JsonNode.Parse(text) as JsonObject : null;
        }
        catch (System.Text.Json.JsonException)
        {
        }

        return (response.StatusCode, json);
    }
}
