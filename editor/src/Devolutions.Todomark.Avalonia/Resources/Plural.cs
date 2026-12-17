namespace Devolutions.Todomark.Views.Resources;

using System.Globalization;

// Picks the singular or the plural form of a string for a count. French counts 0 and 1 as singular, English and German
// only 1. The two forms are two keys of a string table: Tasks_One ("{0} task") and Tasks_Other ("{0} tasks").
public static class Plural
{
    public static string Pick(long count, string one, string other)
    {
        bool singular = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr" ? count is 0 or 1 : count == 1;
        return string.Format(CultureInfo.CurrentCulture, singular ? one : other, count);
    }
}
