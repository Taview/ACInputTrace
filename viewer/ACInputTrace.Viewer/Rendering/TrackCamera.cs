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
    private PlanarRotation rotation = new(0);
    private double worldWidth = 1;
    private double worldHeight = 1;

    public void Fit(TrackGeometry track, TrackSection section, double rotationDegrees)
    {
        rotation = new(rotationDegrees);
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
        Center = rotation.Inverse(new(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2));

        void Include(CorridorPoint point)
        {
            var left = rotation.Apply(point.Left);
            var right = rotation.Apply(point.Right);
            bounds.Union(new Point(left.X, left.Z));
            bounds.Union(new Point(right.X, right.Z));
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

    public Matrix Matrix
    {
        get
        {
            var rotatedCenter = rotation.Apply(Center);
            return new(-Scale * rotation.Cosine, -Scale * rotation.Sine,
                Scale * rotation.Sine, -Scale * rotation.Cosine,
                Viewport.Width / 2 + rotatedCenter.X * Scale,
                Viewport.Height / 2 + rotatedCenter.Z * Scale);
        }
    }

    public Point Project(PlanarVector point) => Matrix.Transform(new Point(point.X, point.Z));
    public PlanarVector Unproject(Point point) => Center + rotation.Inverse(new(
        (Viewport.Width / 2 - point.X) / Scale, (Viewport.Height / 2 - point.Y) / Scale));

    public PlanarVector RotateDirection(PlanarVector direction) => rotation.Apply(direction);

    public void Pan(Vector screenDelta) => Center += rotation.Inverse(new(
        screenDelta.X / Scale, screenDelta.Y / Scale));
}
