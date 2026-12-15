namespace Devolutions.Todomark.Views;

using System;
using System.Linq;
using global::Avalonia.Controls;
using global::Avalonia.Layout;

// Dialog buttons follow the system: Windows puts the action first (OK Cancel), macOS and GNOME put it last, by the
// right edge (Cancel OK). Callers list buttons in the Windows order, action first.
public static class TodoDialogButtons
{
    public static bool ActionFirst => OperatingSystem.IsWindows();

    public static StackPanel Row(params Control[] windowsOrder)
    {
        StackPanel row = new() { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        row.Children.AddRange(ActionFirst ? windowsOrder : windowsOrder.Reverse());
        return row;
    }

    // For a row written in markup, in the Windows order.
    public static void Arrange(Panel row)
    {
        if (!ActionFirst)
        {
            Control[] children = [.. row.Children];
            row.Children.Clear();
            row.Children.AddRange(children.Reverse());
        }
    }
}
