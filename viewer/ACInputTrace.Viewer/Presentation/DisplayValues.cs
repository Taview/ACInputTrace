using ACInputTrace.Viewer.Resources;
using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;
using ACInputTrace.Core.Playback;

namespace ACInputTrace.Viewer.Presentation;

public sealed record LapChoice(TelemetryLap Lap)
{
    public string Label => Describe(Lap.Number, Lap.Result);
    public string ShortLabel => ShortName(Lap.Number, Lap.Result);
    public static string Describe(int number, LapResult result) => $"{ShortName(number, result)} · {result.Time:mm\\:ss\\.fff}";
    private static string ShortName(int number, LapResult result) => $"L{number}{(result.IsReferenceEligible ? "" : "*")}";
}

/// <summary>Preserves numeric values for sorting; display formatting never determines order.</summary>
public sealed record SectionRow(TelemetryLap Recording, SectionMetrics? Measurement,
    SectionMetrics? Reference, double TrackLengthMeters, double EntryProgress)
{
    public int LapNumber => Recording.Number;
    public double? DurationSeconds => Measurement?.DurationSeconds;
    public double? DeltaSeconds => Measurement?.DurationSeconds - Reference?.DurationSeconds;
    public double? EntrySpeedKph => Measurement?.EntrySpeedKph;
    public double? MinimumSpeedKph => Measurement?.MinimumSpeedKph;
    public double? ExitSpeedKph => Measurement?.ExitSpeedKph;
    public double? BrakeOnsetMeters => Measurement?.BrakingAtEntry == true
        ? EntryProgress * TrackLengthMeters : Measurement?.BrakeOnsetProgress * TrackLengthMeters;
    public double? PeakBrakePercent => Measurement?.PeakBrakePercent;
    public double? BrakeAtMarkerPercent => Measurement?.BrakeAtPeakPercent;
    public double? ThrottlePickupMeters => Measurement?.ThrottlePickupProgress * TrackLengthMeters;

    public string Lap => Measurement is { IsReferenceEligible: false } && Recording.Result.IsReferenceEligible
        ? new LapChoice(Recording).ShortLabel + "*" : new LapChoice(Recording).ShortLabel;
    public string Time => Format(DurationSeconds, "F3");
    public string Delta => Format(DeltaSeconds, "+0.000;-0.000;0.000");
    public string Entry => Format(EntrySpeedKph, "F1");
    public string Minimum => Format(MinimumSpeedKph, "F1");
    public string Exit => Format(ExitSpeedKph, "F1");
    public string BrakeOnset => Measurement?.BrakingAtEntry == true ? UiText.AtEntry : Format(BrakeOnsetMeters, "F1");
    public string PeakBrake => Format(PeakBrakePercent, "F1");
    public string BrakeAtMarker => Format(BrakeAtMarkerPercent, "F1");
    public string ThrottlePickup => Format(ThrottlePickupMeters, "F1");

    private static string Format(double? value, string format) => value?.ToString(format) ?? UiText.NotAvailable;
}

public sealed record PeakRow(SectionPeak Peak, double TrackLengthMeters, PeakPassage? Selected, PeakPassage? Ghost)
{
    public int Number => Peak.Number;
    public string Label => string.Format(UiText.PeakNumberFormat, Number);
    public double ProgressMeters => Peak.Progress * TrackLengthMeters;
    public double? SelectedSeconds => Selected?.ElapsedSeconds;
    public double? GhostSeconds => Ghost?.ElapsedSeconds;
    public double? DeltaSeconds => SelectedSeconds - GhostSeconds;
    public double? SelectedSpeed => Selected?.SpeedKph;
    public double? GhostSpeed => Ghost?.SpeedKph;
    public double? SelectedBrake => Selected?.BrakePercent;
    public double? GhostBrake => Ghost?.BrakePercent;
}

public sealed record FindingDisplay(string Title, string Value)
{
    public static FindingDisplay From(DiagnosticFinding finding)
    {
        var precision = finding.Unit == FindingUnit.Seconds ? "0.000" : "0.0";
        var unit = finding.Unit switch
        {
            FindingUnit.Seconds => "s",
            FindingUnit.KilometersPerHour => "km/h",
            FindingUnit.Meters => "m",
            FindingUnit.PercentagePoints => "pp",
            _ => ""
        };
        var title = finding.Kind switch
        {
            FindingKind.ApproachTimeDifference => UiText.ApproachTimeDifference,
            FindingKind.DepartureTimeDifference => UiText.DepartureTimeDifference,
            FindingKind.ExitSpeedDifference => UiText.ExitSpeed,
            FindingKind.BrakeOnsetDifference => UiText.BrakeOnsetDifference,
            FindingKind.BrakeAtPeakDifference => UiText.BrakeAtCurvaturePeak,
            _ => throw new ArgumentOutOfRangeException(nameof(finding))
        };
        return new(title, finding.Difference.ToString($"+{precision};-{precision};{precision}") + " " + unit);
    }
}

public enum DeltaDirection { Unavailable, Equal, Loss, Gain }

public readonly record struct DeltaReadout(string Text, DeltaDirection Direction)
{
    public static DeltaReadout From(double? seconds)
    {
        if (seconds is not { } value || !double.IsFinite(value))
            return new(UiText.NotAvailable, DeltaDirection.Unavailable);

        // Classify at the same precision as the readout, so zero never looks like a gain or loss.
        var rounded = Math.Round(value, 3, MidpointRounding.AwayFromZero);
        var direction = rounded > 0 ? DeltaDirection.Loss : rounded < 0 ? DeltaDirection.Gain : DeltaDirection.Equal;
        return new(rounded.ToString("+0.000;-0.000;0.000") + " s", direction);
    }
}

public sealed record FrameReadout(
    string Speed, string GhostSpeed, string Brake, string GhostBrake, string Throttle, string GhostThrottle,
    string Steering, string Gear, string Distance, string LeftMargin, string RightMargin, string Slip,
    string GhostSlip, string GForce, DeltaReadout LapDelta, DeltaReadout SectionDelta, string Time)
{
    public static FrameReadout Empty { get; } = new(UiText.NotAvailable, UiText.NotAvailable, UiText.NotAvailable, UiText.NotAvailable, UiText.NotAvailable, UiText.NotAvailable, UiText.NotAvailable, UiText.NotAvailable, UiText.NotAvailable,
        UiText.NotAvailable, UiText.NotAvailable, UiText.NotAvailable, UiText.NotAvailable, UiText.NotAvailable, DeltaReadout.From(null), DeltaReadout.From(null), UiText.NotAvailable);

    public static FrameReadout From(ReplayFrame frame, double trackLengthMeters, double time)
    {
        var sample = frame.Selected;
        var ghost = frame.Ghost;
        return new($"{sample.SpeedKph:F0} km/h", Number(ghost?.SpeedKph, "F0", " km/h"),
            $"{sample.BrakePercent:F1}%", Number(ghost?.BrakePercent, "F1", "%"),
            $"{sample.ThrottlePercent:F1}%", Number(ghost?.ThrottlePercent, "F1", "%"),
            $"{sample.SteeringDegrees:F1}°", sample.Gear.ToString(), $"{sample.Progress * trackLengthMeters:F1} m",
            $"{frame.Margins.LeftMeters:F2} m", $"{frame.Margins.RightMeters:F2} m",
            Number(frame.Motion.SideslipDegrees, "F1", "°"), Number(frame.GhostMotion?.SideslipDegrees, "F1", "°"),
            $"{Number(frame.Motion.LongitudinalG, "F2")} / {Number(frame.Motion.LateralG, "F2")}",
            DeltaReadout.From(frame.LapDeltaSeconds), DeltaReadout.From(frame.SectionDeltaSeconds), TimeSpan.FromSeconds(time).ToString(@"mm\:ss\.fff"));
    }

    private static string Number(double? value, string format, string suffix = "") =>
        value is { } number ? number.ToString(format) + suffix : UiText.NotAvailable;
}
