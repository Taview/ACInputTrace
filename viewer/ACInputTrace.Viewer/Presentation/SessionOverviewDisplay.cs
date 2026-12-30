using System.Windows.Media;
using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;

namespace ACInputTrace.Viewer.Presentation;

public sealed record CornerReview(TelemetryLap Lap, TrackSection Section, TelemetryLap? Reference);
public sealed record HeatmapCell(string Label, Brush Background, string Description, CornerReview? Review);
public sealed record HeatmapRow(string Lap, string LapTime, IReadOnlyList<HeatmapCell> Cells);
public sealed record HeatmapColumn(string Name, string Description);
public sealed record CornerHeatmap(IReadOnlyList<HeatmapColumn> Columns, IReadOnlyList<HeatmapRow> Rows);
public sealed record CornerPriority(string Title, string TypicalLoss, string SelectedLoss, string Details, CornerReview? Review)
{
    public bool CanReview => Review is not null;
}

public sealed class SessionOverviewDisplay
{
    private readonly SessionAnalysis analysis;

    public SessionOverviewDisplay(SessionAnalysis analysis)
    {
        this.analysis = analysis;
        var session = analysis.Session;
        Summary =
        [
            new("Best valid lap", session.BestLap is { } best ? $"L{best.Number} · {FormatLapTime(best.Result.Time.TotalSeconds)}" : "—"),
            new("Median valid lap", FormatLapTime(analysis.MedianLapSeconds)),
            new("Valid / recorded", $"{analysis.ValidLapCount} / {session.Laps.Count}"),
            new("Valid lap spread", analysis.LapSpreadSeconds is { } spread ? $"{spread:F3} s" : "—")
        ];

        var columns = analysis.Corners.Select(corner => new HeatmapColumn(corner.Section.Name,
            corner.FastestLap is { } reference
                ? $"{corner.Section.Name} · fastest valid L{reference.Number} ({corner.FastestMetrics!.DurationSeconds:F3} s)\n{corner.ValidMeasurements} measured valid laps"
                : $"{corner.Section.Name} · no verified reference")).ToArray();
        var rows = session.Laps.Select(lap => new HeatmapRow(
            new LapChoice(lap).ShortLabel + (ReferenceEquals(lap, session.BestLap) ? " · best" : ""),
            FormatLapTime(lap.Result.IsComplete ? lap.Result.Time.TotalSeconds : null),
            analysis.Corners.Select(corner => CreateCell(lap, corner)).ToArray())).ToArray();
        Heatmap = new(columns, rows);
    }

    public IReadOnlyList<FindingDisplay> Summary { get; }
    public CornerHeatmap Heatmap { get; }

    public string DescribeSelection(TelemetryLap? lap)
    {
        if (lap is null) return "Select a lap.";
        if (!lap.Result.IsReferenceEligible)
            return $"L{lap.Number}* is not verified valid and complete; shown for inspection only.";
        var best = analysis.Session.BestLap;
        return best is null ? $"Selected L{lap.Number}" :
            $"Selected L{lap.Number} · {FormatLapTime(lap.Result.Time.TotalSeconds)} · {Signed((lap.Result.Time - best.Result.Time).TotalSeconds)} s vs session best";
    }

    public IReadOnlyList<CornerPriority> Priorities(TelemetryLap? selectedLap, bool rankBySelectedLap) =>
        analysis.RankCorners(selectedLap, rankBySelectedLap)
            .Select(entry => CreatePriority(entry.Corner, entry.Comparison, selectedLap)).ToArray();

    private HeatmapCell CreateCell(TelemetryLap lap, CornerSummary corner)
    {
        var comparison = analysis.Compare(lap, corner);
        var metrics = analysis.MeasurementFor(lap, corner.Section);
        var review = metrics is null ? null : new CornerReview(lap, corner.Section, corner.FastestLap);
        var description = metrics is null ? "Section gates missing or discontinuous." :
            corner.FastestLap is null ? "No verified valid reference." :
            $"{corner.Section.Name} · L{lap.Number}: {metrics.DurationSeconds:F3} s · reference L{corner.FastestLap.Number}";
        if (!lap.Result.IsReferenceEligible) description += " · lap not verified valid and complete";
        return new(comparison is null ? "—" : Signed(comparison.LossSeconds),
            CornerHeatmapPalette.ForLoss(comparison?.LossSeconds, lap.Result.IsReferenceEligible), description, review);
    }

    private static CornerPriority CreatePriority(CornerSummary corner, CornerComparison? comparison, TelemetryLap? lap)
    {
        var details = lap?.Result.IsReferenceEligible != true ? "Select a verified valid lap for phase comparison." :
            comparison is null ? "Selected lap has no continuous measurement for this section." :
            $"Entry → peak {Signed(comparison.ApproachLossSeconds)} s · peak → exit {Signed(comparison.DepartureLossSeconds)} s\n" +
            $"Min speed {Signed(comparison.MinimumSpeedDifferenceKph, "0.0")} km/h · exit speed {Signed(comparison.ExitSpeedDifferenceKph, "0.0")} km/h · brake at peak {Signed(comparison.BrakeAtPeakDifferencePercentagePoints, "0.0")} pp";
        var review = lap is not null && comparison is not null ? new CornerReview(lap, corner.Section, corner.FastestLap) : null;
        return new($"{corner.Section.Name} · reference L{corner.FastestLap!.Number}",
            $"Median +{corner.MedianLossSeconds:F3} s",
            comparison is null ? "Selected —" : $"Selected {Signed(comparison.LossSeconds)} s",
            details, review);
    }

    private static string Signed(double value, string precision = "0.000") =>
        value.ToString($"+{precision};-{precision};{precision}");

    private static string FormatLapTime(double? seconds) => seconds is { } value
        ? TimeSpan.FromSeconds(value).ToString(@"mm\:ss\.fff") : "—";
}

internal static class CornerHeatmapPalette
{
    public const double SmallLossSeconds = 0.05;
    public const double ModerateLossSeconds = 0.15;
    public const double LargeLossSeconds = 0.30;
    public static Brush Best { get; } = MakeBrush("#205D49");
    public static Brush Small { get; } = MakeBrush("#455F40");
    public static Brush Moderate { get; } = MakeBrush("#79572B");
    public static Brush Large { get; } = MakeBrush("#893C47");
    public static Brush Unknown { get; } = MakeBrush("#293847");

    public static string Legend => $"Green ≤ {SmallLossSeconds:F2}s  ·  Olive < {ModerateLossSeconds:F2}s  ·  Amber < {LargeLossSeconds:F2}s  ·  Red ≥ {LargeLossSeconds:F2}s  ·  Gray: unverified / missing";

    public static Brush ForLoss(double? loss, bool eligible) => !eligible || loss is null ? Unknown :
        loss <= SmallLossSeconds ? Best : loss < ModerateLossSeconds ? Small : loss < LargeLossSeconds ? Moderate : Large;

    private static Brush MakeBrush(string value)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        brush.Freeze();
        return brush;
    }
}
