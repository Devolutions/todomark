namespace Devolutions.Todomark.Desktop;

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

public sealed class DesktopSettings
{
    // Kept so a settings file from the single-sheet version still reopens its sheet.
    public string? FilePath { get; set; }

    public List<string> OpenFiles { get; set; } = [];

    public string? ActiveFile { get; set; }

    // The open tabs in order: a full path, or "unsaved:" and the backup name of a sheet without a file.
    public List<string> Tabs { get; set; } = [];

    public List<string> RecentFiles { get; set; } = [];

    // System, Light or Dark.
    public string Theme { get; set; } = "System";

    // The language of the app: empty for the system's, or "en", "fr", "de". Applied at the next start.
    public string Language { get; set; } = string.Empty;


    public string Me { get; set; } = "me";

    // Values from a newer build that this one does not know: read and written back as they were, so going back a
    // version and forward again loses no setting.
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Unknown { get; set; }

    public Dictionary<string, string> SheetDefaults { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public bool HideBoard { get; set; }

    // Draws without the graphics card, for a window that shows black or blurry; read at start, before any window.
    public bool SoftwareRendering { get; set; }

    public bool HideSections { get; set; }

    // The panel on the left shown as a narrow rail of icons.
    public bool CompactNav { get; set; }

    // What Delete does to a board card: "drop" (keeps the line) or "delete".
    public string DeleteKey { get; set; } = "drop";

    // Off on Linux until asked for: GNOME shows no tray icon, and a hidden window would have nothing to bring it back.
    public bool CloseToTray { get; set; } = !OperatingSystem.IsLinux();

    // Windows only: a minimized window goes to the tray instead of keeping a taskbar button beside the tray icon.
    public bool MinimizeToTray { get; set; } = true;

    // The system-wide shortcut that opens quick add, as TodoHotKey reads it; empty turns it off. Windows only.
    public string QuickAddHotKey { get; set; } = TodoHotKey.Default;

    // Sheets with a file save a moment after each change; off, only Save (Ctrl+S) writes them.
    public bool Autosave { get; set; } = true;

    // A notification when a task's @remind time comes; off, reminders pass silently.
    public bool Reminders { get; set; } = true;

    // The editor's text size (Ctrl+wheel) and badge colours by kind: personal display, never written to a sheet.
    public double FontSize { get; set; } = 14;

    // Off: long lines scroll sideways instead of wrapping (View > Word wrap, Alt+Z). Off for new installs; settings saved
    // before keep their value, since every field is written out.
    public bool WordWrap { get; set; }

    // The task panel beside the list and the board, and its width.
    public bool TaskPanel { get; set; }

    public double TaskPanelWidth { get; set; } = 340;

    public Dictionary<string, string> BadgeColors { get; set; } = [];

    // Status bar parts hidden from its right-click menu, by key (TodoAppearance.StatusParts); all shown by default.
    public List<string> HiddenStatusParts { get; set; } = [];

    public string? EditorFont { get; set; }

    // Update check: on by default, at most once a day; the last answer is kept so an unchanged one (HTTP 304) needs no
    // body, and a skipped version stays quiet until a newer one comes out.
    public bool CheckForUpdates { get; set; } = true;

    public DateTime? LastUpdateCheck { get; set; }

    public string? UpdateETag { get; set; }

    public string? LatestVersion { get; set; }

    // When LatestVersion was first seen: an MSIX that still runs an older one days later did not update itself.
    public DateTime? LatestSeen { get; set; }

    public string? LatestPage { get; set; }

    public string? LatestDownload { get; set; }

    public string? SkippedVersion { get; set; }

    // Optional sync of the library folder: empty for off, or a provider id ("github", "folder"), its options (never the
    // token, which DesktopSecrets keeps), the folder that is synced, and the name this computer signs its changes with.
    public string SyncProvider { get; set; } = string.Empty;

    public Dictionary<string, string> SyncOptions { get; set; } = new(StringComparer.Ordinal);

    public string? SyncLibrary { get; set; }

    public string? SyncDevice { get; set; }

    // While sync is on, a new sheet is saved into the sync folder (named from its first heading) once you leave it, so it
    // syncs too; off keeps new sheets as unsaved backups on this computer.
    public bool SyncNewSheets { get; set; } = true;

    // Where the window was, in screen pixels for the position and DIPs for the size, so a restart puts it back.
    public WindowPlacement? Window { get; set; }

    // What each sheet showed (view, source mode, side panel), by full path.
    public Dictionary<string, SheetState> Sheets { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    private static string SettingsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Devolutions", "Todomark", "settings.json");

    public static DesktopSettings Load()
    {
        try
        {
            return File.Exists(SettingsPath)
                ? JsonSerializer.Deserialize(File.ReadAllText(SettingsPath), DesktopSettingsContext.Default.DesktopSettings) ?? new DesktopSettings()
                : new DesktopSettings();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // A file this build can't read (a value a newer build changed the shape of) would be overwritten by the next
            // save: keep it beside, as settings.json.unreadable, so nothing is lost for good.
            if (ex is JsonException)
            {
                try
                {
                    File.Copy(SettingsPath, SettingsPath + ".unreadable", overwrite: true);
                }
                catch (Exception copy) when (copy is IOException or UnauthorizedAccessException)
                {
                }
            }

            return new DesktopSettings();
        }
    }

    // A sheet renamed or moved: Recent files and its view settings follow it.
    public void ReplacePath(string oldPath, string newPath)
    {
        int index = this.RecentFiles.FindIndex(p => string.Equals(p, oldPath, StringComparison.OrdinalIgnoreCase));
        this.RecentFiles.RemoveAll(p => string.Equals(p, oldPath, StringComparison.OrdinalIgnoreCase) || string.Equals(p, newPath, StringComparison.OrdinalIgnoreCase));
        this.RecentFiles.Insert(index >= 0 ? Math.Min(index, this.RecentFiles.Count) : 0, newPath);
        if (this.Sheets.Remove(oldPath, out SheetState? state))
        {
            this.Sheets[newPath] = state;
        }
    }

    public void AddRecent(string path)
    {
        this.RecentFiles.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        this.RecentFiles.Insert(0, path);
        if (this.RecentFiles.Count > 10)
        {
            this.RecentFiles.RemoveRange(10, this.RecentFiles.Count - 10);
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            TodoFileStore.WriteTextSafely(SettingsPath, JsonSerializer.Serialize(this, DesktopSettingsContext.Default.DesktopSettings));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Settings are a convenience: a locked file must not stop the app.
        }
    }
}

public sealed class WindowPlacement
{
    public int X { get; set; }

    public int Y { get; set; }

    public double Width { get; set; }

    public double Height { get; set; }

    public bool Maximized { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Unknown { get; set; }
}

public sealed class SheetState
{
    public string? View { get; set; }

    public bool Raw { get; set; }

    public bool SidePanel { get; set; } = true;

    public bool Pinned { get; set; }

    // "Not for this sheet" on the offer to archive its closed tasks.
    public bool NoArchiveOffer { get; set; }

    // The sections the board leaves out, by name.
    public List<string> HiddenBoardSections { get; set; } = [];

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Unknown { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(DesktopSettings))]
internal sealed partial class DesktopSettingsContext : JsonSerializerContext
{
}
