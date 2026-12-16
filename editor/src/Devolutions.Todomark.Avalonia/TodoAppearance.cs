namespace Devolutions.Todomark.Views;

using System;
using System.Collections.Generic;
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
        ("Tag", "Tags"),
        ("Category", "Categories"),
        ("Person", "People"),
        ("Priority", "Priority"),
        ("Due", "Due dates"),
        ("Link", "Links"),
        ("Badge", "{Group} badges"),
        ("Other", "Estimates and the rest"),
    ];

    public const string DefaultFont = "Cascadia Mono,Consolas,Menlo,monospace";

    // Monospace first: the file is plain text and columns line up. Proportional fonts read more like a note.
    public static readonly (string Name, string Family)[] Fonts =
    [
        ("Cascadia Mono (default)", DefaultFont),
        ("Consolas", "Consolas,Menlo,monospace"),
        ("JetBrains Mono", "JetBrains Mono,Cascadia Mono,Consolas,monospace"),
        ("Fira Code", "Fira Code,Cascadia Mono,Consolas,monospace"),
        ("Courier New", "Courier New,monospace"),
        ("Segoe UI", "Segoe UI,Inter,Helvetica,Arial,sans-serif"),
        ("Inter", "Inter,Segoe UI,Helvetica,sans-serif"),
        ("Georgia", "Georgia,Times New Roman,serif"),
    ];

    public static string Font { get; private set; } = DefaultFont;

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
        ("Blue", "#2563EB"),
        ("Teal", "#0D9488"),
        ("Green", "#16A34A"),
        ("Amber", "#D97706"),
        ("Orange", "#EA580C"),
        ("Red", "#DC2626"),
        ("Pink", "#DB2777"),
        ("Purple", "#7C3AED"),
        ("Slate", "#475569"),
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
        ("save", "Save state"),
        ("open", "Open tasks and progress"),
        ("doing", "Tasks in progress"),
        ("overdue", "Overdue tasks"),
        ("today", "Today's planned time"),
        ("selection", "Selected tasks"),
        ("place", "Section and line"),
        ("wrap", "Word wrap"),
        ("shortcuts", "Keyboard shortcuts"),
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
