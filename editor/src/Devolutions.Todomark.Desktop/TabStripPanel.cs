namespace Devolutions.Todomark.Desktop;

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;

// The sheet tabs in the room the title bar leaves, as in a browser: they shrink toward MinTabWidth as more open, and those
// that still do not fit are left out, the active one always kept. HiddenChanged feeds the "all open sheets" button.
public sealed class TabStripPanel : Panel
{
    public const double MinTabWidth = 110;

    public const double MaxTabWidth = 220;

    private const double Spacing = 2;

    private readonly List<double> widths = [];

    private int hidden;

    public TabStripPanel()
    {
        this.ClipToBounds = true;
    }

    public event Action<int>? HiddenChanged;

    public int HiddenCount => this.hidden;

    // Whether the tab at this place in the collection has a place in the strip.
    public bool IsShown(int index) => index >= this.widths.Count || this.widths[index] > 0;

    protected override Size MeasureOverride(Size availableSize)
    {
        double height = 0;
        List<double> natural = [];
        foreach (Control child in this.Children)
        {
            child.Measure(new Size(MaxTabWidth, availableSize.Height));
            natural.Add(Math.Min(child.DesiredSize.Width, MaxTabWidth));
            height = Math.Max(height, child.DesiredSize.Height);
        }

        this.Plan(natural, availableSize.Width);
        double width = 0;
        int shown = 0;
        for (int i = 0; i < this.Children.Count; i++)
        {
            if (this.widths[i] > 0)
            {
                // Measured again at the width it gets, so its title is cut with an ellipsis rather than clipped.
                this.Children[i].Measure(new Size(this.widths[i], availableSize.Height));
                width += this.widths[i];
                shown++;
            }
        }

        return new Size(width + (Spacing * Math.Max(0, shown - 1)), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double x = 0;
        for (int i = 0; i < this.Children.Count; i++)
        {
            Control child = this.Children[i];
            double width = i < this.widths.Count ? this.widths[i] : 0;
            if (width <= 0)
            {
                // Out of sight, past the clipped edge: hiding it would measure the strip again.
                child.Arrange(new Rect(finalSize.Width + 1000, 0, child.DesiredSize.Width, finalSize.Height));
                continue;
            }

            child.Arrange(new Rect(x, 0, width, finalSize.Height));
            x += width + Spacing;
        }

        return finalSize;
    }

    // A width per tab, 0 for a tab left out.
    private void Plan(List<double> natural, double available)
    {
        int count = natural.Count;
        this.widths.Clear();
        double total = Spacing * Math.Max(0, count - 1);
        foreach (double w in natural)
        {
            total += w;
        }

        if (double.IsInfinity(available) || total <= available)
        {
            this.widths.AddRange(natural);
            this.SetHidden(0);
            return;
        }

        // As many tabs as can keep MinTabWidth once short titles keep their own width and long ones share the rest.
        int active = this.ActiveIndex();
        for (int fit = count; fit >= 1; fit--)
        {
            List<int> shown = Shown(count, fit, active);
            double cap = Cap([.. shown.ConvertAll(i => natural[i])], available - (Spacing * (fit - 1)));
            if (cap >= MinTabWidth || fit == 1)
            {
                for (int i = 0; i < count; i++)
                {
                    // The one tab that must show keeps a sliver even when there is no room for it.
                    this.widths.Add(shown.Contains(i) ? Math.Min(natural[i], Math.Max(24, cap)) : 0);
                }

                this.SetHidden(count - fit);
                return;
            }
        }
    }

    // The first fit tabs, the last of them giving its place to the active tab when that one is further on.
    private static List<int> Shown(int count, int fit, int active)
    {
        List<int> shown = [];
        for (int i = 0; i < fit; i++)
        {
            shown.Add(i);
        }

        if (active >= fit)
        {
            shown[^1] = active;
        }

        return shown;
    }

    // The widest a tab may be so the tabs fill room: those narrower keep their width, the others get equal shares.
    private static double Cap(List<double> natural, double room)
    {
        natural.Sort();
        for (int i = 0; i < natural.Count; i++)
        {
            double share = room / (natural.Count - i);
            if (natural[i] > share)
            {
                return share;
            }

            room -= natural[i];
        }

        return double.PositiveInfinity;
    }

    private int ActiveIndex()
    {
        for (int i = 0; i < this.Children.Count; i++)
        {
            if (this.Children[i].DataContext is SheetTab { IsActive: true })
            {
                return i;
            }
        }

        return -1;
    }

    private void SetHidden(int count)
    {
        if (count != this.hidden)
        {
            this.hidden = count;
            this.HiddenChanged?.Invoke(count);
        }
    }
}
