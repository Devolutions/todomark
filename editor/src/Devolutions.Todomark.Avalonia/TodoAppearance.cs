namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
using Devolutions.Todomark.Views.Resources;
using global::Avalonia.Media;

// Personal display preferences shared by every open sheet: the editor's text size and the badge colours. They belong to
// the tool, never to the file (presentation is never stored), so the host loads and saves them with its own settings.
public static class TodoAppearance
{
    public const double DefaultFontSize = 14;

    public const double MinFontSize = 9;

    public const double MaxFontSize = 32;

    // The badge kinds a person can recolour, with the name the menu shows.
    public static readonly (string Key, string Name)[] Kinds =
    [
        ("Tag", SettingsStrings.Badge_Tag),
        ("Category", SettingsStrings.Badge_Category),
        ("Person", SettingsStrings.Badge_Person),
        ("Priority", SettingsStrings.Badge_Priority),
        ("Due", SettingsStrings.Badge_Due),
        ("Link", SettingsStrings.Badge_Link),
        ("Badge", SettingsStrings.Badge_Group),
        ("Other", SettingsStrings.Badge_Other),
    ];

    public const string DefaultFont = "Cascadia Mono,Consolas,Menlo,monospace";

    // Monospace first: the file is plain text and columns line up. Proportional fonts read more like a note.
    // The first entry is the same everywhere, so a sheet set to the default reads the same on every system; the rest
    // are fonts the system has, or common ones people install.
    public static readonly (string Name, string Family)[] Fonts = OperatingSystem.IsWindows()
        ?
        [
            (SettingsStrings.Font_CascadiaDefault, DefaultFont),
            ("Consolas", "Consolas,Menlo,monospace"),
            ("JetBrains Mono", "JetBrains Mono,Cascadia Mono,Consolas,monospace"),
            ("Fira Code", "Fira Code,Cascadia Mono,Consolas,monospace"),
            ("Courier New", "Courier New,monospace"),
            ("Segoe UI", "Segoe UI,Inter,Helvetica,Arial,sans-serif"),
            ("Inter", "Inter,Segoe UI,Helvetica,sans-serif"),
            ("Georgia", "Georgia,Times New Roman,serif"),
        ]
        : OperatingSystem.IsMacOS()
        ?
        [
            (SettingsStrings.Font_Default, DefaultFont),
            ("SF Mono", "SF Mono,Menlo,monospace"),
            ("Monaco", "Monaco,Menlo,monospace"),
            ("JetBrains Mono", "JetBrains Mono,Menlo,monospace"),
            ("Fira Code", "Fira Code,Menlo,monospace"),
            ("Courier New", "Courier New,monospace"),
            ("Helvetica Neue", "Helvetica Neue,Inter,sans-serif"),
            ("Inter", "Inter,Helvetica Neue,sans-serif"),
            ("Georgia", "Georgia,Times New Roman,serif"),
        ]
        :
        [
            (SettingsStrings.Font_Default, DefaultFont),
            ("DejaVu Sans Mono", "DejaVu Sans Mono,monospace"),
            ("Liberation Mono", "Liberation Mono,monospace"),
            ("Noto Sans Mono", "Noto Sans Mono,monospace"),
            ("Ubuntu Mono", "Ubuntu Mono,monospace"),
            ("JetBrains Mono", "JetBrains Mono,monospace"),
            ("Fira Code", "Fira Code,monospace"),
            ("Inter", "Inter,sans-serif"),
            ("DejaVu Serif", "DejaVu Serif,serif"),
        ];

    public static string Font { get; private set; } = DefaultFont;

    public const double DefaultTaskPanelWidth = 340;

    public const double MinTaskPanelWidth = 260;

    public const double MaxTaskPanelWidth = 640;

    // The task panel beside the list and the board: off until asked for, then kept with its width for every sheet.
    public static bool TaskPanel { get; private set; }

    public static double TaskPanelWidth { get; private set; } = DefaultTaskPanelWidth;

    // Views a user can do without: the board, and the sections list beside the sheet. Both shown until turned off.
    public static bool HideBoard { get; private set; }

    public static bool HideSections { get; private set; }

    // What Delete does to a card on the board: drop it (the default, the line stays and can be reopened) or delete it.
    public const string DeleteKeyDrop = "drop";

    public const string DeleteKeyDelete = "delete";

    public static string DeleteKey { get; set; } = DeleteKeyDrop;

    // The panel on the left as a narrow rail of icons: views only, no names, counts or sections.
    public static bool CompactNav { get; private set; }

    public static event EventHandler? ViewsChanged;

    public static void SetCompactNav(bool compact)
    {
        if (compact != CompactNav)
        {
            CompactNav = compact;
            ViewsChanged?.Invoke(null, EventArgs.Empty);
        }
    }

    public static void LoadHiddenViews(bool board, bool sections)
    {
        if (board != HideBoard || sections != HideSections)
        {
            HideBoard = board;
            HideSections = sections;
            ViewsChanged?.Invoke(null, EventArgs.Empty);
        }
    }

    public static event EventHandler? TaskPanelChanged;

    public static void LoadTaskPanel(bool open, double width)
    {
        TaskPanel = open;
        TaskPanelWidth = width > 0 ? Math.Clamp(width, MinTaskPanelWidth, MaxTaskPanelWidth) : DefaultTaskPanelWidth;
        TaskPanelChanged?.Invoke(null, EventArgs.Empty);
    }

    public static void SetTaskPanel(bool open)
    {
        if (open != TaskPanel)
        {
            TaskPanel = open;
            TaskPanelChanged?.Invoke(null, EventArgs.Empty);
        }
    }

    public static void SetTaskPanelWidth(double width)
    {
        width = Math.Round(Math.Clamp(width, MinTaskPanelWidth, MaxTaskPanelWidth));
        TaskPanelWidth = width;
        TaskPanelChanged?.Invoke(null, EventArgs.Empty);
    }

    // Off: one line per line of the file, with a horizontal scrollbar, which keeps columns and long lists aligned.
    public static bool WordWrap { get; private set; }

    public static void SetWordWrap(bool wrap)
    {
        if (wrap != WordWrap)
        {
            WordWrap = wrap;
            Changed?.Invoke(null, EventArgs.Empty);
        }
    }

    public static void SetFont(string? family)
    {
        Font = string.IsNullOrWhiteSpace(family) ? DefaultFont : family;
        Changed?.Invoke(null, EventArgs.Empty);
    }

    public static readonly (string Name, string Hex)[] Swatches =
    [
        (SettingsStrings.Colour_Blue, "#2563EB"),
        (SettingsStrings.Colour_Teal, "#0D9488"),
        (SettingsStrings.Colour_Green, "#16A34A"),
        (SettingsStrings.Colour_Amber, "#D97706"),
        (SettingsStrings.Colour_Orange, "#EA580C"),
        (SettingsStrings.Colour_Red, "#DC2626"),
        (SettingsStrings.Colour_Pink, "#DB2777"),
        (SettingsStrings.Colour_Purple, "#7C3AED"),
        (SettingsStrings.Colour_Slate, "#475569"),
    ];

    private static readonly Dictionary<string, string> Colors = new(StringComparer.OrdinalIgnoreCase);

    public static double FontSize { get; private set; } = DefaultFontSize;

    public static event EventHandler? Changed;

    public static IReadOnlyDictionary<string, string> CustomColors => Colors;

    public static void Load(double fontSize, IReadOnlyDictionary<string, string>? colors, string? font = null, bool? wordWrap = null)
    {
        Font = string.IsNullOrWhiteSpace(font) ? Font : font;
        WordWrap = wordWrap ?? WordWrap;
        FontSize = Math.Clamp(fontSize <= 0 ? DefaultFontSize : fontSize, MinFontSize, MaxFontSize);
        Colors.Clear();
        foreach ((string key, string hex) in colors ?? new Dictionary<string, string>())
        {
            if (Color.TryParse(hex, out _))
            {
                Colors[key] = hex;
            }
        }

        Changed?.Invoke(null, EventArgs.Empty);
    }

    public static void Zoom(double steps) => SetFontSize(FontSize + steps);

    public static void SetFontSize(double size)
    {
        double clamped = Math.Clamp(Math.Round(size), MinFontSize, MaxFontSize);
        if (clamped != FontSize)
        {
            FontSize = clamped;
            Changed?.Invoke(null, EventArgs.Empty);
        }
    }

    // A null hex goes back to the theme's colour.
    public static void SetColor(string kind, string? hex)
    {
        if (hex == null)
        {
            Colors.Remove(kind);
        }
        else
        {
            Colors[kind] = hex;
        }

        Changed?.Invoke(null, EventArgs.Empty);
    }

    // The status bar's parts a person can hide, by key, with the name its right-click menu shows. The last action stays.
    public static readonly (string Key, string Name)[] StatusParts =
    [
        ("save", SettingsStrings.StatusPart_Save),
        ("open", SettingsStrings.StatusPart_Open),
        ("doing", SettingsStrings.StatusPart_Doing),
        ("overdue", SettingsStrings.StatusPart_Overdue),
        ("today", SettingsStrings.StatusPart_Today),
        ("selection", SettingsStrings.StatusPart_Selection),
        ("place", SettingsStrings.StatusPart_Place),
        ("wrap", SettingsStrings.StatusPart_Wrap),
        ("shortcuts", SettingsStrings.StatusPart_Shortcuts),
    ];

    private static readonly HashSet<string> HiddenParts = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyCollection<string> HiddenStatusParts => HiddenParts;

    public static bool IsStatusPartShown(string key) => !HiddenParts.Contains(key);

    public static void SetStatusPartShown(string key, bool shown)
    {
        if (shown ? HiddenParts.Remove(key) : HiddenParts.Add(key))
        {
            Changed?.Invoke(null, EventArgs.Empty);
        }
    }

    // One change, so the host saves its settings once.
    public static void ShowAllStatusParts()
    {
        int before = HiddenParts.Count;
        foreach ((string key, string _) in StatusParts)
        {
            HiddenParts.Remove(key);
        }

        if (HiddenParts.Count != before)
        {
            Changed?.Invoke(null, EventArgs.Empty);
        }
    }

    // Read once at start; unknown keys from a newer version are kept, so going back and forth loses nothing.
    public static void LoadHiddenStatusParts(IEnumerable<string>? keys)
    {
        HiddenParts.Clear();
        foreach (string key in keys ?? [])
        {
            HiddenParts.Add(key);
        }
    }

    public static Color? ColorFor(string kind) => Colors.TryGetValue(kind, out string? hex) && Color.TryParse(hex, out Color color) ? color : null;
}
