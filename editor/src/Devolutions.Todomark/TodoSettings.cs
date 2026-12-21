namespace Devolutions.Todomark;

using System;
using System.Collections.Generic;
using System.Linq;

public sealed record TodoSettingInfo(string Name, string Default, string Meaning);

// Editor settings stored in the header as "set name = value". The file decides the values; each editor decides which
// settings it honours (SupportedBy), so one sheet can behave the same in every editor that knows a setting.
public static class TodoSettings
{
    public const string Inbox = "inbox";

    public const string TypedDates = "typed-dates";

    public const string Enter = "enter";

    public const string Indent = "indent";

    public const string HideDone = "hide-done";

    public const string DoneNote = "done-note";

    public const string DoneMark = "done-mark";

    public const string ArchiveAfter = "archive-after";

    public const string Done = "done";

    public const string DoneSection = "done-section";

    public const string Archive = "archive";

    public const string Lanes = "lanes";

    public const string WeekStart = "weekstart";

    public const string CleanDay = "clean-day";

    public const string Images = "images";

    public const string SyncEncrypt = "sync-encrypt";

    public static IReadOnlyList<TodoSettingInfo> Known { get; } =
    [
        new(Inbox, "Inbox", "Where quick add and agents append new tasks"),
        new(TypedDates, "on", "Turn \"friday\" into a due date when you leave the line"),
        new(Enter, "new-task", "Enter on a task adds a task below (new-task) or a line break (newline)"),
        new(Indent, "4", "One subtask level: 4, 2 or tab"),
        new(HideDone, "off", "Hide closed tasks in lists"),
        new(DoneNote, "off", "Add a dated note when a task is closed"),
        new(DoneMark, "default", "Stamp @done on a closed task: default (what the app chooses), date, datetime or off"),
        new(ArchiveAfter, "off", "Move closed tasks to the archive after a while (7d)"),
        new(Done, "in-place", "Where closed tasks go: in-place, or bottom (a Done section, stamped @done and @from)"),
        new(DoneSection, "Done", "The section closed tasks move to when done is bottom"),
        new(Archive, string.Empty, "Where closed tasks are archived (default: the sheet's name with .archive before the extension)"),
        new(Lanes, "state", "Suggested board lanes: state, section, category or tag:<name>"),
        new(WeekStart, "monday", "First day of the week: monday or sunday"),
        new(CleanDay, "off", "Remove @day tags older than today when the sheet opens"),
        new(Images, string.Empty, "Where pasted images are saved: . for the sheet's folder, or a folder (default: the sheet's name with .assets)"),
        new(SyncEncrypt, "default", "When synced, encrypt this sheet, its images and the files it links to: on, off, or default (the library's choice)"),
    ];

    // "set name = value" lines, plus the older bare lanes, archive and weekstart lines under those names.
    public static Dictionary<string, string> Read(TodoHeader header) => new(header.Settings, StringComparer.OrdinalIgnoreCase);

    // What the app chooses for a setting the sheet leaves out (or sets to "default"): the host fills it from the user's own
    // settings, so every sheet follows it until it says otherwise.
    public static IReadOnlyDictionary<string, string> AppDefaults
    {
        get => appDefaults;
        set => appDefaults = value ?? new Dictionary<string, string>();
    }

    private static IReadOnlyDictionary<string, string> appDefaults = new Dictionary<string, string>();

    public static string Get(TodoDocument doc, string name)
    {
        if (Read(doc.Header).TryGetValue(name, out string? value) && value.Length > 0 && !value.Equals("default", StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }

        return AppDefaults.TryGetValue(name, out string? app) && app.Length > 0
            ? app
            : Known.FirstOrDefault(k => k.Name == name)?.Default ?? string.Empty;
    }

    // How a closed task is stamped: date, datetime or off. Off unless the sheet or the app asks.
    public static string MarkFor(TodoDocument doc) => Get(doc, DoneMark).ToLowerInvariant() switch { "date" => "date", "datetime" => "datetime", _ => "off" };

    public static bool IsOn(TodoDocument doc, string name) => IsOnValue(Get(doc, name));

    public static bool IsOnValue(string value) => value.Trim().Equals("on", StringComparison.OrdinalIgnoreCase);

    public static string IndentUnit(TodoDocument doc) => Get(doc, Indent) switch
    {
        "2" => "  ",
        "tab" => "\t",
        _ => "    ",
    };
}
