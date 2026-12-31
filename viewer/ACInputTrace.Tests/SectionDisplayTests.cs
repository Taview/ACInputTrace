using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;
using ACInputTrace.Viewer.Presentation;
using Xunit;

namespace ACInputTrace.Tests;

public sealed class SectionDisplayTests
{
    [Fact]
    public void ConfiguredSectionsHaveIndependentOrdinalsAndOneNameEvenWithMultiplePeaks()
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

        var sections = SectionCatalog.Create(map, candidates);
        var display = new SectionDisplay(sections);
        Assert.Equal(5, sections.Count - 1);
        Assert.All(sections.Skip(1), section => Assert.NotNull(section.Name));
        Assert.DoesNotContain(sections.SelectMany(section => section.Peaks), peak => peak.Progress == .95);
        var complex = Assert.Single(sections.Where(section => section.Name == "Complex"));
        Assert.Equal(.25, complex.EntryProgress);
        Assert.Equal(.4, complex.ExitProgress);
        Assert.Equal(new[] { 1, 2 }, complex.Peaks.Select(peak => peak.Number));
        Assert.Equal(new[] { .3, .35 }, complex.Peaks.Select(peak => peak.Progress));
        Assert.Equal("Complex", display.For(complex).Name);
        var repeated = sections.Where(section => section.Name == "Repeated").ToArray();
        Assert.NotEqual(display.For(repeated[0]).Name, display.For(repeated[1]).Name);
        Assert.Empty(Assert.Single(sections.Where(section => section.Name == "Empty")).Peaks);
        Assert.Equal(sections.Skip(1).Select(section => section.Number), Enumerable.Range(1, sections.Count - 1));
        Assert.Equal(sections.Count - 1, display.CircuitLabels(sections).Count());
        var spans = SectionHeaderSpan.Create(display.Choices.Skip(1).Select(choice => choice.Group).ToArray());
        Assert.All(spans, span => Assert.Equal(1, span.ColumnCount));
    }

    [Fact]
    public void FallbackRetainsCandidateWindowsWithLocalPeakOne()
    {
        var candidate = Candidate(5, .5);
        TrackSection[] candidates = [TrackSection.FullCircuit, candidate];
        var sections = SectionCatalog.Create(null, candidates);
        Assert.Same(candidates, sections);
        var display = new SectionDisplay(sections);
        Assert.Equal("S5", display.For(candidate).Name);
        Assert.Equal(1, Assert.Single(candidate.Peaks).Number);
        Assert.Equal((candidate, "S5"), Assert.Single(display.CircuitLabels(sections)));
    }

    [Fact]
    public void WrappingRegionHasOneSectionWithPeaksInDrivingOrder()
    {
        var map = new TrackSectionMap([new(0, "Start", .9, .1), new(1, "Middle", .4, .6)]);
        TrackSection[] candidates = [TrackSection.FullCircuit, Candidate(1, .05), Candidate(2, .5), Candidate(3, .95)];
        var sections = SectionCatalog.Create(map, candidates);
        var wrap = Assert.Single(sections.Where(section => section.WrapsStartFinish));
        Assert.Equal((.9, .1), (wrap.EntryProgress, wrap.ExitProgress));
        Assert.Equal(new[] { (1, .95), (2, .05) }, wrap.Peaks.Select(peak => (peak.Number, peak.Progress)));
        Assert.Equal(1, Assert.Single(sections.Single(section => section.Name == "Middle").Peaks).Number);
        Assert.Equal(1, new SectionDisplay(sections).CircuitLabels(sections).Count(label => label.Name == "Start"));
    }

    private static TrackSection Candidate(int number, double peak) =>
        new(number, peak - .02, peak + .02, peak, 20);
}
