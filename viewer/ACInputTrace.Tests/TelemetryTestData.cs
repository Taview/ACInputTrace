using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;

namespace ACInputTrace.Tests;

internal static class TelemetryTestData
{
    internal static readonly AnalysisOptions Options = AnalysisOptions.Default;

    internal static TelemetrySample Sample(double time, double progress, double speed = 100, double brake = 0,
        double throttle = 0, WorldVector? velocity = null, WorldVector? forward = null) =>
        new(time, time, progress, new(progress * 100, 0, 0), speed, brake, throttle, 0, 3, 3000,
            forward ?? new WorldVector(1, 0, 0), velocity ?? new WorldVector(10, 0, 0), new WorldVector(0, 1, 0));

    internal static TelemetryLap Lap(int number = 1, double duration = 10, bool? valid = true, bool complete = true)
    {
        const int steps = 100;
        var samples = Enumerable.Range(0, steps + 1).Select(index =>
        {
            var progress = (double)index / steps;
            return Sample(progress * duration, progress, speed: 80 + Math.Abs(progress - 0.5) * 100,
                brake: progress is >= 0.3 and <= 0.5 ? 60 : 0,
                throttle: progress >= 0.6 ? 100 : 0);
        });
        return new(number, samples, new(TimeSpan.FromSeconds(duration), valid, complete), Options);
    }

    internal static TrackGeometry Circle(int count = 600, double radius = 100)
    {
        var points = Enumerable.Range(0, count).Select(index =>
        {
            var progress = (double)index / count;
            var angle = progress * Math.Tau;
            return new SplinePoint(progress, new(radius * Math.Cos(angle), 0, radius * Math.Sin(angle)), 5, 6);
        });
        return new(points, Math.Tau * radius);
    }
}
