using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;
using ACInputTrace.Core.Playback;
using Xunit;
using static ACInputTrace.Tests.TelemetryTestData;

namespace ACInputTrace.Tests;

public sealed class SessionAnalysisTests
{
    private static readonly TrackSection Corner = new(1, 0.2, 0.8, 0.5, 45);

    [Fact]
    public void CornerReferencesAndMedianUseOnlyVerifiedValidCompleteLaps()
    {
        var best = Lap(1, 8);
        var selected = Lap(2, 10);
        var slower = Lap(3, 12);
        var invalid = Lap(4, 6, valid: false);
        var unknown = Lap(5, 5, valid: null);
        var incomplete = Lap(6, 4, complete: false);
        var report = Analyze(Session([best, selected, slower, invalid, unknown, incomplete]));
        var corner = Assert.Single(report.Corners);
        Assert.Same(best, corner.FastestLap);
        Assert.Equal(3, corner.ValidMeasurements);
        Assert.Equal(1.2, corner.MedianLossSeconds!.Value, 7);
        Assert.Equal(10, report.MedianLapSeconds!.Value);
        Assert.Equal(4, report.LapSpreadSeconds!.Value);
        var comparison = report.Compare(selected, corner)!;
        Assert.Equal(1.2, comparison.LossSeconds, 7);
        Assert.Equal(0.6, comparison.ApproachLossSeconds!.Value, 7);
        Assert.Equal(0.6, comparison.DepartureLossSeconds!.Value, 7);
        Assert.NotNull(report.MeasurementFor(invalid, Corner));
        Assert.True(report.Compare(invalid, corner)!.LossSeconds < 0);
    }

    [Fact]
    public void MissingGatesDoNotBecomeZeroLossOrAReference()
    {
        var partial = new TelemetryLap(1, [Sample(0, 0.4), Sample(0.1, 0.5), Sample(0.2, 0.6)],
            new(TimeSpan.FromSeconds(0.2), true, true), Options);
        var report = Analyze(Session([partial]));
        var corner = Assert.Single(report.Corners);
        Assert.Null(corner.FastestLap);
        Assert.Null(corner.MedianLossSeconds);
        Assert.Null(report.Compare(partial, corner));
    }

    [Fact]
    public void NoValidLapsLeavesPaceAndReferenceUnknown()
    {
        var report = Analyze(Session([Lap(1, valid: null), Lap(2, valid: false)]));
        Assert.Equal(0, report.ValidLapCount);
        Assert.Null(report.MedianLapSeconds);
        Assert.Null(report.LapSpreadSeconds);
        Assert.Null(Assert.Single(report.Corners).FastestLap);
    }

    [Fact]
    public void EvenNumberOfValidLapsUsesTheMedianNotOneMiddleLap()
    {
        var report = Analyze(Session([Lap(1, 8), Lap(2, 10)]));
        Assert.Equal(9, report.MedianLapSeconds!.Value);
        Assert.Equal(0.6, Assert.Single(report.Corners).MedianLossSeconds!.Value, 7);
    }

    [Fact]
    public void RankingsExcludeCornersWithoutTwoValidMeasurements()
    {
        var first = Lap(1, 8);
        var second = Lap(2, 10);
        var session = Session([first, second]) with
        {
            Sections = [TrackSection.FullCircuit, new(1, 0.1, 0.3, 0.2, 20), new(2, 0.3, 0.8, 0.5, 40)]
        };
        var report = Analyze(session);
        Assert.Equal(new[] { 2, 1 }, report.RankCorners(second, true).Select(entry => entry.Corner.Section.Number).ToArray());
        Assert.Equal(new[] { 2, 1 }, report.RankCorners(second, false).Select(entry => entry.Corner.Section.Number).ToArray());
        Assert.Empty(Analyze(Session([first])).RankCorners(first, false));
    }

    [Fact]
    public void CrossSessionGhostRequiresMatchingKnownIdentityAndGeometry()
    {
        var selected = Session([Lap(1)]);
        var other = Session([Lap(1, 8)]);
        var compatibility = new GhostCompatibility(Options);
        Assert.True(compatibility.CanCompare(selected, other));
        Assert.False(compatibility.CanCompare(selected, other with { Identity = other.Identity with { Layout = "other" } }));
        Assert.False(compatibility.CanCompare(selected, other with { Identity = other.Identity with { CarId = "other" } }));
        Assert.False(compatibility.CanCompare(selected, other with { Identity = other.Identity with { TrackId = "" } }));
        Assert.False(compatibility.CanCompare(selected, other with { Track = Circle(radius: 120) }));
    }

    [Fact]
    public void WithoutMetadataEachDetectedPeakWindowIsMeasuredIndependently()
    {
        TrackSection[] candidates =
        [
            TrackSection.FullCircuit, new(1, .1, .3, .2, 20), new(2, .5, .8, .6, -40)
        ];
        var session = Session([Lap(1, 10), Lap(2, 8)]) with
        {
            Sections = SectionCatalog.Create(null, candidates)
        };
        var report = Analyze(session);
        Assert.Equal(2, report.Corners.Count);
        Assert.Equal(new[] { 1, 2 }, report.Corners.Select(corner => corner.Section.Number));
        Assert.All(report.Corners, corner =>
        {
            Assert.Equal(1, Assert.Single(corner.Section.Peaks).Number);
            Assert.Equal(2, corner.ValidMeasurements);
            Assert.Equal(2, corner.FastestLap!.Number);
        });
    }

    [Fact]
    public void SimulatorSectionsMeasureOnlyConfiguredGatesIncludingZeroPeakIntervals()
    {
        var lap = Lap();
        var legacy = Session([lap]);
        var without = Analyze(legacy);
        Assert.Equal(6, Assert.Single(without.Corners).FastestMetrics!.DurationSeconds, 7);
        var map = new TrackSectionMap([new(0, "Complex", .4, .6), new(1, "Straight", .7, .8)]);
        var sections = SectionCatalog.Create(map, legacy.Sections);
        var withMetadata = Analyze(legacy with { SimulatorSections = map, Sections = sections });

        var complex = Assert.Single(withMetadata.Corners.Where(corner => corner.Section.Name == "Complex"));
        Assert.Equal(2, complex.FastestMetrics!.DurationSeconds, 7);
        Assert.Equal(1, Assert.Single(complex.Section.Peaks).Number);
        var straight = Assert.Single(withMetadata.Corners.Where(corner => corner.Section.Name == "Straight"));
        Assert.Empty(straight.Section.Peaks);
        Assert.Equal(1, straight.FastestMetrics!.DurationSeconds, 7);
        Assert.Null(straight.FastestMetrics.ApproachSeconds);
        Assert.Null(straight.FastestMetrics.BrakeAtPeakPercent);
        Assert.Equal(2, withMetadata.Corners.Count);
        Assert.All(withMetadata.Corners, corner => Assert.NotNull(corner.Section.Name));
        Assert.Null(withMetadata.MeasurementFor(lap, Corner));
    }

    private static SessionAnalysis Analyze(RecordingSession session) => new SessionAnalyzer(new(Options)).Analyze(session);

    private static RecordingSession Session(IReadOnlyList<TelemetryLap> laps) =>
        new(new("test", null, "car", "track", "layout"), Circle(), TrackGeometrySource.SessionMatched, laps, [TrackSection.FullCircuit, Corner]);
}
