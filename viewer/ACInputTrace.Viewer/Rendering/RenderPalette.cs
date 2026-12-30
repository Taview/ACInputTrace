using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace ACInputTrace.Viewer.Rendering;

internal static class RenderPalette
{
    public static readonly Brush Background = BrushFrom("#121B25");
    public static readonly Brush Road = BrushFrom("#3E4C5C");
    public static readonly Brush Boundary = BrushFrom("#9AAABD");
    public static readonly Brush Spline = BrushFrom("#798696");
    public static readonly Brush Selected = BrushFrom("#6DACFF");
    public static readonly Brush Ghost = BrushFrom("#F2BF75");
    public static readonly Brush Velocity = BrushFrom("#57D89B");
    public static readonly Brush Heading = BrushFrom("#F1F6FC");
    public static readonly Brush Brake = BrushFrom("#FA777C");
    public static readonly Brush Steering = BrushFrom("#EAC070");
    public static readonly Brush Slip = BrushFrom("#B9A5F7");
    public static readonly Brush Grid = BrushFrom("#344457");
    public static readonly Brush Muted = BrushFrom("#B2C0D0");
    public static readonly Brush Window = BrushFrom("#18232F");
    public static readonly Pen HeadingPen = CreatePen(Heading, 3);
    public static readonly Pen VelocityPen = CreatePen(Velocity, 3, DashStyles.Dash);
    public static readonly Pen VelocityArrowheadPen = CreatePen(Velocity, 3);
    public static readonly Pen GridPen = CreatePen(Grid, 1);
    public static readonly Pen CursorPen = CreatePen(Heading, 1);
    public static readonly Pen VehicleOutline = CreatePen(Heading, 1.4);
    public static readonly Typeface Typeface = new("Segoe UI");

    public static Pen CreatePen(Brush brush, double thickness, DashStyle? dash = null)
    {
        var pen = new Pen(brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        if (dash is not null) pen.DashStyle = dash;
        pen.Freeze();
        return pen;
    }

    private static Brush BrushFrom(string value)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        brush.Freeze();
        return brush;
    }

    public static FormattedText FormatText(string value, double pixelsPerDip, Brush? brush = null, double size = 11) =>
        new(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface, size, brush ?? Muted, pixelsPerDip);

    public static void Text(DrawingContext context, string value, Point origin, double pixelsPerDip, Brush? brush = null, double size = 11)
    {
        context.DrawText(FormatText(value, pixelsPerDip, brush, size), origin);
    }
}
