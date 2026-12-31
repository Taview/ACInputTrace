using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;
using Xunit;

namespace ACInputTrace.Tests;

public sealed class SectionPeakGroupingTests
{
    [Fact]
    public void AssignsByPeakNotTimingGatesAndRetainsEmptyAndUnnamedRegions()
    {
        var map = new TrackSectionMap(
            [new(0, "Complex", .2, .4), new(1, "Straight", .5, .7), new(2, "Complex", .8, .9)]);
        TrackSection[] candidates =
        [
            TrackSection.FullCircuit,
            new(3, .1, .5, .3, -40),
            new(1, .05, .3, .15, 20),
            new(2, .1, .4, .2, 35),
            new(4, .3, .5, .4, -15),
            new(5, .7, .95, .82, 60),
            new(6, .9, 1, null, 0)
        ];

        var groups = SectionPeakGrouping.Group(map, candidates);

        Assert.Equal(map.Regions.ToArray(), groups.Select(group => group.Region).ToArray());
        var firstComplex = groups.Single(group => ReferenceEquals(group.Region, map.AtProgress(.2)));
        Assert.Equal(new[] { 2, 3 }, firstComplex.Candidates.Select(candidate => candidate.Number).ToArray());
        Assert.Same(candidates[1], firstComplex.Candidates[1]);
        Assert.Empty(groups.Single(group => group.Region.Name == "Straight").Candidates);
        Assert.Equal(5, Assert.Single(groups.Single(group => ReferenceEquals(group.Region, map.AtProgress(.82))).Candidates).Number);
        Assert.Equal(1, Assert.Single(groups.Single(group => ReferenceEquals(group.Region, map.AtProgress(.15))).Candidates).Number);
        Assert.Equal(4, Assert.Single(groups.Single(group => ReferenceEquals(group.Region, map.AtProgress(.4))).Candidates).Number);
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, groups.SelectMany(group => group.Candidates)
            .Select(candidate => candidate.Number).Order().ToArray());
    }

    [Fact]
    public void WrappingRegionOrdersTailThenHeadAndTreatsOneAsZero()
    {
        var map = new TrackSectionMap([new(5, "Start", .9, .1)]);
        var tail = new TrackSection(3, .9, 1, .95, 10);
        var head = new TrackSection(1, 0, .1, .05, 20);
        var seam = new TrackSection(2, .95, 1, 1, 15);

        var groups = SectionPeakGrouping.Group(map, [head, seam, tail]);

        var group = Assert.Single(groups.Where(group => group.Region.IsNamed));
        Assert.True(group.Region.WrapsStartFinish);
        Assert.Equal(new[] { tail, seam, head }, group.Candidates.ToArray());
        Assert.Empty(Assert.Single(groups.Where(group => !group.Region.IsNamed)).Candidates);
    }

    [Fact]
    public void NoCalculatedPeaksStillProducesAllRegions()
    {
        var map = new TrackSectionMap([new(0, "Straight", .1, .9)]);
        var groups = SectionPeakGrouping.Group(map, [TrackSection.FullCircuit]);
        Assert.Equal(2, groups.Count);
        Assert.All(groups, group => Assert.Empty(group.Candidates));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(-.1)]
    [InlineData(1.1)]
    public void InvalidPeakProgressCannotBeSilentlyAssigned(double peak)
    {
        var map = new TrackSectionMap([new(0, "Full", 0, 1)]);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SectionPeakGrouping.Group(map, [new(1, 0, 1, peak, 20)]));
    }
}
