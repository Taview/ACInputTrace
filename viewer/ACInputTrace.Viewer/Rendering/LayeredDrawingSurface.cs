using System.Windows;
using System.Windows.Media;

namespace ACInputTrace.Viewer.Rendering;

/// <summary>Two retained visuals: expensive static geometry and a cheap dynamic overlay.</summary>
public abstract class LayeredDrawingSurface : FrameworkElement
{
    private readonly VisualCollection visuals;
    protected DrawingVisual StaticLayer { get; } = new();
    protected DrawingVisual OverlayLayer { get; } = new();

    protected LayeredDrawingSurface()
    {
        visuals = new VisualCollection(this) { StaticLayer, OverlayLayer };
        ClipToBounds = true;
        UseLayoutRounding = true;
    }

    protected override int VisualChildrenCount => visuals.Count;
    protected override Visual GetVisualChild(int index) => visuals[index];

    protected override void OnRender(DrawingContext drawingContext)
    {
        drawingContext.DrawRectangle(RenderPalette.Background, null, new Rect(RenderSize));
    }

    protected double PixelsPerDip => VisualTreeHelper.GetDpi(this).PixelsPerDip;
}
