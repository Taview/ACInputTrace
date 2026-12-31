using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;
using ACInputTrace.Core.Playback;
using Xunit;
using static ACInputTrace.Tests.TelemetryTestData;

namespace ACInputTrace.Tests;

public sealed class SectionTimeComparisonTests
{
    private static readonly TrackSection Section = new(1, 0.235, 0.765, 0.5, 45);

    [Fact]
    public void StartsAtZeroAndEndsAtTheDifferenceBetweenSectionDurations()
    {
        var selected = Lap(1, 10);
        var ghost = Lap(2, 8);
        var comparison = SectionTimeComparison.Create(selected, ghost, Section)!;

        Assert.Equal(Section.EntryProgress, comparison.Points[0].Progress);
        Assert.Equal(0, comparison.Points[0].DeltaSeconds);
        Assert.Equal(Section.ExitProgress, comparison.Points[^1].Progress);
        Assert.Equal(1.06, comparison.TotalDeltaSeconds, 8);
        var analyzer = new SectionAnalyzer(Options);
        var selectedDuration = analyzer.Measure(selected, Section)!.DurationSeconds;
        var ghostDuration = analyzer.Measure(ghost, Section)!.DurationSeconds;
        Assert.Equal(selectedDuration - ghostDuration, comparison.TotalDeltaSeconds, 8);
    }

    [Fact]
    public void FasterSelectedLapProducesNegativeDeltaEvenWithAnInvalidLapResult()
    {
        var comparison = SectionTimeComparison.Create(Lap(1, 8, valid: false), Lap(2, 10), Section)!;
        Assert.Equal(-1.06, comparison.TotalDeltaSeconds, 8);
    }

    [Fact]
    public void MissingGateOrInternalRecordingGapDoesNotProduceAComparison()
    {
        var complete = Lap();
        var missingGate = new TelemetryLap(2, complete.Samples.Where(sample => sample.Progress >= 0.3),
            new(TimeSpan.FromSeconds(7), true, false), Options);
        var internalGap = new TelemetryLap(3, complete.Samples.Where(sample => sample.Progress is <= 0.4 or >= 0.6),
            complete.Result, Options);
        Assert.Null(SectionTimeComparison.Create(complete, missingGate, Section));
        Assert.Null(SectionTimeComparison.Create(internalGap, complete, Section));
        Assert.Null(SectionTimeComparison.Create(complete, internalGap, Section));
    }

    [Theory]
    [InlineData(GhostSynchronization.Distance)]
    [InlineData(GhostSynchronization.Time)]
    public void TotalIsIndependentOfCursorPositionAndGhostSynchronization(GhostSynchronization synchronization)
    {
        var selected = Lap(1, 10);
        var ghost = Lap(2, 8);
        var session = new RecordingSession(new("test", null, "car", "track", "layout"), Circle(),
            TrackGeometrySource.SessionMatched, [selected, ghost], [TrackSection.FullCircuit, Section]);
        var timeline = new ReplayTimeline(session, selected, ghost, Section, new(Options));

        var entry = timeline.FrameAt(timeline.StartSeconds, synchronization);
        var middle = timeline.FrameAt(timeline.TimeAtProgress(.5)!.Value, synchronization);
        var exit = timeline.FrameAt(timeline.EndSeconds, synchronization);
        Assert.Equal(.47, entry.LapDeltaSeconds!.Value, 8);
        Assert.Equal(1, middle.LapDeltaSeconds!.Value, 8);
        Assert.Equal(1.53, exit.LapDeltaSeconds!.Value, 8);
        Assert.Equal(0, entry.SectionDeltaSeconds!.Value, 8);
        Assert.Equal(.53, middle.SectionDeltaSeconds!.Value, 8);
        Assert.Equal(1.06, exit.SectionDeltaSeconds!.Value, 8);
        Assert.Equal(1.06, timeline.TotalDeltaSeconds!.Value, 8);

        var fullLap = new ReplayTimeline(session, selected, ghost, TrackSection.FullCircuit, new(Options));
        Assert.Equal(2, fullLap.TotalDeltaSeconds!.Value, 8);
        var fullFrame = fullLap.FrameAt(5, synchronization);
        Assert.Equal(1, fullFrame.LapDeltaSeconds!.Value, 8);
        Assert.Null(fullFrame.SectionDeltaSeconds);
        Assert.Null(fullLap.SectionComparison);
        Assert.Null(new ReplayTimeline(session, selected, null, Section, new(Options)).TotalDeltaSeconds);
    }

    [Theory]
    [InlineData(GhostSynchronization.Distance)]
    [InlineData(GhostSynchronization.Time)]
    public void CursorDeltaUsesContinuousSectionEvenWhenLapIsPartial(GhostSynchronization synchronization)
    {
        var complete = Lap(1, 10);
        var selected = new TelemetryLap(1, complete.Samples.Where(sample => sample.Progress is >= .15 and <= .85)
            .Select(sample => sample with { LapTimeSeconds = sample.LapTimeSeconds + 30 }),
            new(TimeSpan.FromSeconds(7), false, false), Options);
        var ghost = Lap(2, 8);
        var session = new RecordingSession(new("test", null, "car", "track", "layout"), Circle(),
            TrackGeometrySource.SessionMatched, [selected, ghost], [TrackSection.FullCircuit, Section]);
        var timeline = new ReplayTimeline(session, selected, ghost, Section, new(Options));

        var entry = timeline.FrameAt(timeline.StartSeconds, synchronization);
        var middle = timeline.FrameAt(timeline.TimeAtProgress(.5)!.Value, synchronization);
        var exit = timeline.FrameAt(timeline.EndSeconds, synchronization);
        Assert.Equal(0, entry.SectionDeltaSeconds!.Value, 8);
        Assert.Equal(.53, middle.SectionDeltaSeconds!.Value, 8);
        Assert.Equal(timeline.TotalDeltaSeconds!.Value, exit.SectionDeltaSeconds!.Value, 8);
        Assert.Null(entry.LapDeltaSeconds);
        Assert.Null(middle.LapDeltaSeconds);
        Assert.Null(exit.LapDeltaSeconds);
        Assert.All(timeline.SectionComparison!.Points, point =>
            Assert.Equal(point.DeltaSeconds, timeline.SectionComparison.DeltaAtProgress(point.Progress)!.Value, 8));

        var fullLap = new ReplayTimeline(session, selected, ghost, TrackSection.FullCircuit, new(Options));
        var fullFrame = fullLap.FrameAt(3.5, synchronization);
        Assert.Null(fullFrame.LapDeltaSeconds);
        Assert.Null(fullFrame.SectionDeltaSeconds);

        var missing = new ReplayTimeline(session, selected, null, Section, new(Options));
        var missingFrame = missing.FrameAt(missing.StartSeconds, synchronization);
        Assert.Null(missingFrame.LapDeltaSeconds);
        Assert.Null(missingFrame.SectionDeltaSeconds);
    }

    [Fact]
    public void SectionDeltaIsUnavailableWithoutContinuousSectionTraversalButLapDeltaCanBeAvailable()
    {
        var selected = Lap(1, 10);
        var ghost = new TelemetryLap(2, Lap(2, 8).Samples.Where(sample => sample.Progress is <= .4 or >= .6),
            new(TimeSpan.FromSeconds(8), true, true), Options);
        var session = new RecordingSession(new("test", null, "car", "track", "layout"), Circle(),
            TrackGeometrySource.SessionMatched, [selected, ghost], [TrackSection.FullCircuit, Section]);
        var timeline = new ReplayTimeline(session, selected, ghost, Section, new(Options));
        var entry = timeline.FrameAt(timeline.StartSeconds, GhostSynchronization.Distance);
        Assert.Null(entry.SectionDeltaSeconds);
        Assert.Equal(.47, entry.LapDeltaSeconds!.Value, 8);
        var gap = timeline.FrameAt(timeline.TimeAtProgress(.5)!.Value, GhostSynchronization.Distance);
        Assert.Null(gap.LapDeltaSeconds);
        Assert.Null(gap.SectionDeltaSeconds);
        Assert.Null(timeline.TotalDeltaSeconds);
    }

    [Theory]
    [InlineData(GhostSynchronization.Distance)]
    [InlineData(GhostSynchronization.Time)]
    public void SelfComparisonRetainsGhostAndProducesZeroDelta(GhostSynchronization synchronization)
    {
        var lap = Lap();
        var session = new RecordingSession(new("test", null, "car", "track", "layout"), Circle(),
            TrackGeometrySource.SessionMatched, [lap], [TrackSection.FullCircuit, Section]);

        foreach (var section in session.Sections)
        {
            var timeline = new ReplayTimeline(session, lap, lap, section, new(Options));
            var frame = timeline.FrameAt(timeline.StartSeconds + (timeline.EndSeconds - timeline.StartSeconds) * 0.37, synchronization);

            Assert.Same(lap, timeline.GhostLap);
            Assert.NotNull(frame.Ghost);
            Assert.Equal(frame.Selected.Progress, frame.Ghost!.Value.Progress, 8);
            Assert.Equal(0, frame.LapDeltaSeconds!.Value, 8);
            Assert.Equal(0, timeline.TotalDeltaSeconds!.Value, 8);
            if (section.Number != 0)
            {
                Assert.Equal(0, frame.SectionDeltaSeconds!.Value, 8);
                Assert.NotNull(timeline.SectionComparison);
                Assert.All(timeline.SectionComparison.Points, point => Assert.Equal(0, point.DeltaSeconds, 8));
            }
            else
                Assert.Null(frame.SectionDeltaSeconds);
        }
    }

    [Fact]
    public void DeltaTraceIncludesChangesAtReferenceSamplePositions()
    {
        var selected = Lap(1, 10);
        var ghost = new TelemetryLap(2, Enumerable.Range(0, 201).Select(index =>
        {
            var progress = index / 200.0;
            return Sample(progress * 8, progress);
        }), new(TimeSpan.FromSeconds(8), true, true), Options);

        var comparison = SectionTimeComparison.Create(selected, ghost, Section)!;
        Assert.Contains(comparison.Points, point => point.Progress == 0.255);
    }
}
