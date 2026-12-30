namespace ACInputTrace.Core.Model;

/// <summary>Assetto Corsa world coordinates; X/Z form the map plane, Y is vertical.</summary>
public readonly record struct WorldVector(double X, double Y, double Z)
{
    public PlanarVector Planar => new(X, Z);

    public double DistanceTo(WorldVector other)
    {
        var dx = X - other.X;
        var dy = Y - other.Y;
        var dz = Z - other.Z;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    public static WorldVector Lerp(WorldVector start, WorldVector end, double fraction) =>
        new(start.X + (end.X - start.X) * fraction,
            start.Y + (end.Y - start.Y) * fraction,
            start.Z + (end.Z - start.Z) * fraction);
}

public readonly record struct PlanarVector(double X, double Z)
{
    public double Length => Math.Sqrt(X * X + Z * Z);
    public PlanarVector Normalized => Length > 0 ? this / Length : default;
    public PlanarVector LeftNormal => new(-Z, X);
    public double Dot(PlanarVector other) => X * other.X + Z * other.Z;
    public double Cross(PlanarVector other) => X * other.Z - Z * other.X;

    public static PlanarVector operator +(PlanarVector left, PlanarVector right) => new(left.X + right.X, left.Z + right.Z);
    public static PlanarVector operator -(PlanarVector left, PlanarVector right) => new(left.X - right.X, left.Z - right.Z);
    public static PlanarVector operator *(PlanarVector vector, double factor) => new(vector.X * factor, vector.Z * factor);
    public static PlanarVector operator /(PlanarVector vector, double divisor) => new(vector.X / divisor, vector.Z / divisor);
    public static PlanarVector Lerp(PlanarVector start, PlanarVector end, double fraction) => start + (end - start) * fraction;
}
