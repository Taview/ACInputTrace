namespace ACInputTrace.Core.Model;

/// <summary>Rotation in the X/Z map plane; positive angles turn clockwise on screen.</summary>
public sealed class PlanarRotation
{
    public PlanarRotation(double degrees)
    {
        var radians = degrees * Math.PI / 180;
        Cosine = Math.Cos(radians);
        Sine = Math.Sin(radians);
    }

    /// <summary>Wraps a finite angle into the signed half-turn range, preserving both endpoints.</summary>
    public static double NormalizeDegrees(double degrees)
    {
        if (!double.IsFinite(degrees)) return 0;
        var wrapped = degrees % 360;
        return wrapped > 180 ? wrapped - 360 : wrapped < -180 ? wrapped + 360 : wrapped;
    }

    public double Cosine { get; }
    public double Sine { get; }

    public PlanarVector Apply(PlanarVector vector) =>
        new(vector.X * Cosine - vector.Z * Sine, vector.X * Sine + vector.Z * Cosine);

    public PlanarVector Inverse(PlanarVector vector) =>
        new(vector.X * Cosine + vector.Z * Sine, -vector.X * Sine + vector.Z * Cosine);
}
