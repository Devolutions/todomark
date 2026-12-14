namespace Devolutions.Todomark.Views;

using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Controls.Documents;
using global::Avalonia.Media;

// A line icon from Theme/Icons.axaml, stroked in the inherited text colour so it follows hover, selection and theme.
public sealed class TodoIcon : Control
{
    public static readonly StyledProperty<string?> KindProperty = AvaloniaProperty.Register<TodoIcon, string?>(nameof(Kind));

    public static readonly StyledProperty<double> ThicknessProperty = AvaloniaProperty.Register<TodoIcon, double>(nameof(Thickness), 1.75);

    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<TodoIcon>();

    static TodoIcon()
    {
        AffectsRender<TodoIcon>(KindProperty, ThicknessProperty, TextElement.ForegroundProperty);
        WidthProperty.OverrideDefaultValue<TodoIcon>(16);
        HeightProperty.OverrideDefaultValue<TodoIcon>(16);
    }

    public IBrush? Foreground
    {
        get => this.GetValue(ForegroundProperty);
        set => this.SetValue(ForegroundProperty, value);
    }

    public string? Kind
    {
        get => this.GetValue(KindProperty);
        set => this.SetValue(KindProperty, value);
    }

    public double Thickness
    {
        get => this.GetValue(ThicknessProperty);
        set => this.SetValue(ThicknessProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        if (this.Kind == null || !this.TryFindResource("icon." + this.Kind, out object? found) || found is not Geometry geometry)
        {
            return;
        }

        double scale = System.Math.Min(this.Bounds.Width, this.Bounds.Height) / 24;
        if (scale <= 0)
        {
            return;
        }

        IBrush brush = this.Foreground ?? Brushes.Gray;
        Pen pen = new(brush, this.Thickness / scale, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        double left = (this.Bounds.Width - (24 * scale)) / 2;
        double top = (this.Bounds.Height - (24 * scale)) / 2;
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(left, top)))
        {
            context.DrawGeometry(null, pen, geometry);
        }
    }
}
