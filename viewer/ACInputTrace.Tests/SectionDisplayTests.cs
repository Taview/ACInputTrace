using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;
using ACInputTrace.Viewer.Presentation;
using Xunit;

namespace ACInputTrace.Tests;

public sealed class SectionDisplayTests
{
    [Fact]
    public void LabelsPreserveCandidateIdentityWithNamedMultiPeakRepeatedAndUnnamedRegions()
    {
        var map = new TrackSectionMap([
            new(0, "One", .1, .2),
            new(1, "Complex", .25, .4),
            new(2, "Repeated", .5, .6),
            new(3, "Repeated", .7, .8),
            new(4, "Empty", .85, .9)]);
        TrackSection[] candidates =
        [
            TrackSection.FullCircuit, Candidate(1, .15), Candidate(2, .3), Candidate(3, .35),
            Candidate(4, .55), Candidate(5, .75), Candidate(6, .95)
        ];

        var display = new SectionDisplay(candidates, SectionPeakGrouping.Group(map, candidates));

        Assert.Equal(new[] { "Full circuit", "One", "Complex · T2", "Complex · T3",
            "Repeated · T4", "Repeated · T5", "T6" }, display.Choices.Select(choice => choice.Name));
        Assert.Equal(candidates, display.Choices.Select(choice => choice.Section));
        Assert.All(display.Choices.Skip(1).Take(5), choice => Assert.True(choice.IsNamed));
        Assert.False(display.For(candidates[6]).IsNamed);
        Assert.Contains("T1", display.For(candidates[1]).Description);
        Assert.Same(candidates[2], display.For(candidates[2]).Section);
    }

    [Fact]
    public void LegacySessionKeepsOrdinalLabels()
    {
        var candidate = Candidate(5, .5);
        var display = new SectionDisplay([TrackSection.FullCircuit, candidate], null);
        Assert.Equal("T5", display.For(candidate).Name);
        Assert.False(display.For(candidate).IsNamed);
        Assert.Equal("T5", SectionDisplay.Empty.For(candidate).Name);
    }

    private static TrackSection Candidate(int number, double peak) =>
        new(number, peak - .02, peak + .02, peak, 20);
}
