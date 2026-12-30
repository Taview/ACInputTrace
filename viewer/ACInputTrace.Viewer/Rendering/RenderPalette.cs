using ACInputTrace.Viewer.Resources;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace ACInputTrace.Viewer.Rendering;

internal static class RenderPalette
{
    public static readonly Brush Background = ThemeBrushes.Get("MapBackgroundBrush");
    public static readonly Brush Road = ThemeBrushes.Get("RoadBrush");
    public static readonly Brush Boundary = ThemeBrushes.Get("BoundaryBrush");
    public static readonly Brush Spline = ThemeBrushes.Get("SplineBrush");
    public static readonly Brush Selected = ThemeBrushes.Get("AccentBrush");
    public static readonly Brush Ghost = ThemeBrushes.Get("GhostBrush");
    public static readonly Brush Velocity = ThemeBrushes.Get("ThrottleBrush");
    public static readonly Brush Heading = ThemeBrushes.Get("HeadingBrush");
    public static readonly Brush Brake = ThemeBrushes.Get("BrakeBrush");
    public static readonly Brush Steering = ThemeBrushes.Get("SteeringBrush");
    public static readonly Brush Slip = ThemeBrushes.Get("SlipBrush");
    public static readonly Brush Delta = ThemeBrushes.Get("DeltaBrush");
    public static readonly Brush Grid = ThemeBrushes.Get("ChartGridBrush");
    public static readonly Brush Muted = ThemeBrushes.Get("RenderTextBrush");
    public static readonly Brush Window = ThemeBrushes.Get("VehicleWindowBrush");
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


    public static FormattedText FormatText(string value, double pixelsPerDip, Brush? brush = null, double size = 11) =>
        new(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface, size, brush ?? Muted, pixelsPerDip);

    public static void Text(DrawingContext context, string value, Point origin, double pixelsPerDip, Brush? brush = null, double size = 11)
    {
        context.DrawText(FormatText(value, pixelsPerDip, brush, size), origin);
    }
}
