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
        Assert.Equal(new[] { "Full circuit", "One", "Complex · T2", "↳ T3",
            "Repeated · T4", "Repeated · T5", "T6" }, display.Choices.Select(choice => choice.SelectorLabel));
        Assert.Equal(candidates, display.Choices.Select(choice => choice.Section));
        var spans = SectionHeaderSpan.Create(display.Choices.Skip(1).Select(choice => choice.Group).ToArray());
        Assert.Equal(new[] { ("One", 0, 1), ("Complex", 1, 2), ("Repeated", 3, 1), ("Repeated", 4, 1) },
            spans.Select(span => (span.Group.Name, span.StartColumn, span.ColumnCount)));
        Assert.NotEqual(spans[2].Group, spans[3].Group);
        Assert.All(display.Choices.Skip(1).Take(5), choice => Assert.True(choice.IsNamed));
        Assert.False(display.For(candidates[6]).IsNamed);
        Assert.Contains("T1", display.For(candidates[1]).Description);
        Assert.Same(candidates[2], display.For(candidates[2]).Section);
        Assert.Equal(new[] { (1, "One"), (2, "Complex"), (4, "Repeated"), (5, "Repeated"), (6, "T6") },
            display.CircuitLabels(candidates).Select(label => (label.Candidate.Number, label.Name)));
    }

    [Fact]
    public void LegacySessionKeepsOrdinalLabels()
    {
        var candidate = Candidate(5, .5);
        var display = new SectionDisplay([TrackSection.FullCircuit, candidate], null);
        Assert.Equal("T5", display.For(candidate).Name);
        Assert.False(display.For(candidate).IsNamed);
        Assert.Equal("T5", SectionDisplay.Empty.For(candidate).Name);
        Assert.Equal((candidate, "T5"), Assert.Single(display.CircuitLabels([TrackSection.FullCircuit, candidate])));
        Assert.Equal((candidate, "T5"), Assert.Single(SectionDisplay.Empty.CircuitLabels([candidate])));
    }

    [Fact]
    public void WrappingRegionProducesSeparateHeaderSpansAtEachEnd()
    {
        var map = new TrackSectionMap([new(0, "Start", .9, .1), new(1, "Middle", .4, .6)]);
        TrackSection[] candidates = [TrackSection.FullCircuit, Candidate(1, .05), Candidate(2, .5), Candidate(3, .95)];

        var display = new SectionDisplay(candidates, SectionPeakGrouping.Group(map, candidates));
        var spans = SectionHeaderSpan.Create(display.Choices.Skip(1).Select(choice => choice.Group).ToArray());

        Assert.Equal(new[] { ("Start", 0, 1), ("Middle", 1, 1), ("Start", 2, 1) },
            spans.Select(span => (span.Group.Name, span.StartColumn, span.ColumnCount)));
        Assert.Equal(spans[0].Group, spans[2].Group);
        Assert.Equal("Start · T1", display.For(candidates[1]).SelectorLabel);
        Assert.Equal("Start · T3", display.For(candidates[3]).SelectorLabel);
        Assert.Equal(new[] { (1, "Start"), (2, "Middle") },
            display.CircuitLabels(candidates).Select(label => (label.Candidate.Number, label.Name)));
    }

    private static TrackSection Candidate(int number, double peak) =>
        new(number, peak - .02, peak + .02, peak, 20);
}
