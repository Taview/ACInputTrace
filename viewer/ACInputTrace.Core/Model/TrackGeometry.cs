namespace ACInputTrace.Core.Model;

public readonly record struct SplinePoint(double Progress, WorldVector Position, double LeftOffsetMeters, double RightOffsetMeters);

public readonly record struct CorridorPoint(
    double Progress, PlanarVector Center, PlanarVector Normal, double LeftOffsetMeters, double RightOffsetMeters)
{
    public PlanarVector Left => Center - Normal * LeftOffsetMeters;
    public PlanarVector Right => Center + Normal * RightOffsetMeters;
    public PlanarVector Midpoint => (Left + Right) / 2;
}

public readonly record struct CorridorMargins(double LeftMeters, double RightMeters);

/// <summary>Reconstructed AI corridor, not legal track limits or exact painted edges.</summary>
public sealed class TrackGeometry
{
    private readonly CorridorPoint[] corridor;

    public TrackGeometry(IEnumerable<SplinePoint> spline, double? nominalLengthMeters)
    {
        var points = spline.ToArray();
        if (points.Length < 3) throw new ArgumentException("A closed spline requires at least three points.", nameof(spline));
        corridor = new CorridorPoint[points.Length];
        double chordLength = 0;
        for (var index = 0; index < points.Length; index++)
        {
            var point = points[index];
            var previous = points[(index + points.Length - 1) % points.Length];
            var next = points[(index + 1) % points.Length];
            if (!double.IsFinite(point.Progress) || point.Progress < 0 || point.Progress >= 1 ||
                index == 0 && point.Progress != 0 || index > 0 && point.Progress <= previous.Progress ||
                !double.IsFinite(point.LeftOffsetMeters) || !double.IsFinite(point.RightOffsetMeters) ||
                point.LeftOffsetMeters < 0 || point.RightOffsetMeters < 0 ||
                point.LeftOffsetMeters + point.RightOffsetMeters <= 0)
                throw new ArgumentException("Invalid spline progress or corridor offsets.", nameof(spline));

            var tangent = next.Position.Planar - previous.Position.Planar;
            if (!double.IsFinite(tangent.Length) || tangent.Length <= 0)
                throw new ArgumentException("Degenerate spline tangent.", nameof(spline));
            // Nominal simulator length is a spatial distance, not a map-plane distance.
            chordLength += point.Position.DistanceTo(next.Position);
            corridor[index] = new(point.Progress, point.Position.Planar, tangent.Normalized.LeftNormal,
                point.LeftOffsetMeters, point.RightOffsetMeters);
        }
        LengthMeters = nominalLengthMeters is > 0 && double.IsFinite(nominalLengthMeters.Value)
            ? nominalLengthMeters.Value : chordLength;
        if (!double.IsFinite(LengthMeters) || LengthMeters <= 0)
            throw new ArgumentException("Invalid track length.", nameof(spline));
        Points = Array.AsReadOnly(corridor);
    }

    public IReadOnlyList<CorridorPoint> Points { get; }
    public double LengthMeters { get; }

    public CorridorPoint AtProgress(double progress)
    {
        progress = Math.Clamp(progress, 0, 1);
        var low = 0;
        var high = corridor.Length - 1;
        while (low < high)
        {
            var middle = low + (high - low + 1) / 2;
            if (corridor[middle].Progress <= progress) low = middle;
            else high = middle - 1;
        }
        var first = corridor[low];
        var second = corridor[(low + 1) % corridor.Length];
        var endProgress = low == corridor.Length - 1 ? 1 : second.Progress;
        var fraction = (progress - first.Progress) / (endProgress - first.Progress);
        return new(progress, PlanarVector.Lerp(first.Center, second.Center, fraction),
            PlanarVector.Lerp(first.Normal, second.Normal, fraction).Normalized,
            first.LeftOffsetMeters + (second.LeftOffsetMeters - first.LeftOffsetMeters) * fraction,
            first.RightOffsetMeters + (second.RightOffsetMeters - first.RightOffsetMeters) * fraction);
    }

    public CorridorMargins Margins(TelemetrySample sample)
    {
        var point = AtProgress(sample.Progress);
        var offset = (sample.Position.Planar - point.Center).Dot(point.Normal);
        return new(point.LeftOffsetMeters + offset, point.RightOffsetMeters - offset);
    }
}
