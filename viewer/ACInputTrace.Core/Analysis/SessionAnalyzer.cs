using ACInputTrace.Core.Model;

namespace ACInputTrace.Core.Analysis;

public sealed record CornerSummary(TrackSection Section, TelemetryLap? FastestLap, SectionMetrics? FastestMetrics,
    int ValidMeasurements, double? MedianLossSeconds);

public sealed record RankedCorner(CornerSummary Corner, CornerComparison? Comparison);

public sealed record CornerComparison(CornerSummary Corner, SectionMetrics SelectedMetrics, SectionMetrics ReferenceMetrics)
{
    public double LossSeconds => SelectedMetrics.DurationSeconds - ReferenceMetrics.DurationSeconds;
    public double ApproachLossSeconds => SelectedMetrics.ApproachSeconds - ReferenceMetrics.ApproachSeconds;
    public double DepartureLossSeconds => SelectedMetrics.DepartureSeconds - ReferenceMetrics.DepartureSeconds;
    public double MinimumSpeedDifferenceKph => SelectedMetrics.MinimumSpeedKph - ReferenceMetrics.MinimumSpeedKph;
    public double ExitSpeedDifferenceKph => SelectedMetrics.ExitSpeedKph - ReferenceMetrics.ExitSpeedKph;
    public double BrakeAtPeakDifferencePercentagePoints => SelectedMetrics.BrakeAtPeakPercent - ReferenceMetrics.BrakeAtPeakPercent;
}

/// <summary>Session-local measurements; invalid laps are inspectable but never used as performance references.</summary>
public sealed class SessionAnalysis
{
    private readonly IReadOnlyDictionary<(TelemetryLap Lap, TrackSection Section), SectionMetrics?> measurements;

    internal SessionAnalysis(RecordingSession session, IReadOnlyList<CornerSummary> corners,
        IReadOnlyDictionary<(TelemetryLap, TrackSection), SectionMetrics?> measurements,
        int validLapCount, double? medianLapSeconds, double? lapSpreadSeconds,
        IReadOnlyList<SectionPeakGroup>? sectionPeakGroups)
    {
        Session = session;
        Corners = corners;
        this.measurements = measurements;
        ValidLapCount = validLapCount;
        MedianLapSeconds = medianLapSeconds;
        LapSpreadSeconds = lapSpreadSeconds;
        SectionPeakGroups = sectionPeakGroups;
    }

    public RecordingSession Session { get; }
    public IReadOnlyList<CornerSummary> Corners { get; }
    /// <summary>Null when simulator section metadata is unavailable; otherwise includes every region.</summary>
    public IReadOnlyList<SectionPeakGroup>? SectionPeakGroups { get; }
    public int ValidLapCount { get; }
    public double? MedianLapSeconds { get; }
    public double? LapSpreadSeconds { get; }

    public SectionMetrics? MeasurementFor(TelemetryLap lap, TrackSection section) =>
        measurements.GetValueOrDefault((lap, section));

    public CornerComparison? Compare(TelemetryLap lap, CornerSummary corner) =>
        MeasurementFor(lap, corner.Section) is { } selected && corner.FastestMetrics is { } reference
            ? new(corner, selected, reference) : null;

    public IReadOnlyList<RankedCorner> RankCorners(TelemetryLap? selectedLap, bool rankBySelectedLap)
    {
        var ranked = Corners.Where(corner => corner.ValidMeasurements >= 2 && corner.MedianLossSeconds.HasValue)
            .Select(corner => new RankedCorner(corner, selectedLap is null ? null : Compare(selectedLap, corner)));
        var canRankSelected = rankBySelectedLap && selectedLap?.Result.IsReferenceEligible == true;
        if (canRankSelected)
            ranked = ranked.Where(entry => entry.Comparison is not null);
        return ranked.OrderByDescending(entry => canRankSelected
                ? entry.Comparison!.LossSeconds : entry.Corner.MedianLossSeconds!.Value)
            .ThenBy(entry => entry.Corner.Section.Number).ToArray();
    }
}

public sealed class SessionAnalyzer(SectionAnalyzer sectionAnalyzer)
{
    public SessionAnalysis Analyze(RecordingSession session, CancellationToken cancellationToken = default)
    {
        var measurements = new Dictionary<(TelemetryLap, TrackSection), SectionMetrics?>();
        var corners = new List<CornerSummary>();
        foreach (var section in session.Sections.Where(section => section.Number != 0))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var validMeasurements = new List<(TelemetryLap Lap, SectionMetrics Metrics)>();
            foreach (var lap in session.Laps)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var metrics = sectionAnalyzer.Measure(lap, section);
                measurements.Add((lap, section), metrics);
                if (lap.Result.IsReferenceEligible && metrics is not null)
                    validMeasurements.Add((lap, metrics));
            }

            var ordered = validMeasurements.OrderBy(entry => entry.Metrics.DurationSeconds)
                .ThenBy(entry => entry.Lap.Number).ToArray();
            if (ordered.Length == 0)
            {
                corners.Add(new(section, null, null, 0, null));
                continue;
            }

            var fastest = ordered[0];
            var medianLoss = Median(ordered.Select(entry => entry.Metrics.DurationSeconds).ToArray()) -
                fastest.Metrics.DurationSeconds;
            corners.Add(new(section, fastest.Lap, fastest.Metrics, ordered.Length, medianLoss));
        }

        var validTimes = session.Laps.Where(lap => lap.Result.IsReferenceEligible)
            .Select(lap => lap.Result.Time.TotalSeconds).Order().ToArray();
        var sectionPeakGroups = session.SimulatorSections is { } map
            ? SectionPeakGrouping.Group(map, session.Sections) : null;
        return new(session, corners.AsReadOnly(), measurements, validTimes.Length,
            validTimes.Length == 0 ? null : Median(validTimes),
            validTimes.Length < 2 ? null : validTimes[^1] - validTimes[0], sectionPeakGroups);
    }

    private static double Median(double[] sortedValues)
    {
        var middle = sortedValues.Length / 2;
        return sortedValues.Length % 2 == 0
            ? (sortedValues[middle - 1] + sortedValues[middle]) / 2
            : sortedValues[middle];
    }
}
