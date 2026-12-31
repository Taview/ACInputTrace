namespace ACInputTrace.Core.Analysis;

/// <summary>A geometric curvature peak, numbered in driving order within its section.</summary>
public sealed record SectionPeak(int Number, double Progress, double SignedAngleDegrees);

/// <summary>A measurable track interval. Number zero is the full circuit; other numbers are section ordinals,
/// not official turn numbers. A configured section can contain zero or many curvature peaks.</summary>
public sealed record TrackSection(int Number, double EntryProgress, double ExitProgress, string Name, IReadOnlyList<SectionPeak> Peaks)
{
    public TrackSection(int number, double entryProgress, double exitProgress, double? curvaturePeakProgress, double signedAngleDegrees)
        : this(number, entryProgress, exitProgress, FormattableString.Invariant($"S{number}"), curvaturePeakProgress is { } progress
            ? Array.AsReadOnly(new[] { new SectionPeak(1, progress, signedAngleDegrees) }) : [])
    {
    }

    public static TrackSection FullCircuit { get; } = new(0, 0, 1, string.Empty, []);

    // Single-peak conveniences used by the curvature detector and fallback grouping only.
    public double? CurvaturePeakProgress => Peaks.Count == 1 ? Peaks[0].Progress : null;
    public double SignedAngleDegrees => Peaks.Count == 1 ? Peaks[0].SignedAngleDegrees : 0;

    public bool WrapsStartFinish => ExitProgress < EntryProgress;
    public double LengthProgress => WrapsStartFinish ? 1 - EntryProgress + ExitProgress : ExitProgress - EntryProgress;
    public bool Contains(double progress) => WrapsStartFinish
        ? progress >= EntryProgress || progress <= ExitProgress
        : progress >= EntryProgress && progress <= ExitProgress;

    public double DistanceFromEntry(double progress) =>
        WrapsStartFinish && progress < EntryProgress ? 1 - EntryProgress + progress : progress - EntryProgress;

    public double ProgressAtDistance(double distance)
    {
        if (distance <= 0) return EntryProgress;
        if (distance >= LengthProgress) return ExitProgress;
        var progress = EntryProgress + distance;
        return WrapsStartFinish && progress >= 1 ? progress - 1 : progress;
    }

}
