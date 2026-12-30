using ACInputTrace.Core.Model;

namespace ACInputTrace.Core.Analysis;

public sealed record SectionMetrics(
    double DurationSeconds, double EntrySpeedKph, double MinimumSpeedKph, double ExitSpeedKph,
    double PeakBrakePercent, double BrakeAtPeakPercent, double? BrakeOnsetProgress, bool BrakingAtEntry,
    double? ThrottlePickupProgress, double ApproachSeconds, double DepartureSeconds);

public enum FindingKind { ApproachTimeDifference, DepartureTimeDifference, ExitSpeedDifference, BrakeOnsetDifference, BrakeAtPeakDifference }
public enum FindingUnit { Seconds, KilometersPerHour, Meters, PercentagePoints }

/// <summary>Measured comparisons, not causal judgments about driver intent or grip.</summary>
public sealed record DiagnosticFinding(FindingKind Kind, double Difference, FindingUnit Unit);

public sealed class SectionAnalyzer(AnalysisOptions options)
{
    public SectionMetrics? Measure(TelemetryLap lap, TrackSection section)
    {
        if (section.CurvaturePeakProgress is not { } peak ||
            lap.GetContinuousSectionSamples(section) is not { } rows ||
            !lap.TryAtProgress(peak, out var marker))
            return null;

        var entry = rows[0];
        var exit = rows[^1];
        if (marker.TimeSeconds < entry.TimeSeconds || marker.TimeSeconds > exit.TimeSeconds)
            return null;

        var brakingAtEntry = entry.BrakePercent >= options.BrakeThresholdPercent;
        var brake = brakingAtEntry ? null : FirstSustained(rows, entry.TimeSeconds, sample => sample.BrakePercent >= options.BrakeThresholdPercent);
        var throttle = FirstSustained(rows, marker.TimeSeconds, sample => sample.ThrottlePercent >= options.ThrottleThresholdPercent);
        return new(exit.TimeSeconds - entry.TimeSeconds, entry.SpeedKph, rows.Min(sample => sample.SpeedKph),
            exit.SpeedKph, rows.Max(sample => sample.BrakePercent), marker.BrakePercent, brake?.Progress,
            brakingAtEntry, throttle?.Progress, marker.TimeSeconds - entry.TimeSeconds, exit.TimeSeconds - marker.TimeSeconds);
    }

    public IReadOnlyList<DiagnosticFinding> Compare(SectionMetrics selected, SectionMetrics reference, double lengthMeters)
    {
        var findings = new List<DiagnosticFinding>
        {
            new(FindingKind.ApproachTimeDifference, selected.ApproachSeconds - reference.ApproachSeconds, FindingUnit.Seconds),
            new(FindingKind.DepartureTimeDifference, selected.DepartureSeconds - reference.DepartureSeconds, FindingUnit.Seconds)
        };
        var exitSpeed = selected.ExitSpeedKph - reference.ExitSpeedKph;
        if (Math.Abs(exitSpeed) >= options.MinimumExitSpeedDifferenceKph)
            findings.Add(new(FindingKind.ExitSpeedDifference, exitSpeed, FindingUnit.KilometersPerHour));
        if (selected.BrakeOnsetProgress is { } selectedBrake && reference.BrakeOnsetProgress is { } referenceBrake)
        {
            var difference = (selectedBrake - referenceBrake) * lengthMeters;
            if (Math.Abs(difference) >= options.MinimumBrakeOnsetDifferenceMeters)
                findings.Add(new(FindingKind.BrakeOnsetDifference, difference, FindingUnit.Meters));
        }
        var brakeDifference = selected.BrakeAtPeakPercent - reference.BrakeAtPeakPercent;
        if (Math.Abs(brakeDifference) >= options.MinimumBrakeDifferencePercent)
            findings.Add(new(FindingKind.BrakeAtPeakDifference, brakeDifference, FindingUnit.PercentagePoints));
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
