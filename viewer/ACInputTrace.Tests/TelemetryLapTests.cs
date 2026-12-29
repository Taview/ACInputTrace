using ACInputTrace.Core.Model;
using Xunit;
using static ACInputTrace.Tests.TelemetryTestData;

namespace ACInputTrace.Tests;

public sealed class TelemetryLapTests
{
    [Fact]
    public void InterpolatesAtRecordedTimeAndDistanceWithoutExtrapolating()
    {
        var lap = Lap();
        Assert.Equal(0.255, lap.AtTime(2.55).Progress, 8);
        Assert.True(lap.TryAtProgress(0.255, out var sample));
        Assert.Equal(2.55, sample.TimeSeconds, 8);
        Assert.Equal(25.5, sample.Position.X, 8);
        Assert.False(lap.TryAtProgress(1.001, out _));
    }

    [Fact]
    public void ChoosesMostCompleteProgressTraversalWithoutJoiningFinishWrap()
    {
        TelemetrySample[] samples =
        [
            Sample(0, 0.8), Sample(0.1, 0.9),
            Sample(0.2, 0), Sample(0.3, 0.2), Sample(0.4, 0.4),
            Sample(0.5, 0.6), Sample(0.6, 0.8), Sample(0.7, 0.99),
            Sample(0.8, 0.01)
        ];
        var lap = new TelemetryLap(1, samples, new(TimeSpan.FromSeconds(1), true, true), Options);
        Assert.Equal(0, lap.ProgressSamples[0].Progress);
        Assert.Equal(0.99, lap.ProgressSamples[^1].Progress);
        Assert.True(lap.TryAtProgress(0.5, out var aligned));
        Assert.Equal(0.45, aligned.TimeSeconds, 8);
        Assert.False(lap.TryAtProgress(1, out _));
        Assert.Contains(lap.AtTime(0.75).Progress, new[] { 0.99, 0.01 });
    }

    [Fact]
    public void DoesNotInterpolateAcrossARecordingGap()
    {
        var lap = new TelemetryLap(1, new[] { Sample(0, 0), Sample(5, 0.2) },
            new(TimeSpan.FromSeconds(5), true, false), Options);
        Assert.False(lap.TryAtProgress(0.1, out _));
        Assert.Equal(0, lap.AtTime(1).TimeSeconds);
        Assert.Equal(5, lap.AtTime(4).TimeSeconds);
    }

    [Fact]
    public void NormalizesRecorderTimeButPreservesTheGameLapClock()
    {
        var lap = new TelemetryLap(1,
            new[] { Sample(101, 0.1) with { LapTimeSeconds = 2 }, Sample(102, 0.15) with { LapTimeSeconds = 3 } },
            new(TimeSpan.FromSeconds(3), null, false), Options);
        Assert.Equal(0, lap.Samples[0].TimeSeconds);
        Assert.Equal(2.5, lap.AtTime(0.5).LapTimeSeconds, 8);
        Assert.False(lap.Result.IsReferenceEligible);
    }

    [Fact]
    public void RejectsDecreasingRecorderTime()
    {
        Assert.Throws<ArgumentException>(() => new TelemetryLap(1, new[] { Sample(1, 0), Sample(0, 0.1) },
            new(TimeSpan.Zero, null, false), Options));
    }
}
