using ACInputTrace.Viewer.Resources;
using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;

namespace ACInputTrace.Viewer.Presentation;

public sealed record CornerReview(TelemetryLap Lap, TrackSection Section, TelemetryLap? Reference);
public sealed record HeatmapCell(string Label, double? LossSeconds, HeatmapLossBand LossBand, string Description, CornerReview? Review);
public sealed record HeatmapRow(int LapNumber, string Lap, double? LapTimeSeconds, string LapTime, IReadOnlyList<HeatmapCell> Cells);
public sealed record HeatmapColumn(string Name, string Description, SectionGroupLabel? Group);
public sealed record CornerHeatmap(IReadOnlyList<HeatmapColumn> Columns, IReadOnlyList<HeatmapRow> Rows, IReadOnlyList<SectionHeaderSpan> SectionHeaders);
public sealed record CornerPriority(string Title, string TypicalLoss, string SelectedLoss, string Details, CornerReview? Review)
{
    public bool CanReview => Review is not null;
}

public sealed class SessionOverviewDisplay
{
    private readonly SessionAnalysis analysis;
    private readonly SectionDisplay labels;

    public SessionOverviewDisplay(SessionAnalysis analysis, SectionDisplay labels)
    {
        this.analysis = analysis;
        this.labels = labels;
        var session = analysis.Session;
        Summary =
        [
            new(UiText.BestValidLap, session.BestLap is { } best ? $"L{best.Number} · {FormatLapTime(best.Result.Time.TotalSeconds)}" : UiText.NotAvailable),
            new(UiText.MedianValidLap, FormatLapTime(analysis.MedianLapSeconds)),
            new(UiText.ValidRecorded, $"{analysis.ValidLapCount} / {session.Laps.Count}"),
            new(UiText.ValidLapSpread, analysis.LapSpreadSeconds is { } spread ? $"{spread:F3} s" : UiText.NotAvailable)
        ];

        var columns = analysis.Corners.Select(corner =>
        {
            var label = labels.For(corner.Section);
            var description = corner.FastestLap is { } reference
                ? string.Format(UiText.ReferenceColumn, label.Description, reference.Number, corner.FastestMetrics!.DurationSeconds, corner.ValidMeasurements)
                : string.Format(UiText.MissingReferenceColumn, label.Description);
            return new HeatmapColumn(label.OrdinalLabel, description, label.Group);
        }).ToArray();
        var rows = session.Laps.OrderBy(lap => lap.Number).Select(lap =>
        {
            double? seconds = lap.Result.IsComplete ? lap.Result.Time.TotalSeconds : null;
            return new HeatmapRow(lap.Number,
                new LapChoice(lap).ShortLabel + (ReferenceEquals(lap, session.BestLap) ? UiText.BestSuffix : ""),
                seconds, FormatLapTime(seconds),
                analysis.Corners.Select(corner => CreateCell(lap, corner)).ToArray());
        }).ToArray();
        Heatmap = new(columns, rows, SectionHeaderSpan.Create(columns.Select(column => column.Group).ToArray()));
    }

    public IReadOnlyList<FindingDisplay> Summary { get; }
    public CornerHeatmap Heatmap { get; }

    public string DescribeSelection(TelemetryLap? lap)
    {
        if (lap is null) return UiText.SelectLap;
        if (!lap.Result.IsReferenceEligible)
            return string.Format(UiText.UnverifiedSelection, lap.Number);
        var best = analysis.Session.BestLap;
        return best is null ? string.Format(UiText.SelectedLap, lap.Number) :
            string.Format(UiText.SelectedLapSummary, lap.Number, FormatLapTime(lap.Result.Time.TotalSeconds), Signed((lap.Result.Time - best.Result.Time).TotalSeconds));
    }

    public IReadOnlyList<CornerPriority> Priorities(TelemetryLap? selectedLap, bool rankBySelectedLap) =>
        analysis.RankCorners(selectedLap, rankBySelectedLap)
            .Select(entry => CreatePriority(entry.Corner, entry.Comparison, selectedLap)).ToArray();

    private HeatmapCell CreateCell(TelemetryLap lap, CornerSummary corner)
    {
        var comparison = analysis.Compare(lap, corner);
        var metrics = analysis.MeasurementFor(lap, corner.Section);
        var review = metrics is null ? null : new CornerReview(lap, corner.Section, corner.FastestLap);
        var description = metrics is null ? UiText.MissingSectionGates :
            corner.FastestLap is null ? UiText.NoVerifiedReference :
            string.Format(UiText.HeatmapCellDetails, labels.For(corner.Section).Description, lap.Number, metrics.DurationSeconds, corner.FastestLap.Number);
        if (metrics?.IsReferenceEligible != true) description += UiText.UnverifiedLapSuffix;
        return new(comparison is null ? UiText.NotAvailable : Signed(comparison.LossSeconds),
            comparison?.LossSeconds, CornerHeatmapScale.ForLoss(comparison?.LossSeconds, metrics?.IsReferenceEligible == true), description, review);
    }

    private CornerPriority CreatePriority(CornerSummary corner, CornerComparison? comparison, TelemetryLap? lap)
    {
        var details = lap?.Result.IsReferenceEligible != true ? UiText.SelectValidLap :
            comparison is null ? UiText.MissingSelectedMeasurement :
            string.Format(UiText.SectionSpeedComparison, Signed(comparison.MinimumSpeedDifferenceKph, "0.0"), Signed(comparison.ExitSpeedDifferenceKph, "0.0"));
        if (comparison?.ApproachLossSeconds is { } approach && comparison.DepartureLossSeconds is { } departure)
            details = string.Format(UiText.PhaseComparison, Signed(approach), Signed(departure)) + details;
        if (comparison?.BrakeAtPeakDifferencePercentagePoints is { } brake)
            details += string.Format(UiText.SectionBrakeComparison, Signed(brake, "0.0"));
        if (comparison is { SelectedMetrics.IsReferenceEligible: false })
            details += UiText.UnverifiedLapSuffix;
        var review = lap is not null && comparison is not null ? new CornerReview(lap, corner.Section, corner.FastestLap) : null;
        return new(string.Format(UiText.CornerReference, labels.For(corner.Section).Name, corner.FastestLap!.Number),
            string.Format(UiText.MedianLoss, corner.MedianLossSeconds),
            comparison is null ? UiText.SelectedUnavailable : string.Format(UiText.SelectedLoss, Signed(comparison.LossSeconds)),
            details, review);
    }

    private static string Signed(double value, string precision = "0.000") =>
        value.ToString($"+{precision};-{precision};{precision}");

    private static string FormatLapTime(double? seconds) => seconds is { } value
        ? TimeSpan.FromSeconds(value).ToString(@"mm\:ss\.fff") : UiText.NotAvailable;
}

public enum HeatmapLossBand { Best, Small, Moderate, Large, Unknown }

internal static class CornerHeatmapScale
{
    public const double SmallLossSeconds = 0.05;
    public const double ModerateLossSeconds = 0.15;
    public const double LargeLossSeconds = 0.30;

    public static string Legend => string.Format(UiText.HeatmapLegend, SmallLossSeconds, ModerateLossSeconds, LargeLossSeconds);

    public static HeatmapLossBand ForLoss(double? loss, bool eligible) => !eligible || loss is null ? HeatmapLossBand.Unknown :
        loss <= SmallLossSeconds ? HeatmapLossBand.Best : loss < ModerateLossSeconds ? HeatmapLossBand.Small :
        loss < LargeLossSeconds ? HeatmapLossBand.Moderate : HeatmapLossBand.Large;

}
