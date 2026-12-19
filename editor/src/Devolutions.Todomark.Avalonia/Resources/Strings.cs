// Written by editor/scripts/Update-Strings.ps1 from Strings.resx: edit the .resx files and run it again.
namespace Devolutions.Todomark.Views.Resources;

using System.Globalization;
using System.Resources;

public static class Strings
{
    private static readonly ResourceManager Manager = new("Devolutions.Todomark.Views.Resources.Strings", typeof(Strings).Assembly);

    public static string Nav_List => Get("Nav_List");

    public static string Nav_Board => Get("Nav_Board");

    public static string Nav_Today => Get("Nav_Today");

    public static string Nav_Planned => Get("Nav_Planned");

    public static string Nav_Important => Get("Nav_Important");

    public static string Sections_Header => Get("Sections_Header");

    public static string Sections_Tip => Get("Sections_Tip");

    public static string Nav_Calendar => Get("Nav_Calendar");

    // The key itself when even English lacks it, so a missing string shows up instead of an empty label.
    private static string Get(string key) => global::Devolutions.Todomark.TodoKeyText.Here(Manager.GetString(key, CultureInfo.CurrentUICulture) ?? key);
}
