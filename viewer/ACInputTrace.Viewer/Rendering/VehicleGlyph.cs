using System.Windows;
using System.Windows.Media;
using ACInputTrace.Core.Model;

namespace ACInputTrace.Viewer.Rendering;

internal static class VehicleGlyph
{
    private const double VehicleLength = 34;
    private const double VehicleWidth = 16;
    private const double ArrowheadLength = 11;
    private const double ArrowheadHalfWidth = 5;

    public static void DrawCar(DrawingContext context, Point center, PlanarVector direction, Brush body, double sizeMultiplier = 1)
    {
        var length = VehicleLength * sizeMultiplier;
        var width = VehicleWidth * sizeMultiplier;
        // Direction is expressed in the camera plane before the X/Z-to-screen sign reversal.
        var angle = Math.Atan2(-direction.X, direction.Z) * 180 / Math.PI;
        context.PushTransform(new RotateTransform(angle, center.X, center.Y));
        context.DrawRoundedRectangle(body, RenderPalette.VehicleOutline,
            new Rect(center.X - width / 2, center.Y - length / 2, width, length), 4, 4);
        context.DrawRectangle(RenderPalette.Window, null,
            new Rect(center.X - width * 0.35, center.Y - length * 0.27, width * 0.7, length * 0.25));
        context.DrawRectangle(RenderPalette.Window, null,
            new Rect(center.X - width * 0.35, center.Y + length * 0.16, width * 0.7, length * 0.11));
        context.Pop();
    }

    public static void DrawArrow(DrawingContext context, Point origin, PlanarVector direction, double pixelLength, Pen pen)
    {
        if (direction.Length == 0) return;
        var screenDirection = new Vector(-direction.X, -direction.Z);
        var tip = origin + screenDirection * pixelLength;
        var perpendicular = new Vector(-screenDirection.Y, screenDirection.X);
        var tail = tip - screenDirection * ArrowheadLength;
        context.DrawLine(pen, origin, tip);
        // Solid arrowhead even when the shaft is dashed.
        var arrowPen = ReferenceEquals(pen, RenderPalette.VelocityPen) ? RenderPalette.VelocityArrowheadPen : pen;
        context.DrawLine(arrowPen, tail + perpendicular * ArrowheadHalfWidth, tip);
        context.DrawLine(arrowPen, tail - perpendicular * ArrowheadHalfWidth, tip);
    }
}
