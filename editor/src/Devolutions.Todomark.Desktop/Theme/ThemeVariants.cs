namespace Devolutions.Todomark.Desktop;

using Avalonia.Styling;

/// <summary>
/// The Devolutions design system's theme variants beyond Avalonia's Light and Dark, used by Colors.System.axaml.
/// </summary>
public static class ThemeVariants
{
    /// <summary>The main dark theme. Inherits <see cref="ThemeVariant.Dark"/> for any resource it does not define.</summary>
    public static readonly ThemeVariant DarkBlue = new("DarkBlue", ThemeVariant.Dark);
}
