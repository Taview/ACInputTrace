using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;

namespace ACInputTrace.Core.Playback;

public readonly record struct DistanceDeltaPoint(double Progress, double DeltaSeconds);

/// <summary>Time gained or lost from the same section entry, independent of lap clock offsets.</summary>
public sealed class SectionTimeComparison
{
    private SectionTimeComparison(IReadOnlyList<DistanceDeltaPoint> points) => Points = points;

    public IReadOnlyList<DistanceDeltaPoint> Points { get; }
    public double TotalDeltaSeconds => Points[^1].DeltaSeconds;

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

            points.Add(new(section.ProgressAtDistance(distance), (selectedAtDistance.TimeSeconds - selected.StartSeconds) -
                (referenceAtDistance.TimeSeconds - reference.StartSeconds)));
            previousSelected = selectedAtDistance;
            previousReference = referenceAtDistance;
        }

        return new(points.AsReadOnly());
    }
}
