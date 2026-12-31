using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;
using ACInputTrace.Core.Playback;
using Xunit;
using static ACInputTrace.Tests.TelemetryTestData;

namespace ACInputTrace.Tests;

public sealed class AnalysisTests
{
    [Fact]
    public void SideslipUsesMeasuredHeadingAndVelocityWithSignedAngle()
    {
        var motion = new MotionAnalyzer(Options);
        var sample = Sample(0, 0, forward: new(0, 0, 1), velocity: new(1, 0, 10));
        Assert.Equal(-5.710593, motion.SideslipDegrees(sample)!.Value, 6);
        Assert.Null(motion.SideslipDegrees(sample with { Forward = null }));
        Assert.Null(motion.SideslipDegrees(sample with { Velocity = new(0, 0, 1) }));
        Assert.Null(motion.SideslipDegrees(sample with { Velocity = null }));
    }

    [Fact]
    public void PeakSlipIsRestrictedToTheSelectedSection()
    {
        var motion = new MotionAnalyzer(Options);
        var lap = new TelemetryLap(1, new[]
        {
            Sample(0, 0.1, velocity: new(10, 0, 6)),
            Sample(0.2, 0.2, velocity: new(10, 0, 1)),
            Sample(0.4, 0.3, velocity: new(10, 0, -3)),
            Sample(0.6, 0.4, velocity: new(10, 0, 0))
        }, new(TimeSpan.FromSeconds(0.6), true, true), Options);
        var section = new TrackSection(1, 0.15, 0.4, 0.25, 30);
        Assert.Equal(0.3, motion.FindPeak(lap, section)!.Value.Progress, 8);
        Assert.True(motion.FindPeak(lap, section)!.Value.Degrees < 0);
    }

    [Fact]
    public void CorridorMarginsUseTheRecordedPointAndPreserveTotalWidth()
    {
        var track = Circle();
        var point = track.AtProgress(0.25);
        var offset = point.Center + point.Normal * 2;
        var sample = Sample(0, 0.25) with { Position = new(offset.X, 0, offset.Z) };
        var margins = track.Margins(sample);
        Assert.Equal(7, margins.LeftMeters, 7);
        Assert.Equal(4, margins.RightMeters, 7);
        Assert.Equal(11, margins.LeftMeters + margins.RightMeters, 7);
        Assert.Equal(track.Points[0].Center.X, track.AtProgress(1).Center.X, 7);
    }

    [Fact]
    public void EstimatedTrackLengthIncludesElevationWhenNominalLengthIsMissing()
    {
        SplinePoint[] points =
        [
            new(0, new(0, 0, 0), 5, 5),
            new(0.3, new(30, 40, 0), 5, 5),
            new(0.6, new(0, 0, 40), 5, 5)
        ];
        var estimated = new TrackGeometry(points, null);
        Assert.Equal(50 + Math.Sqrt(4100) + 40, estimated.LengthMeters, 8);
        Assert.Equal(150, new TrackGeometry(points, 150).LengthMeters, 8);
    }

    [Fact]
    public void DetectsOrderedCurvatureCandidatesWithoutTrackSpecificNumbering()
    {
        var sections = new CornerDetector(Options).Detect(Circle());
        Assert.Equal(0, sections[0].Number);
        Assert.NotEmpty(sections.Skip(1));
        for (var index = 1; index < sections.Count; index++)
        {
            Assert.Equal(index, sections[index].Number);
            Assert.InRange(sections[index].CurvaturePeakProgress!.Value, sections[index].EntryProgress, sections[index].ExitProgress);
            Assert.True(sections[index].ExitProgress <= 1);
            if (index > 1)
                Assert.True(sections[index - 1].CurvaturePeakProgress < sections[index].CurvaturePeakProgress);
        }
    }

    [Fact]
    public void MeasuresSectionUsingInterpolatedGatesAndSustainedInputs()
    {
        var analyzer = new SectionAnalyzer(Options);
        var section = new TrackSection(1, 0.2, 0.8, 0.5, 45);
        var selected = analyzer.Measure(Lap(), section)!;
        var reference = analyzer.Measure(Lap(2, 8), section)!;
        Assert.Equal(6, selected.DurationSeconds, 7);
        Assert.Equal(3, selected.ApproachSeconds!.Value, 7);
        Assert.Equal(80, selected.MinimumSpeedKph, 7);
        Assert.Equal(0.3, selected.BrakeOnsetProgress!.Value, 7);
        Assert.Equal(0.6, selected.ThrottlePickupProgress!.Value, 7);
        Assert.Equal(60, selected.PeakBrakePercent, 7);
        Assert.Contains(analyzer.Compare(selected, reference, 1000),
            finding => finding.Kind == FindingKind.ApproachTimeDifference && Math.Abs(finding.Difference - 0.6) < 0.00001);
    }

    [Fact]
    public void RefusesSectionComparisonWhenOneGateIsMissing()
    {
        var lap = new TelemetryLap(1, new[] { Sample(0, 0.4), Sample(0.1, 0.5), Sample(0.2, 0.6) },
            new(TimeSpan.FromSeconds(0.2), true, false), Options);
        Assert.Null(new SectionAnalyzer(Options).Measure(lap, new(1, 0.3, 0.7, 0.5, 45)));
    }

    [Fact]
    public void DistanceAlignmentSamplesGhostAtSameProgressAndDeltaUsesLapClock()
    {
        var selected = Lap(1, 10);
        var ghost = Lap(2, 8);
        var session = new RecordingSession(new("test", null, "car", "track", "layout"), Circle(), TrackGeometrySource.SessionMatched,
            [selected, ghost], [TrackSection.FullCircuit]);
        var replay = new ReplayTimeline(session, selected, ghost, TrackSection.FullCircuit, new(Options));
        var distance = replay.FrameAt(5, GhostSynchronization.Distance);
        Assert.Equal(0.5, distance.Ghost!.Value.Progress, 8);
        Assert.Equal(4, distance.Ghost.Value.TimeSeconds, 8);
        Assert.Equal(1, distance.LapDeltaSeconds!.Value, 8);
        Assert.Null(distance.SectionDeltaSeconds);
        var time = replay.FrameAt(5, GhostSynchronization.Time);
        Assert.Equal(5, time.Ghost!.Value.TimeSeconds, 8);
        Assert.Equal(1, time.LapDeltaSeconds!.Value, 8);
        Assert.Null(time.SectionDeltaSeconds);
    }

    [Fact]
    public void UnknownOrInvalidLapIsNotBestReference()
    {
        var valid = Lap(1, 10);
        var invalid = Lap(2, 8, valid: false);
        var unknown = Lap(3, 7, valid: null);
        var partial = Lap(4, 6, complete: false);
        var session = new RecordingSession(new("test", null, "", "", ""), Circle(), TrackGeometrySource.SessionMatched, [invalid, unknown, partial, valid], []);
        Assert.Same(valid, session.BestLap);
    }
}
