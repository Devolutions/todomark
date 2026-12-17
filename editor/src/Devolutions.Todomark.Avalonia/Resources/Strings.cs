namespace Devolutions.Todomark.Views.Resources;

using System.Globalization;
using System.Resources;

// The words of the app, in English (Strings.resx) and in each translation beside it (Strings.fr.resx...), which the
// build makes into satellite assemblies and a Native AOT publish compiles into the executable. A key
// missing from a translation falls back to English. Plain static properties: XAML reads them with {x:Static}, and
// trimming keeps them.
public static class Strings
{
    private static readonly ResourceManager Manager = new("Devolutions.Todomark.Views.Resources.Strings", typeof(Strings).Assembly);

    public static string Nav_List => Get(nameof(Nav_List));

    public static string Nav_Board => Get(nameof(Nav_Board));

    public static string Nav_Today => Get(nameof(Nav_Today));

    public static string Nav_Planned => Get(nameof(Nav_Planned));

    public static string Nav_Important => Get(nameof(Nav_Important));

    public static string Sections_Header => Get(nameof(Sections_Header));

    public static string Sections_Tip => Get(nameof(Sections_Tip));

    // The key itself when even English lacks it, so a missing string shows up instead of an empty label.
    private static string Get(string key) => Manager.GetString(key, CultureInfo.CurrentUICulture) ?? key;
}
