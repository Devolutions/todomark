namespace Devolutions.Todomark.Mobile;

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

// What the app keeps for itself, never in a sheet: the look, and which sheet was open. A JSON file in the app's storage.
public sealed class MobileSettings
{
    // The app's private storage (MobilePlatform.DataRoot): nothing else can read it, and the system's backup carries it
    // to a new phone.
    public static string Root { get; set; } = MobilePlatform.DataRoot;

    // The app's own sheets: a folder of the private storage, unless the platform keeps them where the user sees them.
    public static string SheetsFolder => MobilePlatform.SheetsFolder ?? Path.Combine(Root, "sheets");

    private static string SettingsPath => Path.Combine(Root, "settings.json");

    // "System", "Light" or "Dark".
    public string Theme { get; set; } = "System";

    public double FontSize { get; set; }

    public bool WordWrap { get; set; } = true;

    // List 2.0 is the list last used: Home opens sheets in it.
    public bool NotesList { get; set; }

    // The app was left on List 2.0: it starts there again, ready to type.
    public bool NotesOpen { get; set; }

    // Where the caret was left in each sheet's notes, by path in the sheets folder.
    public Dictionary<string, int> NotesPlaces { get; set; } = new(StringComparer.Ordinal);

    public Dictionary<string, string>? BadgeColors { get; set; }

    // The sheet open at the last stop: a file name in SheetsFolder, or a content:// address.
    public string? LastSheet { get; set; }

    public string Me { get; set; } = "me";

    // Sync with a GitHub repository: the provider ("github" or empty when off) and its options. The key is not here
    // (MobileSecrets).
    public string SyncProvider { get; set; } = string.Empty;

    public Dictionary<string, string> SyncOptions { get; set; } = new(StringComparer.Ordinal);

    public string? SyncDevice { get; set; }

    // Home, on this phone only: each sheet's tile size ("Large" or "Compact"), by path in the sheets folder.
    public Dictionary<string, string> TileSizes { get; set; } = new(StringComparer.Ordinal);

    // Where the capture line adds: a sheet (its path in the sheets folder) and a section of it, by name. Null: the last
    // sheet opened, at its inbox.
    public string? AddSheet { get; set; }

    public string? AddSection { get; set; }

    // The first start's sheet as written (SHA-256), so a first sync can leave it out while it is untouched: one empty
    // section, or the sample that earlier versions wrote, hence the name.
    public string? SampleHash { get; set; }

    public static string Hash(string text) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));

    public static MobileSettings Load()
    {
        try
        {
            return File.Exists(SettingsPath)
                ? JsonSerializer.Deserialize(File.ReadAllText(SettingsPath), MobileSettingsContext.Default.MobileSettings) ?? new MobileSettings()
                : new MobileSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new MobileSettings();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Root);
            TodoFileStore.WriteTextSafely(SettingsPath, JsonSerializer.Serialize(this, MobileSettingsContext.Default.MobileSettings));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Settings are a convenience: the sheets themselves are saved on their own.
        }
    }
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(MobileSettings))]
internal sealed partial class MobileSettingsContext : JsonSerializerContext
{
}
