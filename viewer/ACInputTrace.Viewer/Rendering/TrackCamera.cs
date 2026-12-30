using System.Windows;
using System.Windows.Media;
using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;

namespace ACInputTrace.Viewer.Rendering;

internal sealed class TrackCamera
{
    private const double ViewPadding = 44;
    private const double MinimumWorldExtent = 1;
    public PlanarVector Center { get; set; }
    public double Scale { get; private set; } = 1;
    public Size Viewport { get; private set; }
    private double worldWidth = 1;
    private double worldHeight = 1;

    public void Fit(TrackGeometry track, TrackSection section)
    {
        var bounds = Rect.Empty;
        foreach (var point in track.Points)
        {
            if (!section.Contains(point.Progress)) continue;
            Include(point);
        }
        Include(track.AtProgress(section.EntryProgress));
        Include(track.AtProgress(section.ExitProgress));
        worldWidth = Math.Max(MinimumWorldExtent, bounds.Width);
        worldHeight = Math.Max(MinimumWorldExtent, bounds.Height);
        Center = new(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);

        void Include(CorridorPoint point)
        {
            bounds.Union(new Point(point.Left.X, point.Left.Z));
            bounds.Union(new Point(point.Right.X, point.Right.Z));
        }
    }

    public void Resize(Size size, double zoom, Point? anchor = null)
    {
        PlanarVector? anchorWorld = anchor is { } cursor ? Unproject(cursor) : null;
        Viewport = size;
        Scale = Math.Min(Math.Max(1, size.Width - ViewPadding * 2) / worldWidth,
            Math.Max(1, size.Height - ViewPadding * 2) / worldHeight) * Math.Max(1, zoom);
        if (anchorWorld is { } worldPoint && anchor is { } screenPoint)
            Center += worldPoint - Unproject(screenPoint);
    }

    public Matrix Matrix => new(-Scale, 0, 0, -Scale,
        Viewport.Width / 2 + Center.X * Scale, Viewport.Height / 2 + Center.Z * Scale);

    public Point Project(PlanarVector point) => Matrix.Transform(new Point(point.X, point.Z));
    public PlanarVector Unproject(Point point) => new(Center.X + (Viewport.Width / 2 - point.X) / Scale,
        Center.Z + (Viewport.Height / 2 - point.Y) / Scale);

    public void Pan(Vector screenDelta) => Center += new PlanarVector(screenDelta.X / Scale, screenDelta.Y / Scale);
}
