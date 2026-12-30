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

    public static SectionTimeComparison? Create(TelemetryLap selected, TelemetryLap reference, TrackSection section)
    {
        if (selected.GetContinuousSectionSamples(section) is not { } selectedSamples ||
            reference.GetContinuousSectionSamples(section) is not { } referenceSamples)
            return null;

        var selectedEntry = selectedSamples[0].TimeSeconds;
        var referenceEntry = referenceSamples[0].TimeSeconds;
        // The union of both progress traversals captures changes in either lap's
        // interpolated time curve, including the exact section gates.
        var progressValues = selected.ProgressSamples.Concat(reference.ProgressSamples)
            .Select(sample => sample.Progress)
            .Where(progress => progress > section.EntryProgress && progress < section.ExitProgress)
            .Append(section.EntryProgress)
            .Append(section.ExitProgress)
            .Distinct()
            .Order()
            .ToArray();

        var points = new List<DistanceDeltaPoint>(progressValues.Length);
        TelemetrySample? previousSelected = null;
        TelemetrySample? previousReference = null;
        foreach (var progress in progressValues)
        {
            if (!selected.TryAtProgress(progress, out var selectedAtDistance) ||
                !reference.TryAtProgress(progress, out var referenceAtDistance) ||
                previousSelected is { } firstSelected && !selected.IsContinuous(firstSelected, selectedAtDistance) ||
                previousReference is { } firstReference && !reference.IsContinuous(firstReference, referenceAtDistance))
                return null;

            points.Add(new(progress, (selectedAtDistance.TimeSeconds - selectedEntry) -
                (referenceAtDistance.TimeSeconds - referenceEntry)));
            previousSelected = selectedAtDistance;
            previousReference = referenceAtDistance;
        }

        return new(points.AsReadOnly());
    }
}
