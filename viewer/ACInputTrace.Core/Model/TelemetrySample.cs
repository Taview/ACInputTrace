namespace ACInputTrace.Core.Model;

public readonly record struct TelemetrySample(
    double TimeSeconds,
    double LapTimeSeconds,
    double Progress,
    WorldVector Position,
    double SpeedKph,
    double BrakePercent,
    double ThrottlePercent,
    double SteeringDegrees,
    int Gear,
    double EngineRpm,
    WorldVector? Forward,
    WorldVector? Velocity,
    WorldVector? Up)
{
    public static TelemetrySample Interpolate(TelemetrySample start, TelemetrySample end, double fraction)
    {
        if (fraction <= 0) return start;
        if (fraction >= 1) return end;

        double Linear(double first, double second) => first + (second - first) * fraction;
        WorldVector? Vector(WorldVector? first, WorldVector? second) =>
            first is { } a && second is { } b ? WorldVector.Lerp(a, b, fraction) : null;

        return new(
            Linear(start.TimeSeconds, end.TimeSeconds),
            Linear(start.LapTimeSeconds, end.LapTimeSeconds),
            Linear(start.Progress, end.Progress),
            WorldVector.Lerp(start.Position, end.Position, fraction),
            Linear(start.SpeedKph, end.SpeedKph),
            Linear(start.BrakePercent, end.BrakePercent),
            Linear(start.ThrottlePercent, end.ThrottlePercent),
            Linear(start.SteeringDegrees, end.SteeringDegrees),
            fraction < 0.5 ? start.Gear : end.Gear,
            Linear(start.EngineRpm, end.EngineRpm),
            Vector(start.Forward, end.Forward),
            Vector(start.Velocity, end.Velocity),
            Vector(start.Up, end.Up));
    }
}
