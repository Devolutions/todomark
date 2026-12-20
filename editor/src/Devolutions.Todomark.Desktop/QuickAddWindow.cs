namespace Devolutions.Todomark.Desktop;

using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Devolutions.Todomark.Desktop.Resources;
using Devolutions.Todomark.Views;

// The small box the tray icon and the global hotkey open: one line, Enter adds it to the chosen section of the target
// sheet (the inbox unless another one is picked).
public sealed class QuickAddWindow : Window
{
    private readonly Func<string, int?, string?> add;

    private readonly TextBox box;

    private readonly TextBlock status;

    private readonly ComboBox section;

    private readonly string sheet;

    private bool closing;

    // Sections are the sheet's headings in order; a picked one is passed back as its index in that list, null for the inbox.
    public QuickAddWindow(string target, string inbox, IReadOnlyList<(string Name, int Level)> sections, string? lastSection, Func<string, int?, string?> add)
    {
        this.add = add;
        this.sheet = target;
        this.Title = DialogStrings.QuickAdd_Title;
        this.Width = 520;
        this.SizeToContent = SizeToContent.Height;
        this.CanResize = false;
        this.ShowInTaskbar = false;
        this.Topmost = true;
        this.WindowDecorations = WindowDecorations.BorderOnly;
        this.ExtendClientAreaToDecorationsHint = true;
        this.ExtendClientAreaTitleBarHeightHint = -1;
        this.Background = this.Brush("fill-100");

        this.box = new TextBox
        {
            Classes = { "field" },
            PlaceholderText = DialogStrings.QuickAdd_Placeholder,
            FontSize = 14,
            InnerLeftContent = new TodoIcon { Kind = "plus", Margin = new Thickness(10, 0, 2, 0), Foreground = this.Brush("text-brand") },
        };
        this.status = new TextBlock { [Grid.ColumnProperty] = 1, Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };

        // The inbox first, then every heading, indented by level; the heading named like the inbox is the inbox itself.
        // A sheet without that heading starts on its first section instead, and offers the inbox last as the new
        // section the task would create; one with no section at all takes the task at its top.
        this.section = new ComboBox { MinWidth = 150, MaxWidth = 240, FontSize = 12, Padding = new Thickness(8, 2), MinHeight = 26, [AutomationProperties.NameProperty] = DialogStrings.QuickAdd_Section_Name, [ToolTip.TipProperty] = DialogStrings.QuickAdd_Section_Tip };
        bool hasInbox = false;
        foreach ((string name, int _) in sections)
        {
            hasInbox |= string.Equals(name.Trim(), inbox, StringComparison.OrdinalIgnoreCase);
        }

        // A sheet without sections that sets its inbox gets it made, as the phone does: the item says so.
        bool topOfSheet = sections.Count == 0 && !string.Equals(lastSection?.Trim(), inbox, StringComparison.OrdinalIgnoreCase);
        ComboBoxItem inboxItem = new() { Content = topOfSheet ? DialogStrings.QuickAdd_TopOfSheet : string.Format(CultureInfo.CurrentCulture, hasInbox ? DialogStrings.QuickAdd_Inbox : DialogStrings.QuickAdd_NewSection, inbox), Tag = (int?)null };
        if (hasInbox || sections.Count == 0)
        {
            this.section.Items.Add(inboxItem);
        }

        for (int i = 0; i < sections.Count; i++)
        {
            (string name, int level) = sections[i];
            if (!string.Equals(name.Trim(), inbox, StringComparison.OrdinalIgnoreCase))
            {
                this.section.Items.Add(new ComboBoxItem { Content = new string(' ', Math.Max(0, level - 1) * 3) + name.Trim(), Tag = (int?)i });
            }
        }

        if (!this.section.Items.Contains(inboxItem))
        {
            this.section.Items.Add(inboxItem);
        }

        // Unless a section is picked, it starts where a task goes with none picked (the caller passes that section).
        this.section.SelectedIndex = string.Equals(lastSection?.Trim(), inbox, StringComparison.OrdinalIgnoreCase) ? this.section.Items.IndexOf(inboxItem) : 0;
        for (int i = 0; i < this.section.Items.Count; i++)
        {
            // Two sections of that name: the first, as the spec picks it everywhere.
            if (this.section.Items[i] is ComboBoxItem { Tag: int index } && string.Equals(sections[index].Name.Trim(), lastSection, StringComparison.OrdinalIgnoreCase))
            {
                this.section.SelectedIndex = i;
                break;
            }
        }

        this.SetTarget(target);

        this.Content = new StackPanel
        {
            Margin = new Thickness(14, 12, 14, 10),
            Spacing = 8,
            Children =
            {
                this.box,
                new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
                    Children =
                    {
                        this.section,
                        this.status,
                        new TextBlock { [Grid.ColumnProperty] = 2, Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center, Text = DialogStrings.QuickAdd_Keys },
                    },
                },
            },
        };

        this.Opened += (_, _) => this.box.Focus();
        this.Deactivated += (_, _) => this.CloseOnce();
    }

    public void SetTarget(string target) => this.status.Text = string.Format(CultureInfo.CurrentCulture, DialogStrings.QuickAdd_Target, target);

    // The name of the picked section, for the next box to start on; null for the inbox.
    public string? PickedSection => this.section.SelectedItem is ComboBoxItem { Tag: int } item ? (item.Content as string)?.Trim() : null;

    // From the hotkey: centred in the upper third of the screen, like a launcher.
    public void PlaceCentered()
    {
        if (this.Screens.Primary is not { } screen)
        {
            return;
        }

        PixelRect area = screen.WorkingArea;
        int width = (int)(this.Width * screen.Scaling);
        this.Position = new PixelPoint(area.X + ((area.Width - width) / 2), area.Y + (area.Height / 3));
    }

    // From the tray: bottom-right of the work area, above the tray, like the system flyouts.
    public void PlaceNearTray()
    {
        Avalonia.Platform.Screen? screen = this.Screens.Primary;
        if (screen == null)
        {
            return;
        }

        PixelRect area = screen.WorkingArea;
        double scale = screen.Scaling;
        int width = (int)(this.Width * scale);
        int height = (int)(110 * scale);
        this.Position = new PixelPoint(area.Right - width - (int)(12 * scale), area.Bottom - height - (int)(12 * scale));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            this.CloseOnce();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            string text = this.box.Text?.Trim() ?? string.Empty;
            if (text.Length > 0)
            {
                string? error = this.add(text, (this.section.SelectedItem as ComboBoxItem)?.Tag as int?);
                if (error != null)
                {
                    this.status.Text = error;
                    e.Handled = true;
                    return;
                }

                this.box.Text = string.Empty;
                this.status.Text = string.Format(CultureInfo.CurrentCulture, DialogStrings.QuickAdd_Added, this.sheet);
            }

            if (e.KeyModifiers != KeyModifiers.Shift)
            {
                this.CloseOnce();
            }

            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    private void CloseOnce()
    {
        if (!this.closing)
        {
            this.closing = true;
            this.Close();
        }
    }

    private IBrush? Brush(string key) => this.TryFindResource(key, this.ActualThemeVariant, out object? value) switch
    {
        _ when value is IBrush brush => brush,
        _ when value is Color color => new SolidColorBrush(color),
        _ => null,
    };
}
