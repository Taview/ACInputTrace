using ACInputTrace.Viewer.Resources;
using System.Windows;
using System.Windows.Media;
using ACInputTrace.Core.Model;
using ACInputTrace.Core.Playback;

namespace ACInputTrace.Viewer.Rendering;

/// <summary>Car-relative heading/velocity diagram; arrow length conveys no speed or distance.</summary>
public sealed class OrientationDiagram : FrameworkElement
{
    public static readonly DependencyProperty FrameProperty = DependencyProperty.Register(nameof(Frame), typeof(ReplayFrame?),
        typeof(OrientationDiagram), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public ReplayFrame? Frame { get => (ReplayFrame?)GetValue(FrameProperty); set => SetValue(FrameProperty, value); }

    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        context.DrawLine(RenderPalette.GridPen, new(center.X, 4), new(center.X, ActualHeight - 4));
        context.DrawLine(RenderPalette.GridPen, new(10, center.Y), new(ActualWidth - 10, center.Y));
        if (Frame is not { } frame) return;
        if (frame.Motion.Heading is null)
        {
            RenderPalette.Text(context, UiText.MissingHeading, new(10, center.Y + 10), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            return;
        }

        // Local forward always points up. The signed angle is measured in exactly
        // the same world convention as the numeric sideslip readout.
        var forward = new PlanarVector(0, 1);
        VehicleGlyph.DrawCar(context, center, forward, RenderPalette.Selected, 1.8);
        var radius = Math.Min(ActualHeight / 2 - 7, ActualWidth / 2 - 7);
        if (radius <= 0) return;
        if (frame.Motion.SideslipDegrees is { } angle)
        {
            var radians = angle * Math.PI / 180;
            VehicleGlyph.DrawArrow(context, center, new(-Math.Sin(radians), Math.Cos(radians)), radius, RenderPalette.VelocityArrowheadPen);
        }
        VehicleGlyph.DrawArrow(context, center, forward, radius * 0.76, RenderPalette.HeadingPen);
    }
}
