using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;
using ACInputTrace.Viewer.Presentation;
using Xunit;
using static ACInputTrace.Tests.TelemetryTestData;

namespace ACInputTrace.Tests;

public sealed class SessionOverviewDisplayTests
{
    [Fact]
    public void HeatmapAndSelectorUseStoredSectionNamesWithoutExtraOrdinals()
    {
        TrackSection[] sections =
        [
            TrackSection.FullCircuit,
            new(1, .1, .3, "Complex", [new(1, .15, 20), new(2, .25, -20)]),
            new(2, .4, .5, "Complex", []),
            new(3, .6, .8, .7, 45)
        ];
        var session = new RecordingSession(new("test", null, "car", "track", "layout"), Circle(),
            TrackGeometrySource.SessionMatched, [Lap(1, 10), Lap(2, 8)], sections);
        var report = new SessionAnalyzer(new(Options)).Analyze(session);
        var overview = new SessionOverviewDisplay(report);

        Assert.Equal(new[] { "Complex", "Complex", "S3" }, overview.Heatmap.Columns.Select(column => column.Name));
        Assert.Equal(sections.Skip(1).Select(section => new SectionChoice(section).Name),
            overview.Heatmap.Columns.Select(column => column.Name));
        Assert.Equal(sections.Skip(1), overview.Heatmap.Rows[0].Cells.Select(cell => cell.Review!.Section));
        Assert.Equal(2, sections[1].Peaks.Count);
        Assert.Equal("S3", sections[3].Name);
    }

    [Fact]
    public void HeatmapRetainsNumericLapAndLossValuesForNativeSorting()
    {
        TrackSection[] sections = [TrackSection.FullCircuit, new(1, .2, .8, .5, 45)];
        var session = new RecordingSession(new("test", null, "car", "track", "layout"), Circle(),
            TrackGeometrySource.SessionMatched, [Lap(10, 12), Lap(2, 8), Lap(3, 10), Lap(4, 6, valid: false), Lap(5, 4, complete: false)], sections);
        var report = new SessionAnalyzer(new(Options)).Analyze(session);
        var rows = new SessionOverviewDisplay(report).Heatmap.Rows;

        Assert.Equal(new[] { 2, 3, 4, 5, 10 }, rows.Select(row => row.LapNumber));
        Assert.Equal(new[] { 4, 2, 3, 10 }, rows.Where(row => row.LapTimeSeconds.HasValue)
            .OrderBy(row => row.LapTimeSeconds).Select(row => row.LapNumber));
        Assert.Null(rows.Single(row => row.LapNumber == 5).LapTimeSeconds);
        Assert.Equal(new[] { 4, 2, 3, 10 }, rows.Where(row => row.LapTimeSeconds.HasValue)
            .OrderBy(row => row.Cells[0].LossSeconds).Select(row => row.LapNumber));
        Assert.Equal(0d, rows.Single(row => row.LapNumber == 2).Cells[0].LossSeconds);
        Assert.True(rows.Single(row => row.LapNumber == 4).Cells[0].LossSeconds < 0);
        Assert.Equal(HeatmapLossBand.Unknown, rows.Single(row => row.LapNumber == 4).Cells[0].LossBand);
    }
}
