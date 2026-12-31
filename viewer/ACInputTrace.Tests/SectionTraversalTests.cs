using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;
using ACInputTrace.Core.Playback;
using Xunit;
using static ACInputTrace.Tests.TelemetryTestData;

namespace ACInputTrace.Tests;

public sealed class SectionTraversalTests
{
    [Fact]
    public void MultiPeakTimingUsesTheWholeRegionAndPeakPassagesUseSameTraversal()
    {
        TrackSection[] candidates = [TrackSection.FullCircuit, new(1, .2, .4, .3, 10), new(2, .55, .65, .6, -15)];
        var sections = SectionCatalog.Create(new TrackSectionMap([new(0, "Complex", .1, .8)]), candidates);
        var section = sections.Single(section => section.Name == "Complex");
        var selected = Lap(1, 10);
        var ghost = Lap(2, 8);
        var session = Session([selected, ghost], sections);
        var analyzer = new SectionAnalyzer(Options);
        var metrics = analyzer.Measure(selected, section, session)!;

        Assert.Equal(7, metrics.DurationSeconds, 8);
        Assert.Equal(new[] { 1, 2 }, metrics.Peaks.Select(peak => peak.Number));
        Assert.Equal(2, metrics.Peaks[0].ElapsedSeconds, 8);
        Assert.Equal(5, metrics.Peaks[1].ElapsedSeconds, 8);
        Assert.Null(metrics.ApproachSeconds);
        Assert.Null(metrics.DepartureSeconds);
        Assert.Null(metrics.BrakeAtPeakPercent);
        Assert.Equal(1.4, new ReplayTimeline(session, selected, ghost, section, new(Options)).TotalDeltaSeconds!.Value, 8);
        var report = new SessionAnalyzer(analyzer).Analyze(session);
        Assert.Same(ghost, report.Corners.Single(corner => corner.Section == section).FastestLap);
    }

    [Fact]
    public void WrappedSectionUsesTheActualNextLapAndNotTheBeginningOfTheEntryLap()
    {
        var entry = RecordedLap(1, 100, 10);
        var next = RecordedLap(2, 110, 8);
        var reference = RecordedLap(3, 118, 8);
        var referenceNext = RecordedLap(4, 126, 6);
        var section = WrapSection();
        var session = Session([entry, next, reference, referenceNext], [TrackSection.FullCircuit, section]);
        var analyzer = new SectionAnalyzer(Options);
        var metrics = analyzer.Measure(entry, section, session)!;
        Assert.Equal(1.8, metrics.DurationSeconds, 8);
        Assert.Equal(.5, metrics.Peaks[0].ElapsedSeconds, 8);
        Assert.Equal(1.4, metrics.Peaks[1].ElapsedSeconds, 8);
        Assert.True(metrics.IsReferenceEligible);
        Assert.Equal(1.4, analyzer.Measure(reference, section, session)!.DurationSeconds, 8);

        var timeline = new ReplayTimeline(session, entry, reference, section, new(Options));
        Assert.Equal(.4, timeline.TotalDeltaSeconds!.Value, 8);
        var headTime = timeline.TimeAtProgress(.05)!.Value;
        Assert.True(headTime > entry.DurationSeconds);
        var frame = timeline.FrameAt(headTime, GhostSynchronization.Distance);
        Assert.Equal(.05, frame.Selected.Progress, 8);
        Assert.Equal(.05, frame.Ghost!.Value.Progress, 8);
        Assert.Equal(.3, frame.SectionDeltaSeconds!.Value, 8);
        Assert.Equal(2.1, frame.LapDeltaSeconds!.Value, 8);
        var entryFrame = timeline.FrameAt(timeline.StartSeconds, GhostSynchronization.Distance);
        Assert.Equal(0, entryFrame.SectionDeltaSeconds!.Value, 8);
        Assert.Equal(1.8, entryFrame.LapDeltaSeconds!.Value, 8);
        var exit = timeline.FrameAt(timeline.EndSeconds, GhostSynchronization.Distance);
        Assert.Equal(.1, exit.Selected.Progress, 8);
        Assert.Equal(.4, exit.SectionDeltaSeconds!.Value, 8);
        Assert.Equal(2.2, exit.LapDeltaSeconds!.Value, 8);
        Assert.Null(analyzer.Measure(referenceNext, section, session));
    }

    [Fact]
    public void WrappingSectionRejectsDiscontinuousAndMissingSuccessorsAndUnverifiedReferences()
    {
        var entry = RecordedLap(1, 100, 10);
        var gap = RecordedLap(2, 120, 8);
        var invalid = RecordedLap(2, 110, 8, valid: false);
        var section = WrapSection();
        var analyzer = new SectionAnalyzer(Options);
        Assert.Null(analyzer.Measure(entry, section, Session([entry], [section])));
        Assert.Null(analyzer.Measure(entry, section, Session([entry, gap], [section])));
        var session = Session([entry, invalid], [section]);
        var metrics = analyzer.Measure(entry, section, session)!;
        Assert.False(metrics.IsReferenceEligible);
        Assert.Null(Assert.Single(new SessionAnalyzer(analyzer).Analyze(session).Corners).FastestLap);
    }

    [Fact]
    public void InterpolatesMissingZeroAndOneGatesOnlyFromVerifiedAdjacentRecordingSamples()
    {
        var first = RecordedLap(1, 100, 10);
        var second = RecordedLap(2, 110, 10);
        var third = RecordedLap(3, 120, 10);
        TrackSection head = new(1, 0, .1, "Head", []);
        TrackSection tail = new(2, .9, 1, "Tail", []);
        var session = Session([first, second, third], [head, tail]);
        var analyzer = new SectionAnalyzer(Options);
        Assert.Equal(1, analyzer.Measure(second, head, session)!.DurationSeconds, 8);
        Assert.Equal(1, analyzer.Measure(second, tail, session)!.DurationSeconds, 8);
        Assert.Null(analyzer.Measure(first, head, session));
        Assert.Null(analyzer.Measure(third, tail, session));
    }

    private static TrackSection WrapSection() =>
        new(1, .9, .1, "Start", [new(1, .95, 10), new(2, .05, -10)]);

    private static RecordingSession Session(IReadOnlyList<TelemetryLap> laps, IReadOnlyList<TrackSection> sections) =>
        new(new("test", null, "car", "track", "layout"), Circle(), TrackGeometrySource.SessionMatched, laps, sections);

    private static TelemetryLap RecordedLap(int number, double start, double duration, bool valid = true)
    {
        // The recorder's session clock survives lap boundaries, whereas the lap clock resets.
        // Samples deliberately omit exact 0/1 progress gates.
        var samples = Enumerable.Range(1, 99).Select(index =>
        {
            var progress = index / 100.0;
            var angle = progress * Math.Tau;
            return Sample(start + progress * duration, progress) with
            {
                LapTimeSeconds = progress * duration,
                Position = new(100 * Math.Cos(angle), 0, 100 * Math.Sin(angle))
            };
        });
        return new(number, samples, new(TimeSpan.FromSeconds(duration), valid, true), Options);
    }
}
