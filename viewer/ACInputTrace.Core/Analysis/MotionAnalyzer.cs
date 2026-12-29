using ACInputTrace.Core.Model;

namespace ACInputTrace.Core.Analysis;

public readonly record struct MotionState(PlanarVector? Heading, PlanarVector? TravelDirection,
    double? SideslipDegrees, double? LongitudinalG, double? LateralG, PlanarVector? EstimatedMovement);

public readonly record struct SideslipEvent(double TimeSeconds, double Progress, double Degrees);

public sealed class MotionAnalyzer(AnalysisOptions options)
{
    private const double StandardGravityMetersPerSecondSquared = 9.80665;

    public PlanarVector? Heading(TelemetrySample sample) =>
        sample.Forward is { } forward && forward.Planar.Length >= options.MinimumForwardMagnitude
            ? forward.Planar.Normalized : null;

    public PlanarVector? TravelDirection(TelemetrySample sample) =>
        sample.Velocity is { } velocity && velocity.Planar.Length > options.MinimumVelocityForSideslipMps
            ? velocity.Planar.Normalized : null;

    public double? SideslipDegrees(TelemetrySample sample)
    {
        if (Heading(sample) is not { } heading || TravelDirection(sample) is not { } travel) return null;
        return Math.Atan2(heading.Cross(travel), heading.Dot(travel)) * 180 / Math.PI;
    }

    public MotionState Analyze(TelemetryLap lap, TelemetrySample sample)
    {
        var heading = Heading(sample);
        var travel = TravelDirection(sample);
        double? longitudinal = null;
        double? lateral = null;
        var halfWindow = options.AccelerationWindowSeconds / 2;
        var before = lap.AtTime(Math.Max(0, sample.TimeSeconds - halfWindow));
        var after = lap.AtTime(Math.Min(lap.DurationSeconds, sample.TimeSeconds + halfWindow));
        var elapsed = after.TimeSeconds - before.TimeSeconds;
        if (heading is { } axis && before.Velocity is { } initial && after.Velocity is { } final &&
            elapsed >= halfWindow && lap.IsContinuous(before, after))
        {
            var acceleration = (final.Planar - initial.Planar) / (elapsed * StandardGravityMetersPerSecondSquared);
            longitudinal = acceleration.Dot(axis);
            lateral = acceleration.Dot(axis.LeftNormal);
        }
        PlanarVector? estimatedMovement = null;
        if (heading is null && travel is null && elapsed >= halfWindow && lap.IsContinuous(before, after))
        {
            var displacement = after.Position.Planar - before.Position.Planar;
            if (displacement.Length / elapsed > options.MinimumVelocityForSideslipMps)
                estimatedMovement = displacement.Normalized;
        }
        return new(heading, travel, SideslipDegrees(sample), longitudinal, lateral, estimatedMovement);
    }

    public SideslipEvent? FindPeak(TelemetryLap lap, TrackSection section)
    {
        SideslipEvent? peak = null;
        foreach (var sample in lap.Samples)
        {
            if (!section.Contains(sample.Progress) || SideslipDegrees(sample) is not { } angle) continue;
            if (peak is null || Math.Abs(angle) > Math.Abs(peak.Value.Degrees))
                peak = new(sample.TimeSeconds, sample.Progress, angle);
        }
        return peak;
    }
}
