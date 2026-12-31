using ACInputTrace.Core.Model;

namespace ACInputTrace.Core.Analysis;

public sealed record PeakPassage(int Number, double Progress, double ElapsedSeconds, double SpeedKph, double BrakePercent);

public sealed record SectionMetrics(
    double DurationSeconds, double EntrySpeedKph, double MinimumSpeedKph, double ExitSpeedKph,
    double PeakBrakePercent, double? BrakeAtPeakPercent, double? BrakeOnsetProgress, bool BrakingAtEntry,
    double? ThrottlePickupProgress, double? ApproachSeconds, double? DepartureSeconds)
{
    public IReadOnlyList<PeakPassage> Peaks { get; init; } = [];
    public bool IsReferenceEligible { get; init; }
}

public enum FindingKind { ApproachTimeDifference, DepartureTimeDifference, ExitSpeedDifference, BrakeOnsetDifference, BrakeAtPeakDifference }
public enum FindingUnit { Seconds, KilometersPerHour, Meters, PercentagePoints }

/// <summary>Measured comparisons, not causal judgments about driver intent or grip.</summary>
public sealed record DiagnosticFinding(FindingKind Kind, double Difference, FindingUnit Unit);

public sealed class SectionAnalyzer(AnalysisOptions options)
{
    public SectionMetrics? Measure(TelemetryLap lap, TrackSection section, RecordingSession? session = null)
    {
        if (section.Number == 0 || SectionTraversal.Create(lap, section, session) is not { } traversal)
            return null;

        var rows = traversal.Samples;
        var entry = rows[0];
        var exit = rows[^1];
        var peaks = new List<PeakPassage>();
        foreach (var peak in section.Peaks)
            if (traversal.TryAtProgress(peak.Progress, out var sample))
                peaks.Add(new(peak.Number, peak.Progress, sample.TimeSeconds - entry.TimeSeconds, sample.SpeedKph, sample.BrakePercent));

        // Single-peak metrics have no unique meaning for a straight or a multi-peak section.
        var marker = section.Peaks.Count == 1 && peaks.Count == 1 ? peaks[0] : null;
        var brakingAtEntry = entry.BrakePercent >= options.BrakeThresholdPercent;
        var brake = brakingAtEntry ? null : FirstSustained(rows, entry.TimeSeconds, sample => sample.BrakePercent >= options.BrakeThresholdPercent);
        var throttle = marker is null ? null : FirstSustained(rows, entry.TimeSeconds + marker.ElapsedSeconds,
            sample => sample.ThrottlePercent >= options.ThrottleThresholdPercent);
        var duration = exit.TimeSeconds - entry.TimeSeconds;
        return new(duration, entry.SpeedKph, rows.Min(sample => sample.SpeedKph),
            exit.SpeedKph, rows.Max(sample => sample.BrakePercent), marker?.BrakePercent, brake?.Progress,
            brakingAtEntry, throttle?.Progress, marker?.ElapsedSeconds, duration - marker?.ElapsedSeconds)
        {
            Peaks = peaks.AsReadOnly(),
            IsReferenceEligible = traversal.IsReferenceEligible
        };
    }

    public IReadOnlyList<DiagnosticFinding> Compare(SectionMetrics selected, SectionMetrics reference, double lengthMeters, TrackSection? section = null)
    {
        var findings = new List<DiagnosticFinding>();
        if (selected.ApproachSeconds - reference.ApproachSeconds is { } approach)
            findings.Add(new(FindingKind.ApproachTimeDifference, approach, FindingUnit.Seconds));
        if (selected.DepartureSeconds - reference.DepartureSeconds is { } departure)
            findings.Add(new(FindingKind.DepartureTimeDifference, departure, FindingUnit.Seconds));
        var exitSpeed = selected.ExitSpeedKph - reference.ExitSpeedKph;
        if (Math.Abs(exitSpeed) >= options.MinimumExitSpeedDifferenceKph)
            findings.Add(new(FindingKind.ExitSpeedDifference, exitSpeed, FindingUnit.KilometersPerHour));
        if (selected.BrakeOnsetProgress is { } selectedBrake && reference.BrakeOnsetProgress is { } referenceBrake)
        {
            var selectedDistance = section?.DistanceFromEntry(selectedBrake) ?? selectedBrake;
            var referenceDistance = section?.DistanceFromEntry(referenceBrake) ?? referenceBrake;
            var difference = (selectedDistance - referenceDistance) * lengthMeters;
            if (Math.Abs(difference) >= options.MinimumBrakeOnsetDifferenceMeters)
                findings.Add(new(FindingKind.BrakeOnsetDifference, difference, FindingUnit.Meters));
        }
        var brakeDifference = selected.BrakeAtPeakPercent - reference.BrakeAtPeakPercent;
        if (brakeDifference is { } measuredBrakeDifference && Math.Abs(measuredBrakeDifference) >= options.MinimumBrakeDifferencePercent)
            findings.Add(new(FindingKind.BrakeAtPeakDifference, measuredBrakeDifference, FindingUnit.PercentagePoints));
        return findings.AsReadOnly();
    }

    private TelemetrySample? FirstSustained(IEnumerable<TelemetrySample> rows, double startSeconds, Func<TelemetrySample, bool> condition)
    {
        TelemetrySample? first = null;
        foreach (var sample in rows)
        {
            if (sample.TimeSeconds < startSeconds) continue;
            if (!condition(sample))
            {
                first = null;
                continue;
            }
            first ??= sample;
            if (sample.TimeSeconds - first.Value.TimeSeconds >= options.InputPersistenceSeconds) return first;
        }
        return null;
    }
}
