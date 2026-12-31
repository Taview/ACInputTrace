using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;

namespace ACInputTrace.Core.Playback;

public readonly record struct DistanceDeltaPoint(double Progress, double DeltaSeconds);

/// <summary>Time gained or lost from the same section entry, independent of lap clock offsets.</summary>
public sealed class SectionTimeComparison
{
    private readonly SectionTraversal selected;
    private readonly SectionTraversal reference;

    private SectionTimeComparison(SectionTraversal selected, SectionTraversal reference, IReadOnlyList<DistanceDeltaPoint> points)
    {
        this.selected = selected;
        this.reference = reference;
        Points = points;
    }

    public IReadOnlyList<DistanceDeltaPoint> Points { get; }
    public double TotalDeltaSeconds => Points[^1].DeltaSeconds;

    public double? DeltaAtProgress(double progress) =>
        selected.TryAtProgress(progress, out var selectedAtDistance) &&
        reference.TryAtProgress(progress, out var referenceAtDistance)
            ? ElapsedDelta(selected, reference, selectedAtDistance, referenceAtDistance)
            : null;

    private static double ElapsedDelta(SectionTraversal selected, SectionTraversal reference,
        TelemetrySample selectedSample, TelemetrySample referenceSample) =>
        (selectedSample.TimeSeconds - selected.StartSeconds) - (referenceSample.TimeSeconds - reference.StartSeconds);

    public static SectionTimeComparison? Create(TelemetryLap selected, TelemetryLap reference, TrackSection section) =>
        Create(SectionTraversal.Create(selected, section), SectionTraversal.Create(reference, section), section);

    public static SectionTimeComparison? Create(SectionTraversal? selected, SectionTraversal? reference, TrackSection section)
    {
        if (selected is null || reference is null) return null;
        var distances = selected.ProgressSamples.Concat(reference.ProgressSamples)
            .Select(sample => section.DistanceFromEntry(sample.Progress))
            .Where(distance => distance > 0 && distance < section.LengthProgress)
            .Append(0).Append(section.LengthProgress).Distinct().Order().ToArray();

        var points = new List<DistanceDeltaPoint>(distances.Length);
        TelemetrySample? previousSelected = null;
        TelemetrySample? previousReference = null;
        foreach (var distance in distances)
        {
            if (!selected.TryAtDistance(distance, out var selectedAtDistance) ||
                !reference.TryAtDistance(distance, out var referenceAtDistance) ||
                previousSelected is { } firstSelected && !selected.IsContinuous(firstSelected, selectedAtDistance) ||
                previousReference is { } firstReference && !reference.IsContinuous(firstReference, referenceAtDistance))
                return null;

            points.Add(new(section.ProgressAtDistance(distance), ElapsedDelta(selected, reference, selectedAtDistance, referenceAtDistance)));
            previousSelected = selectedAtDistance;
            previousReference = referenceAtDistance;
        }

        return new(selected, reference, points.AsReadOnly());
    }
}
