using ACInputTrace.Core.Model;

namespace ACInputTrace.Core.Analysis;

public sealed record SectionMetrics(
    double DurationSeconds, double EntrySpeedKph, double MinimumSpeedKph, double ExitSpeedKph,
    double PeakBrakePercent, double BrakeAtPeakPercent, double? BrakeOnsetProgress, bool BrakingAtEntry,
    double? ThrottlePickupProgress, double ApproachSeconds, double DepartureSeconds);

public enum FindingKind { TimeDifference, ExitSpeedDifference, BrakeOnsetDifference, BrakeAtPeakDifference }
public enum FindingUnit { Seconds, KilometersPerHour, Meters, PercentagePoints }

/// <summary>Measured comparisons, not causal judgments about driver intent or grip.</summary>
public sealed record DiagnosticFinding(FindingKind Kind, string Label, double Difference, FindingUnit Unit);

public sealed class SectionAnalyzer(AnalysisOptions options)
{
    public SectionMetrics? Measure(TelemetryLap lap, TrackSection section)
    {
        if (section.CurvaturePeakProgress is not { } peak ||
            !lap.TryAtProgress(section.EntryProgress, out var entry) ||
            !lap.TryAtProgress(section.ExitProgress, out var exit) ||
            !lap.TryAtProgress(peak, out var marker) ||
            exit.TimeSeconds <= entry.TimeSeconds || marker.TimeSeconds < entry.TimeSeconds || marker.TimeSeconds > exit.TimeSeconds)
            return null;

        var rows = new List<TelemetrySample> { entry };
        var firstIndex = lap.FindTimeIndex(entry.TimeSeconds);
        var lastIndex = lap.FindTimeIndex(exit.TimeSeconds);
        for (var index = firstIndex + 1; index <= lastIndex; index++)
        {
            var sample = lap.Samples[index];
            if (sample.TimeSeconds > entry.TimeSeconds && sample.TimeSeconds < exit.TimeSeconds)
                rows.Add(sample);
        }
        rows.Add(exit);
        for (var index = 1; index < rows.Count; index++)
            if (!lap.IsContinuous(rows[index - 1], rows[index])) return null;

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
            new(FindingKind.TimeDifference, "Entry → curvature peak", selected.ApproachSeconds - reference.ApproachSeconds, FindingUnit.Seconds),
            new(FindingKind.TimeDifference, "Curvature peak → exit", selected.DepartureSeconds - reference.DepartureSeconds, FindingUnit.Seconds)
        };
        var exitSpeed = selected.ExitSpeedKph - reference.ExitSpeedKph;
        if (Math.Abs(exitSpeed) >= options.MinimumExitSpeedDifferenceKph)
            findings.Add(new(FindingKind.ExitSpeedDifference, "Exit speed", exitSpeed, FindingUnit.KilometersPerHour));
        if (selected.BrakeOnsetProgress is { } selectedBrake && reference.BrakeOnsetProgress is { } referenceBrake)
        {
            var difference = (selectedBrake - referenceBrake) * lengthMeters;
            if (Math.Abs(difference) >= options.MinimumBrakeOnsetDifferenceMeters)
                findings.Add(new(FindingKind.BrakeOnsetDifference, "Brake onset (+ later)", difference, FindingUnit.Meters));
        }
        var brakeDifference = selected.BrakeAtPeakPercent - reference.BrakeAtPeakPercent;
        if (Math.Abs(brakeDifference) >= options.MinimumBrakeDifferencePercent)
            findings.Add(new(FindingKind.BrakeAtPeakDifference, "Brake at curvature peak", brakeDifference, FindingUnit.PercentagePoints));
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
