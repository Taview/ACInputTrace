using ACInputTrace.Core.Model;
using Xunit;

namespace ACInputTrace.Tests;

public sealed class PlanarRotationTests
{
    [Theory]
    [InlineData(0, 3, 4)]
    [InlineData(90, -4, 3)]
    [InlineData(-90, 4, -3)]
    [InlineData(180, -3, -4)]
    public void RotatesPositionsAndDirections(double angle, double expectedX, double expectedZ)
    {
        var rotated = new PlanarRotation(angle).Apply(new(3, 4));
        Assert.Equal(expectedX, rotated.X, 10);
        Assert.Equal(expectedZ, rotated.Z, 10);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(32)]
    [InlineData(-117)]
    [InlineData(180)]
    public void InverseRestoresWorldPositionAndPreservesLength(double angle)
    {
        var rotation = new PlanarRotation(angle);
        var position = new PlanarVector(1398, -763);
        var rotated = rotation.Apply(position);
        var restored = rotation.Inverse(rotated);

        Assert.Equal(position.Length, rotated.Length, 9);
        Assert.Equal(position.X, restored.X, 9);
        Assert.Equal(position.Z, restored.Z, 9);
    }
}
