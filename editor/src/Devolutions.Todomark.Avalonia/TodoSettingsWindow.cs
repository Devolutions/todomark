namespace Devolutions.Todomark.Views;

using System.Collections.Generic;
using global::Avalonia;
using global::Avalonia.Automation;
using global::Avalonia.Controls;
using global::Avalonia.Input;
using global::Avalonia.Layout;
using global::Avalonia.Media;

// Edits the lines of the file's settings header in a plain text box, beside what each kind of line does and what this
// sheet sets now. Returns the new lines, or null when cancelled.
public sealed class TodoSettingsWindow : Window
{
    private static readonly (string Line, string Meaning)[] Reference =
    [
        ("status ? review active", "Adds or renames a status: its box character, name, and kind (open, active or closed)."),
        ("lanes section", "Board lanes: section, category, person or none."),
        ("view Ops = @@ops -closed", "A saved view in the side panel, using the search syntax."),
        ("set inbox = Capture", "An editor setting. Each editor applies the ones it knows: inbox, typed-dates, enter, indent…"),
        ("archive done.todo.txt", "Where closed tasks are moved when archived."),
    ];

    private readonly TextBox editor;

    public TodoSettingsWindow(string settings, IEnumerable<TodoGuideLine> current)
    {
        this.Title = "List settings";
        this.Width = 860;
        this.Height = 560;
        this.MinWidth = 600;
        this.MinHeight = 400;
        this.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.ShowInTaskbar = false;

        FontFamily mono = new("Cascadia Mono,Consolas,Menlo,monospace");
        this.editor = new TextBox
        {
            Text = settings,
            AcceptsReturn = true,
            AcceptsTab = false,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = mono,
            FontSize = 13,
            VerticalContentAlignment = VerticalAlignment.Top,
            PlaceholderText = "lanes section\nview Waiting = [>] | @waiting\nset inbox = Inbox",
            [AutomationProperties.NameProperty] = "Settings lines",
        };

        StackPanel help = new() { Spacing = 6 };
        help.Children.Add(new TextBlock { Text = "One setting per line", FontWeight = FontWeight.Bold });
        foreach ((string line, string meaning) in Reference)
        {
            help.Children.Add(new TextBlock { Text = line, FontFamily = mono, FontSize = 12, Margin = new Thickness(0, 6, 0, 0) });
            help.Children.Add(new TextBlock { Text = meaning, FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap });
        }

        help.Children.Add(new TextBlock { Text = "This sheet now", FontWeight = FontWeight.Bold, Margin = new Thickness(0, 16, 0, 0) });
        foreach (TodoGuideLine line in current)
        {
            help.Children.Add(new TextBlock { Text = line.Code + "  " + line.Meaning, FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap });
        }

        Button save = new() { Content = "Save", IsDefault = true, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        save.Click += (_, _) => this.Close(this.editor.Text ?? string.Empty);
        Button cancel = new() { Content = "Cancel", IsCancel = true, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        cancel.Click += (_, _) => this.Close(null);

        StackPanel buttons = new() { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(save);
        buttons.Children.Add(cancel);

        TextBlock intro = new()
        {
            Text = "These lines are saved at the top of the file, between two --- lines. Other apps and AI agents read them too.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.8,
        };

        Grid grid = new() { Margin = new Thickness(16), RowDefinitions = new RowDefinitions("Auto,*,Auto"), ColumnDefinitions = new ColumnDefinitions("*,16,300") };
        grid.Children.Add(intro);
        Grid.SetColumnSpan(intro, 3);
        grid.Children.Add(this.editor);
        Grid.SetRow(this.editor, 1);
        this.editor.Margin = new Thickness(0, 10, 0, 10);
        ScrollViewer helpScroll = new() { Content = help, Margin = new Thickness(0, 10, 0, 10) };
        grid.Children.Add(helpScroll);
        Grid.SetRow(helpScroll, 1);
        Grid.SetColumn(helpScroll, 2);
        grid.Children.Add(buttons);
        Grid.SetRow(buttons, 2);
        Grid.SetColumnSpan(buttons, 3);
        this.Content = grid;

        this.Opened += (_, _) =>
        {
            this.editor.Focus();
            this.editor.CaretIndex = this.editor.Text?.Length ?? 0;
        };
        this.KeyDown += (_, e) =>
        {
            if (e.Key == Key.S && e.KeyModifiers == TodoKeys.Command)
            {
                this.Close(this.editor.Text ?? string.Empty);
            }
        };
    }
}
