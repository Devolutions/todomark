namespace Devolutions.Todomark.Desktop;

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Devolutions.Todomark.Sync;

// Sync tokens, kept apart from settings.json (which users copy and share). On Windows they are encrypted for this
// Windows account with DPAPI, so the file is useless anywhere else; on the Mac and Linux the file is readable by this
// user only. The system keychains (macOS Keychain, Secret Service) can take over later behind the same interface.
internal sealed class DesktopSecrets : ISecretStore
{
    private readonly string path;
    private readonly object gate = new();

    public DesktopSecrets(string folder) => path = Path.Combine(folder, "secrets.bin");

    // An unreadable file throws rather than reading as empty: "no passphrase" would sync encrypted sheets as removed.
    public string? Get(string key)
    {
        lock (gate)
        {
            var all = Read() ?? throw new SyncAuthException("This computer can't read its saved sync token and passphrase. Enter them again in Settings > Sync.");
            return all.TryGetValue(key, out var value) ? value : null;
        }
    }

    // The secret, or null when it isn't saved or the file can't be read.
    public string? TryGet(string key)
    {
        lock (gate)
        {
            return Read() is { } all && all.TryGetValue(key, out var value) ? value : null;
        }
    }

    // For the settings page: whether a secret is saved, false when the file can't be read.
    public bool Has(string key)
    {
        lock (gate)
        {
            return Read()?.ContainsKey(key) == true;
        }
    }

    public void Set(string key, string? value)
    {
        lock (gate)
        {
            SetLocked(key, value);
        }
    }

    private void SetLocked(string key, string? value)
    {
        var all = Read();
        if (all is null)
        {
            // Never written over: kept aside, in case it becomes readable again (a restored profile), then started afresh.
            File.Move(path, path + "." + DateTime.UtcNow.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".unreadable", overwrite: true);
            all = [];
        }

        if (value is null)
        {
            all.Remove(key);
        }
        else
        {
            all[key] = value;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var plain = JsonSerializer.SerializeToUtf8Bytes(all, DesktopSecretsContext.Default.DictionaryStringString);
        var bytes = OperatingSystem.IsWindows() ? Protect(plain, encrypt: true) : plain;
        // Through a temporary file, so a crash mid-write never leaves half a file.
        var temp = path + ".tmp";
        // Owner-only from its creation on macOS and Linux: never readable by another account, even for a moment.
        File.Delete(temp);
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using (var stream = new FileStream(temp, options))
        {
            stream.Write(bytes);
        }

        File.Move(temp, path, overwrite: true);
    }

    // Null when the file exists but can't be read (another account's, damaged, locked).
    private Dictionary<string, string>? Read()
    {
        try
        {
            if (!File.Exists(path))
            {
                return [];
            }

            var bytes = File.ReadAllBytes(path);
            var plain = OperatingSystem.IsWindows() ? Protect(bytes, encrypt: false) : bytes;
            return JsonSerializer.Deserialize(plain, DesktopSecretsContext.Default.DictionaryStringString) ?? [];
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }
    }

    // DPAPI through crypt32, which every Windows has: no package to add.
    private static byte[] Protect(byte[] data, bool encrypt)
    {
        var input = new DataBlob { Size = data.Length, Data = Marshal.AllocHGlobal(Math.Max(data.Length, 1)) };
        try
        {
            Marshal.Copy(data, 0, input.Data, data.Length);
            var entropy = Encoding.UTF8.GetBytes("Devolutions.Todomark.Sync");
            var extra = new DataBlob { Size = entropy.Length, Data = Marshal.AllocHGlobal(entropy.Length) };
            try
            {
                Marshal.Copy(entropy, 0, extra.Data, entropy.Length);
                var ok = encrypt
                    ? CryptProtectData(ref input, null, ref extra, IntPtr.Zero, IntPtr.Zero, UiForbidden, out var output)
                    : CryptUnprotectData(ref input, IntPtr.Zero, ref extra, IntPtr.Zero, IntPtr.Zero, UiForbidden, out output);
                if (!ok)
                {
                    throw new InvalidOperationException("Windows could not " + (encrypt ? "protect" : "read") + " the sync token.");
                }

                try
                {
                    var result = new byte[output.Size];
                    Marshal.Copy(output.Data, result, 0, output.Size);
                    return result;
                }
                finally
                {
                    LocalFree(output.Data);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(extra.Data);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(input.Data);
        }
    }

    private const int UiForbidden = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref DataBlob input, string? description, ref DataBlob entropy, IntPtr reserved, IntPtr prompt, int flags, out DataBlob output);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptUnprotectData(ref DataBlob input, IntPtr description, ref DataBlob entropy, IntPtr reserved, IntPtr prompt, int flags, out DataBlob output);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}

[System.Text.Json.Serialization.JsonSerializable(typeof(Dictionary<string, string>))]
internal sealed partial class DesktopSecretsContext : System.Text.Json.Serialization.JsonSerializerContext
{
}
