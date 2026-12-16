namespace Devolutions.Todomark.Desktop;

using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

// What one check found: a release (null when GitHub had nothing usable), whether it was unchanged since the last
// check (304: reuse what was saved), and the ETag to send next time. Failed covers offline and refused answers.
public sealed record UpdateCheckResult(TodoRelease? Release, bool NotModified, string? ETag, bool Failed);

// Asks GitHub for the latest Todomark release. Sends nothing about the user: a GET with a generic user agent.
public static class UpdateChecker
{
    private static readonly HttpClient Http = CreateClient();

    // The release asset suffix for this process: win-x64, osx-arm64, linux-x64...
    public static string Rid
    {
        get
        {
            string os = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";
            string arch = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";
            return os + "-" + arch;
        }
    }

    // How this copy was installed, read from where it runs: the MSIX lives under WindowsApps, the per-user MSI under
    // %LOCALAPPDATA%\Devolutions\Todomark (Todomark.wxs), Linux packages under /opt/todomark; anything else is the
    // portable archive.
    public static string InstallKind
    {
        get
        {
            string dir = AppContext.BaseDirectory;
            if (OperatingSystem.IsWindows())
            {
                if (dir.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase))
                {
                    return "msix";
                }

                string msi = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Devolutions", "Todomark") + Path.DirectorySeparatorChar;
                return dir.StartsWith(msi, StringComparison.OrdinalIgnoreCase) ? "msi" : "zip";
            }

            if (OperatingSystem.IsMacOS())
            {
                return "dmg";
            }

            if (dir.StartsWith("/opt/todomark", StringComparison.Ordinal))
            {
                return File.Exists("/usr/bin/dpkg") ? "deb" : File.Exists("/usr/bin/rpm") ? "rpm" : "tar";
            }

            return "tar";
        }
    }

    // The MSIX updates itself from its App Installer feed when it starts, so its notice waits: see StillWaiting.
    public static bool UpdatesItself => InstallKind == "msix";

    // How long an MSIX is given to update itself before the notice offers its package. One installed from the .msix
    // file alone, on Windows before 11 24H2, never does.
    public static readonly TimeSpan SelfUpdateGrace = TimeSpan.FromDays(3);

    public static bool StillWaiting(DateTime? seen, DateTime now) => UpdatesItself && (seen is not { } since || now - since < SelfUpdateGrace);

    public static async Task<UpdateCheckResult> CheckAsync(string? etag)
    {
        try
        {
            using HttpRequestMessage request = new(HttpMethod.Get, TodoUpdates.LatestReleaseApi);
            if (!string.IsNullOrEmpty(etag) && EntityTagHeaderValue.TryParse(etag, out EntityTagHeaderValue? tag))
            {
                request.Headers.IfNoneMatch.Add(tag);
            }

            using HttpResponseMessage response = await Http.SendAsync(request).ConfigureAwait(false);
            string? newTag = response.Headers.ETag?.ToString() ?? etag;
            if (response.StatusCode == HttpStatusCode.NotModified)
            {
                return new UpdateCheckResult(null, true, newTag, false);
            }

            if (!response.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(null, false, etag, true);
            }

            string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            return new UpdateCheckResult(TodoUpdates.Parse(json, Rid, InstallKind), false, newTag, false);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or InvalidOperationException or NotSupportedException
            or System.Security.Authentication.AuthenticationException)
        {
            return new UpdateCheckResult(null, false, etag, true);
        }
    }

    private static HttpClient CreateClient()
    {
        HttpClient client = new() { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Todomark", "1.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }
}
