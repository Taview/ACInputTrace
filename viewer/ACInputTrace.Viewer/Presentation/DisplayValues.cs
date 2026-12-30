using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;
using ACInputTrace.Core.Playback;

namespace ACInputTrace.Viewer.Presentation;

public sealed record LapChoice(TelemetryLap? Lap, RecordingSession? SourceSession = null)
{
    public string Label => Lap is null ? "Off" : $"L{Lap.Number} · {Lap.Result.Time:mm\\:ss\\.fff}{(Lap.Result.IsReferenceEligible ? "" : " *")}";
    public string GhostLabel => SourceSession is null ? Label :
        $"{Label} · {SourceSession.Identity.RecordedAt?.ToString("yyyy-MM-dd HH:mm:ss") ?? SourceSession.Identity.Id}";
    public string ShortLabel => Lap is null ? "Off" : $"L{Lap.Number}{(Lap.Result.IsReferenceEligible ? "" : "*")}";
}

public sealed record SectionRow(string Lap, string Time, string Delta, string Entry, string Minimum,
    string Exit, string BrakeOnset, string PeakBrake, string BrakeAtMarker, string ThrottlePickup)
{
    public static SectionRow From(TelemetryLap lap, SectionMetrics? metrics, SectionMetrics? best, double length)
    {
        if (metrics is null) return new(new LapChoice(lap).ShortLabel, "—", "—", "—", "—", "—", "—", "—", "—", "—");
        return new(new LapChoice(lap).ShortLabel, $"{metrics.DurationSeconds:F3}",
            best is null ? "—" : FormatSigned(metrics.DurationSeconds - best.DurationSeconds, "0.000"),
            $"{metrics.EntrySpeedKph:F1}", $"{metrics.MinimumSpeedKph:F1}", $"{metrics.ExitSpeedKph:F1}",
            metrics.BrakingAtEntry ? "At entry" : Format(metrics.BrakeOnsetProgress * length, "F1"),
            $"{metrics.PeakBrakePercent:F1}", $"{metrics.BrakeAtPeakPercent:F1}", Format(metrics.ThrottlePickupProgress * length, "F1"));
    }

    private static string Format(double? value, string format) => value?.ToString(format) ?? "—";
    private static string FormatSigned(double value, string format) => value.ToString("+" + format + ";-" + format + ";" + format);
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
        return new(finding.Label, finding.Difference.ToString($"+{precision};-{precision};{precision}") + " " + unit);
    }
}

public sealed record FrameReadout(
    string Speed, string GhostSpeed, string Brake, string GhostBrake, string Throttle, string GhostThrottle,
    string Steering, string Gear, string Distance, string LeftMargin, string RightMargin, string Slip,
    string GhostSlip, string GForce, string Delta, string Time)
{
    public static FrameReadout Empty { get; } = new("—", "—", "—", "—", "—", "—", "—", "—", "—",
        "—", "—", "—", "—", "—", "—", "—");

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
            Number(frame.DeltaSeconds, "+0.000;-0.000;0.000", " s"), TimeSpan.FromSeconds(time).ToString(@"mm\:ss\.fff"));
    }

    private static string Number(double? value, string format, string suffix = "") =>
        value is { } number ? number.ToString(format) + suffix : "—";
}
