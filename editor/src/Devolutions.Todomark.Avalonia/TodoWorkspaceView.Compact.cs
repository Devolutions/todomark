namespace Devolutions.Todomark.Views;

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

// The layout for a phone or a narrow window: the views list slides over the sheet instead of standing beside it, the
// task panel and the guide cover it, and the title, tools and quick add stack in the header. Set by the Android and
// iOS apps.
public partial class TodoWorkspaceView
{
    public static readonly StyledProperty<bool> IsCompactProperty = AvaloniaProperty.Register<TodoWorkspaceView, bool>(nameof(IsCompact));

    // Behind the views list while it covers the sheet: a tap there closes it.
    private Border? compactScrim;

    public bool IsCompact
    {
        get => this.GetValue(IsCompactProperty);
        set => this.SetValue(IsCompactProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // The sheet's settings open in a dialog window, which a host without windows (Android, iOS) cannot show.
        this.SettingsButton.IsVisible = TopLevel.GetTopLevel(this) is Window;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (this.IsCompact)
        {
            this.SizeCompactPanes();
        }
    }

    private void ApplyCompact()
    {
        bool compact = this.IsCompact;
        Grid root = (Grid)this.NavPane.Parent!;
        if (compact && this.compactScrim == null)
        {
            this.compactScrim = new Border { Background = new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)), IsVisible = false, ZIndex = 9 };
            Grid.SetColumn(this.compactScrim, 0);
            Grid.SetColumnSpan(this.compactScrim, 4);
            this.compactScrim.PointerPressed += (_, e) =>
            {
                if (this.viewModel != null)
                {
                    this.viewModel.ShowSidePanel = false;
                }

                e.Handled = true;
            };
            root.Children.Add(this.compactScrim);
        }

        // Over the main column rather than in a column of their own, so they never squeeze the sheet.
        foreach (Control pane in new Control[] { this.NavPane, this.TaskPanelHost, this.GuidePane })
        {
            Grid.SetColumn(pane, compact ? 1 : pane == this.NavPane ? 0 : pane == this.TaskPanelHost ? 2 : 3);
            Grid.SetColumnSpan(pane, compact ? 3 : 1);
            pane.ZIndex = compact ? 10 : 0;
        }

        this.NavPane.HorizontalAlignment = compact ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        this.TaskPanelHost.HorizontalAlignment = compact ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
        this.GuidePane.HorizontalAlignment = compact ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
        this.NavPane.BoxShadow = compact ? BoxShadows.Parse("4 0 24 0 #40000000") : default;

        // The phone's drawer is sized to the screen: the desktop's rail of icons has no place there.
        this.CompactNavToggle.IsVisible = !compact;

        // Header: title and tools on the first row, quick add under them across the width, then the view's description.
        this.HeaderGrid.RowDefinitions = new RowDefinitions(compact ? "Auto,Auto,Auto,Auto" : "Auto,Auto");
        Grid.SetColumn(this.HeaderTools, compact ? 1 : 2);
        Grid.SetColumnSpan(this.HeaderTools, compact ? 2 : 1);
        this.HeaderTools.HorizontalAlignment = compact ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
        this.HeaderTools.Margin = compact ? new Thickness(0) : new Thickness(12, 0, 0, 0);
        this.HeaderTitle.Margin = compact ? new Thickness(0, 0, 8, 0) : new Thickness(0, 0, 18, 0);
        Grid.SetRow(this.QuickAddBox, compact ? 1 : 0);
        Grid.SetColumn(this.QuickAddBox, compact ? 0 : 1);
        Grid.SetColumnSpan(this.QuickAddBox, compact ? 3 : 1);
        this.QuickAddBox.Margin = compact ? new Thickness(0, 10, 0, 0) : default;
        this.QuickAddBox.MaxWidth = compact ? double.PositiveInfinity : 640;
        Grid.SetRow(this.HeaderDescription, compact ? 2 : 1);
        Grid.SetColumnSpan(this.HeaderDescription, compact ? 3 : 2);
        Grid.SetRow(this.AllSheetsBox, compact ? 3 : 1);
        Grid.SetColumn(this.AllSheetsBox, compact ? 0 : 2);
        this.AllSheetsBox.HorizontalAlignment = compact ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        this.AllSheetsBox.Margin = compact ? new Thickness(0, 4, 0, 0) : new Thickness(12, 4, 0, 0);
        this.HeaderBar.Padding = compact ? new Thickness(12, 6, 6, 10) : new Thickness(20, 14, 16, 12);
        this.Editor.Padding = compact ? new Thickness(10, 8, 10, 8) : new Thickness(20, 10, 20, 10);

        if (this.viewModel != null)
        {
            this.viewModel.Touch = compact;
            if (compact)
            {
                this.viewModel.ShowSidePanel = false;
            }
        }

        this.UpdateStatusParts();
        this.SizeCompactPanes();
        this.UpdateCompactScrim();
    }

    // The status bar parts that need a keyboard or a wide window: the caret's place, word wrap and the shortcuts sheet.
    private bool ShownInStatusBar(string key) => TodoAppearance.IsStatusPartShown(key) && !(this.IsCompact && key is "place" or "wrap" or "shortcuts");

    private void SizeCompactPanes()
    {
        double width = this.Bounds.Width;
        if (!this.IsCompact || width <= 0)
        {
            return;
        }

        // Leaves a strip of the sheet showing beside the list, to tap it away.
        this.NavPane.Width = System.Math.Clamp(width - 56, System.Math.Min(width, 160), 300);
        this.GuidePane.Width = System.Math.Min(420, width);
        this.TaskPanelHost.Width = System.Math.Min(420, width);
    }

    private void UpdateCompactScrim()
    {
        if (this.compactScrim != null)
        {
            this.compactScrim.IsVisible = this.IsCompact && this.viewModel?.ShowSidePanel == true;
        }
    }

    private void OnCompactViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!this.IsCompact || this.viewModel == null)
        {
            return;
        }

        // Picking a view or a section is the end of a trip to the views list: it slides away.
        if (e.PropertyName == nameof(TodoWorkspaceViewModel.CurrentView))
        {
            this.viewModel.ShowSidePanel = false;
        }

        if (e.PropertyName == nameof(TodoWorkspaceViewModel.ShowSidePanel))
        {
            this.UpdateCompactScrim();
        }
    }

    // After a tap on a box or a heading's marks, or back on the list, the keys go to the text, but on a phone focusing the
    // text brings up the soft keyboard: there the focus only stays where it was.
    private void RefocusEditor()
    {
        if (!this.IsCompact || this.Editor.TextArea.IsKeyboardFocusWithin)
        {
            this.Editor.TextArea.Focus();
        }
    }

    private void CloseCompactNavAfterSection()
    {
        if (this.IsCompact && this.viewModel != null)
        {
            this.viewModel.ShowSidePanel = false;
        }
    }

    // What the system's back gesture closes, one at a time: the views list, the guide, the task panel, then a view other
    // than the list. False when nothing was open, so the host does what back does there.
    // Off when a phone app puts its own title bar, quick add and status around the view: the board or calendar alone.
    public bool ShowsChrome
    {
        get => this.HeaderBar.IsVisible;
        set
        {
            this.HeaderBar.IsVisible = value;
            this.StatusBarRoot.IsVisible = value;
        }
    }

    public bool CloseOverlays()
    {
        if (this.viewModel == null)
        {
            return false;
        }

        if (this.viewModel.ShowSidePanel && this.IsCompact)
        {
            this.viewModel.ShowSidePanel = false;
            return true;
        }

        if (this.viewModel.ShowGuide)
        {
            this.viewModel.ShowGuide = false;
            return true;
        }

        // The setting rather than the list's panel: the calendar shows its own panel for it.
        if (this.IsCompact && TodoAppearance.TaskPanel)
        {
            TodoAppearance.SetTaskPanel(false);
            return true;
        }

        if (!this.viewModel.IsListView)
        {
            this.viewModel.CurrentView = TodoWorkspaceViewModel.ListKey;
            return true;
        }

        return false;
    }
}
