using System.Windows;
using System.Windows.Media;
using ACInputTrace.Core.Model;

namespace ACInputTrace.Viewer.Rendering;

/// <summary>Frozen world-space geometries, constructed once per selected recording session.</summary>
internal sealed class TrackDrawingCache
{
    private readonly Dictionary<TelemetryLap, StreamGeometry> lapPaths = new();

    public TrackDrawingCache(RecordingSession session)
    {
        Session = session;
        LeftBoundary = ClosedPath(session.Track.Points.Select(point => point.Left));
        RightBoundary = ClosedPath(session.Track.Points.Select(point => point.Right));
        Spline = ClosedPath(session.Track.Points.Select(point => point.Center));
        Road = new GeometryGroup { FillRule = FillRule.EvenOdd };
        Road.Children.Add(LeftBoundary);
        Road.Children.Add(RightBoundary);
        Road.Freeze();
    }

    public RecordingSession Session { get; }
    public StreamGeometry LeftBoundary { get; }
    public StreamGeometry RightBoundary { get; }
    public StreamGeometry Spline { get; }
    public GeometryGroup Road { get; }
    public StreamGeometry PathFor(TelemetryLap lap)
    {
        if (!lapPaths.TryGetValue(lap, out var path))
            lapPaths.Add(lap, path = LapPath(lap));
        return path;
    }

    private static StreamGeometry ClosedPath(IEnumerable<PlanarVector> points)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            var first = true;
            foreach (var point in points)
            {
                if (first) context.BeginFigure(new(point.X, point.Z), isFilled: true, isClosed: true);
                else context.LineTo(new(point.X, point.Z), isStroked: true, isSmoothJoin: true);
                first = false;
            }
        }
        geometry.Freeze();
        return geometry;
    }

    public static StreamGeometry ContinuousPath(IEnumerable<TelemetrySample> rows)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            var first = true;
            foreach (var sample in rows)
            {
                var point = sample.Position.Planar;
                if (first) context.BeginFigure(new(point.X, point.Z), isFilled: false, isClosed: false);
                else context.LineTo(new(point.X, point.Z), isStroked: true, isSmoothJoin: true);
                first = false;
            }
        }
        geometry.Freeze();
        return geometry;
    }

    private static StreamGeometry LapPath(TelemetryLap lap)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            TelemetrySample? previous = null;
            foreach (var sample in lap.Samples)
            {
                var point = sample.Position.Planar;
                if (previous is null || !lap.IsContinuous(previous.Value, sample))
                    context.BeginFigure(new(point.X, point.Z), isFilled: false, isClosed: false);
                else context.LineTo(new(point.X, point.Z), isStroked: true, isSmoothJoin: true);
                previous = sample;
            }
        }
        geometry.Freeze();
        return geometry;
    }
}
