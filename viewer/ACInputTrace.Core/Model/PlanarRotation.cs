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

    public double Cosine { get; }
    public double Sine { get; }

    public PlanarVector Apply(PlanarVector vector) =>
        new(vector.X * Cosine - vector.Z * Sine, vector.X * Sine + vector.Z * Cosine);

    public PlanarVector Inverse(PlanarVector vector) =>
        new(vector.X * Cosine + vector.Z * Sine, -vector.X * Sine + vector.Z * Cosine);
}
