namespace Devolutions.Todomark.Views;

using System.Globalization;

// Helpers for string table entries, beside Plural.
public static class ViewText
{
    // Fills the {0}, {1}... of a string table entry, in the language the window shows.
    public static string Fmt(string format, params object?[] args) => string.Format(CultureInfo.CurrentCulture, format, args);

    // The culture for month and weekday names: the UI's when the app is translated into it, else English, so a date
    // never reads in another language than the sentence around it (Spanish Windows shows the English text). Keep the
    // list in step with the Strings.<lang>.resx files.
    public static CultureInfo DateCulture => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName is "fr" or "de" ? CultureInfo.CurrentUICulture : CultureInfo.InvariantCulture;
}
