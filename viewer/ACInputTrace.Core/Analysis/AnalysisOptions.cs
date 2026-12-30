namespace ACInputTrace.Core.Analysis;

/// <summary>Empirical analysis defaults, independent of track, car and capture frequency.</summary>
public sealed record AnalysisOptions
{
    public double MinimumVelocityForSideslipMps { get; init; } = 2;
    public double MinimumForwardMagnitude { get; init; } = 0.5;
    public double MaximumInterpolationGapSeconds { get; init; } = 1;
    public double MaximumInterpolationGapMeters { get; init; } = 35;
    public double ProgressWrapThreshold { get; init; } = 0.5;
    public double AccelerationWindowSeconds { get; init; } = 0.2;
    public double CurvatureBaselineMeters { get; init; } = 15;
    public double CurvatureSmoothingMeters { get; init; } = 5;
    public double PrimaryCurvaturePerMeter { get; init; } = 0.0035;
    public double ShallowCurvaturePerMeter { get; init; } = 0.001;
    public double PrimaryMinimumAngleDegrees { get; init; } = 9;
    public double ShallowMinimumAngleDegrees { get; init; } = 15;
    public double MinimumBendLengthMeters { get; init; } = 12;
    public double EntryLeadMeters { get; init; } = 150;
    public double ExitRunoffMeters { get; init; } = 100;
    public double BrakeThresholdPercent { get; init; } = 5;
    public double ThrottleThresholdPercent { get; init; } = 90;
    public double InputPersistenceSeconds { get; init; } = 0.10;
    public double MinimumBrakeOnsetDifferenceMeters { get; init; } = 5;
    public double MinimumExitSpeedDifferenceKph { get; init; } = 2;
    public double MinimumBrakeDifferencePercent { get; init; } = 5;

    public double MaximumGhostTrackLengthDifferenceMeters { get; init; } = 5;
    public double MaximumGhostGeometryDeviationMeters { get; init; } = 5;

    public static AnalysisOptions Default { get; } = new();
}
