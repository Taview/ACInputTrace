using ACInputTrace.Core.Model;
using Xunit;

namespace ACInputTrace.Tests;

public sealed class TrackSectionMapTests
{
    [Fact]
    public void PreservesDefinitionsAndJoinsOnlyMatchingFragmentsAtSeam()
    {
        SimulatorSectionDefinition[] definitions =
        [
            new(0, "Main straight", .9, 1),
            new(1, "Main straight", 0, .1),
            new(2, "Complex", .2, .3),
            new(3, "Complex", .4, .5)
        ];
        var map = new TrackSectionMap(definitions);

        Assert.Equal(definitions, map.Definitions.ToArray());
        Assert.Equal(.4, map.NamedCoverage, 10);
        Assert.Equal(.4, map.Regions.Sum(region => region.NormalizedLength), 10);
        Assert.Equal(3, map.Regions.Count);
        var seam = map.Regions[0];
        Assert.Equal("Main straight", seam.Name);
        Assert.True(seam.WrapsStartFinish);
        Assert.Equal(new[] { 0, 1 }, seam.SourceIndices.ToArray());
        Assert.Equal(new TrackProgressInterval(.9, 1), seam.Intervals[0]);
        Assert.Equal(new TrackProgressInterval(0, .1), seam.Intervals[1]);
        Assert.Equal(.9, seam.EntryProgress);
        Assert.Equal(.1, seam.ExitProgress);
        Assert.Same(seam, map.AtProgress(0));
        Assert.Same(seam, map.AtProgress(1));
        Assert.Same(seam, map.AtProgress(.95));
        Assert.Null(map.AtProgress(.1));
        Assert.Equal("Complex", map.AtProgress(.2)!.Name);
        Assert.NotSame(map.AtProgress(.2), map.AtProgress(.4));
    }

    [Fact]
    public void AcceptsExplicitWrapAndPreservesSourceIndex()
    {
        var map = new TrackSectionMap([new(17, "Wrap", .75, .25)]);
        Assert.Single(map.Regions);
        Assert.Equal(.5, map.NamedCoverage, 10);
        var seam = Assert.IsType<TrackSectionRegion>(map.AtProgress(0));
        Assert.True(seam.WrapsStartFinish);
        Assert.Equal(17, Assert.Single(seam.SourceIndices));
        Assert.Equal(2, seam.Intervals.Count);
        Assert.Same(seam, map.AtProgress(.75));
        Assert.Null(map.AtProgress(.25));
    }

    [Fact]
    public void GapsDoNotBecomeSectionsEvenAcrossStartFinish()
    {
        var map = new TrackSectionMap([new(4, "Bend", .25, .75)]);
        Assert.Null(map.AtProgress(0));
        Assert.Null(map.AtProgress(1));
        Assert.Null(map.AtProgress(.99));
        Assert.Null(map.AtProgress(.1));
        Assert.Equal(.5, Assert.Single(map.Regions).NormalizedLength, 10);
    }

    [Fact]
    public void SameNameSeparatedBySeamGapDoesNotMerge()
    {
        var map = new TrackSectionMap([new(0, "Bend", 0, .1), new(1, "Bend", .8, .9)]);
        Assert.Equal(2, map.Regions.Count);
        Assert.Null(map.AtProgress(.95));
        Assert.All(map.Regions, region => Assert.False(region.WrapsStartFinish));
    }

    [Fact]
    public void DifferentNamesAtSeamRemainSeparate()
    {
        var map = new TrackSectionMap([new(4, "One", .75, 1), new(7, "Two", 0, .25)]);
        Assert.Equal("One", map.AtProgress(.99)!.Name);
        Assert.Equal("Two", map.AtProgress(0)!.Name);
        Assert.All(map.Regions, region => Assert.False(region.WrapsStartFinish));
    }

    [Fact]
    public void FullCircuitRangeNeedsNoGap()
    {
        var map = new TrackSectionMap([new(0, "Circuit", 0, 1)]);
        Assert.Equal(1, map.NamedCoverage);
        Assert.Same(Assert.Single(map.Regions), map.AtProgress(1));
    }

    [Fact]
    public void OverlapsAndDuplicateIdsAreRejected()
    {
        Assert.Throws<FormatException>(() => new TrackSectionMap(
            [new(0, "Wrap", .8, .2), new(1, "Overlap", .1, .3)]));
        Assert.Throws<FormatException>(() => new TrackSectionMap(
            [new(0, "First", 0, .1), new(0, "Second", .4, .5)]));
        Assert.Throws<FormatException>(() => new TrackSectionMap([]));
    }

    [Theory]
    [InlineData(-.1, .3)]
    [InlineData(.3, 1.1)]
    [InlineData(.3, .3)]
    [InlineData(1, 0)]
    [InlineData(double.NaN, .3)]
    [InlineData(.3, double.PositiveInfinity)]
    public void InvalidRangesAreRejected(double entry, double exit) =>
        Assert.Throws<FormatException>(() => new TrackSectionMap([new(0, "Bend", entry, exit)]));
}
