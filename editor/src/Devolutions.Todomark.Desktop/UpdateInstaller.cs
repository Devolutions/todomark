namespace Devolutions.Todomark.Desktop;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Devolutions.Todomark.Desktop.Resources;

// A downloaded and checked package, ready to install: the .msi itself, or the folder a .zip was unpacked into.
public sealed record UpdatePackage(string Kind, string Path);

// Why an update could not be installed from the app, in words the notice can show.
public sealed class UpdateException(string message) : Exception(message);

// "Update and restart" for the two Windows installs that do not update themselves: the per-user MSI and the portable
// ZIP. A package is installed only when it matches the release's SHA256SUMS.txt and carries the publisher's signature.
public static class UpdateInstaller
{
    public const string Publisher = "Devolutions Inc";

    private const long MaxPackageBytes = 400L * 1024 * 1024;

    private static readonly HttpClient Http = CreateClient();

    // What Swap renames a replaced file to. Not ".old": a portable folder can hold the user's own "tasks.todomark.old".
    private const string ReplacedSuffix = ".todomark-replaced";

    private static string WorkRoot => Path.Combine(Path.GetTempPath(), "Todomark-update");

    // One folder per running copy: a copy started beside the main one must not clear the package the main one holds.
    private static string WorkFolder => Path.Combine(WorkRoot, Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));

    // The kind of install must match the file: an ARM64 ZIP install is offered the MSI when a release has no ZIP for
    // it, and that one is for the browser.
    public static bool Supports(string kind, string? url) =>
        OperatingSystem.IsWindows() && kind is "msi" or "zip"
        && TodoUpdates.ReleaseFileName(url) is { } name && name.EndsWith("." + kind, StringComparison.OrdinalIgnoreCase)
        && (kind == "msi" || CanWrite(AppContext.BaseDirectory));

    public static async Task<UpdatePackage> DownloadAsync(string kind, string url, IProgress<double> progress, CancellationToken cancel)
    {
        if (!Supports(kind, url) || TodoUpdates.ReleaseFileName(url) is not { } name || TodoUpdates.ChecksumsUrl(url) is not { } sumsUrl)
        {
            throw new UpdateException(DialogStrings.Update_Error_CannotUpdateItself);
        }

        try
        {
            string folder = WorkFolder;
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }

            Directory.CreateDirectory(folder);
            string sums = await Http.GetStringAsync(sumsUrl, cancel).ConfigureAwait(false);
            if (TodoUpdates.FindChecksum(sums, name) is not { } expected)
            {
                throw new UpdateException(string.Format(CultureInfo.CurrentCulture, DialogStrings.Update_Error_NoChecksum, name));
            }

            string file = Path.Combine(folder, name);
            string actual = await DownloadFileAsync(url, file, progress, cancel).ConfigureAwait(false);
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(file);
                throw new UpdateException(DialogStrings.Update_Error_ChecksumMismatch);
            }

            if (kind == "msi")
            {
                RequireSigned(file);
                return new UpdatePackage(kind, file);
            }

            string unpacked = Path.Combine(folder, "files");
            ZipFile.ExtractToDirectory(file, unpacked);
            File.Delete(file);
            string exe = Path.Combine(unpacked, "Todomark.exe");
            if (!File.Exists(exe))
            {
                throw new UpdateException(DialogStrings.Update_Error_NoExe);
            }

            RequireSigned(exe);
            string console = Path.Combine(unpacked, "Todomark.com");
            if (File.Exists(console))
            {
                RequireSigned(console);
            }

            return new UpdatePackage(kind, unpacked);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or InvalidDataException
            or System.Security.Authentication.AuthenticationException || (ex is OperationCanceledException && !cancel.IsCancellationRequested))
        {
            throw new UpdateException(string.Format(CultureInfo.CurrentCulture, DialogStrings.Update_Error_DownloadFailed, ex.Message));
        }
    }

    // The per-user MSI needs no administrator. It runs once this process has ended, since it replaces the running
    // files, and the new copy starts after it. Call it last, right before the app shuts down.
    public static void StartMsi(UpdatePackage package)
    {
        string script = Path.Combine(Path.GetDirectoryName(package.Path)!, "install.cmd");
        File.WriteAllText(script, MsiScript(Environment.ProcessId, Path.GetFileName(package.Path)));
        ProcessStartInfo start = new(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(package.Path)!,
        };
        // /s with doubled quotes: cmd otherwise drops the quotes of a path that holds ( ) or &, as in "C:\Users\Sam (Work)",
        // and then stops at its first space.
        start.Arguments = "/d /s /c \"\"" + script + "\"\"";
        try
        {
            Process.Start(start)?.Dispose();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException)
        {
            throw new UpdateException(string.Format(CultureInfo.CurrentCulture, DialogStrings.Update_Error_InstallerNotStarted, ex.Message));
        }
    }

    // Waits up to a minute for the app to end, installs with only a progress bar, then starts the installed copy:
    // the new one, or the one that was there when the install failed. The file name is a release file's, so it needs
    // no escaping; %~dp0 is the script's own folder.
    public static string MsiScript(int processId, string msiName) => string.Join("\r\n",
        "@echo off",
        "set tries=0",
        ":wait",
        "tasklist /fi \"PID eq " + processId + "\" /fo csv /nh 2>nul | find \"\"\"" + processId + "\"\"\" >nul || goto install",
        "set /a tries+=1",
        "if %tries% geq 60 goto install",
        "ping -n 2 127.0.0.1 >nul",
        "goto wait",
        ":install",
        "msiexec.exe /i \"%~dp0" + msiName + "\" /passive /norestart LAUNCH=0",
        "start \"\" \"%LOCALAPPDATA%\\Devolutions\\Todomark\\Todomark.exe\"",
        string.Empty);

    // Windows lets a running program's files be renamed, not overwritten: each current file steps aside under another name and
    // the new one takes its name. A failure puts everything back. The next start removes the files that stepped aside.
    public static void ApplyZip(UpdatePackage package) => Swap(package.Path, AppContext.BaseDirectory);

    public static void Swap(string from, string to)
    {
        List<(string Target, string Old)> moved = [];
        List<string> placed = [];
        try
        {
            foreach (string source in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(to, Path.GetRelativePath(from, source));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (File.Exists(target))
                {
                    string old = target + ReplacedSuffix;
                    File.Delete(old);
                    File.Move(target, old);
                    moved.Add((target, old));
                }

                File.Copy(source, target);
                placed.Add(target);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            foreach (string file in placed)
            {
                TryDelete(file);
            }

            foreach ((string target, string old) in moved)
            {
                try
                {
                    File.Move(old, target, true);
                }
                catch (Exception inner) when (inner is IOException or UnauthorizedAccessException)
                {
                    Program.Log(inner);
                }
            }

            throw new UpdateException(string.Format(CultureInfo.CurrentCulture, DialogStrings.Update_Error_ReplaceFailed, to, ex.Message));
        }
    }

    // After a start: what the last update left behind. Only a file whose replacement is there is removed.
    public static void CleanUp()
    {
        try
        {
            if (Directory.Exists(WorkRoot))
            {
                // Loose files are from a version that kept everything in the root.
                foreach (string file in Directory.GetFiles(WorkRoot))
                {
                    TryDelete(file);
                }

                foreach (string folder in Directory.GetDirectories(WorkRoot))
                {
                    if (!IsRunningCopy(Path.GetFileName(folder)))
                    {
                        Directory.Delete(folder, true);
                    }
                }
            }

            if (UpdateChecker.InstallKind == "zip")
            {
                foreach (string old in Directory.GetFiles(AppContext.BaseDirectory, "*" + ReplacedSuffix, SearchOption.AllDirectories))
                {
                    if (File.Exists(old[..^ReplacedSuffix.Length]))
                    {
                        TryDelete(old);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine("Update cleanup failed: " + ex.Message);
        }
    }

    // A work folder is named after the process that made it. A number reused by another program only delays the clean-up.
    private static bool IsRunningCopy(string folderName)
    {
        if (!int.TryParse(folderName, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int id))
        {
            return false;
        }

        try
        {
            using Process process = Process.GetProcessById(id);
            return !process.HasExited;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }

    private static void RequireSigned(string file)
    {
        if (!Authenticode.IsSignedBy(file, Publisher))
        {
            TryDelete(file);
            throw new UpdateException(string.Format(CultureInfo.CurrentCulture, DialogStrings.Update_Error_NotSigned, Path.GetFileName(file), Publisher));
        }
    }

    // Returns the SHA-256 of what was written, lower case.
    private static async Task<string> DownloadFileAsync(string url, string file, IProgress<double> progress, CancellationToken cancel)
    {
        using HttpResponseMessage response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        long? total = response.Content.Headers.ContentLength;
        if (total > MaxPackageBytes)
        {
            throw new UpdateException(DialogStrings.Update_Error_TooLarge);
        }

        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using Stream input = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
        await using FileStream output = new(file, FileMode.Create, FileAccess.Write, FileShare.None);
        byte[] buffer = new byte[81920];
        long done = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, cancel).ConfigureAwait(false)) > 0)
        {
            done += read;
            if (done > MaxPackageBytes)
            {
                throw new UpdateException(DialogStrings.Update_Error_TooLarge);
            }

            hash.AppendData(buffer, 0, read);
            await output.WriteAsync(buffer.AsMemory(0, read), cancel).ConfigureAwait(false);
            if (total > 0)
            {
                progress.Report((double)done / total.Value);
            }
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static bool CanWrite(string folder)
    {
        try
        {
            string probe = Path.Combine(folder, ".todomark-update-" + Environment.ProcessId);
            using (File.Create(probe, 1, FileOptions.DeleteOnClose))
            {
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine("Could not delete " + file + ": " + ex.Message);
        }
    }

    private static HttpClient CreateClient()
    {
        // No overall timeout: a package takes as long as the connection needs. A stalled one is the user's to cancel
        // by closing the notice.
        HttpClient client = new() { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Todomark", "1.0"));
        return client;
    }
}
