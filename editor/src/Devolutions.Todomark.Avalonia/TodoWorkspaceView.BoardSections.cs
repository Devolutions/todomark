namespace Devolutions.Todomark.Views;

using Devolutions.Todomark.Views.Resources;
using global::Avalonia.Controls;
using global::Avalonia.Controls.Primitives;
using global::Avalonia.Input;
using global::Avalonia.Interactivity;
using global::Avalonia.Layout;

// The dropdown beside the Board title: one check box per section, so the board shows only the ones that matter now, and
// a box to start a new section. It stays open while boxes are ticked, as Trello's filters do.
public partial class TodoWorkspaceView
{
    private void OnBoardSections(object? sender, RoutedEventArgs e)
    {
        if (this.viewModel is not { } model)
        {
            return;
        }

        StackPanel list = new() { Spacing = 2, Margin = new(0, 0, 14, 0) };
        TextBox name = new() { Classes = { "field" }, PlaceholderText = WorkspaceStrings.Board_Sections_NewPlaceholder, IsVisible = false, Margin = new(0, 4, 0, 0) };
        Button add = new() { Classes = { "ghost" }, Content = WorkspaceStrings.Board_Sections_New, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left };

        void Fill()
        {
            list.Children.Clear();
            foreach (string section in model.BoardSectionNames)
            {
                CheckBox box = new() { Content = section, IsChecked = model.IsBoardSectionShown(section) };
                box.IsCheckedChanged += (_, _) => model.ShowBoardSection(section, box.IsChecked == true);
                list.Children.Add(box);
            }
        }

        add.Click += (_, _) =>
        {
            add.IsVisible = false;
            name.IsVisible = true;
            name.Focus();
        };
        name.KeyDown += (_, k) =>
        {
            if (k.Key == Key.Escape)
            {
                name.Text = string.Empty;
                name.IsVisible = false;
                add.IsVisible = true;
                k.Handled = true;
            }
            else if (k.Key == Key.Enter && k.KeyModifiers == KeyModifiers.None)
            {
                k.Handled = true;
                if (model.AddSection(name.Text ?? string.Empty))
                {
                    name.Text = string.Empty;
                    Fill();
                }
            }
        };

        Fill();
        StackPanel content = new()
        {
            MinWidth = 240,
            Spacing = 4,
            Children =
            {
                new ScrollViewer { MaxHeight = 360, Content = list },
                new Separator { Margin = new(0, 2) },
                add,
                name,
            },
        };

        Flyout flyout = new() { Placement = PlacementMode.BottomEdgeAlignedLeft, Content = content };
        flyout.ShowAt(this.BoardSectionsButton);
    }
}
