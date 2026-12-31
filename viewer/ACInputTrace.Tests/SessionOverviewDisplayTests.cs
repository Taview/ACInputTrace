using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;
using ACInputTrace.Viewer.Presentation;
using Xunit;
using static ACInputTrace.Tests.TelemetryTestData;

namespace ACInputTrace.Tests;

public sealed class SessionOverviewDisplayTests
{
    [Fact]
    public void HeatmapRetainsNumericLapAndLossValuesForNativeSorting()
    {
        TrackSection[] sections = [TrackSection.FullCircuit, new(1, .2, .8, .5, 45)];
        var session = new RecordingSession(new("test", null, "car", "track", "layout"), Circle(),
            TrackGeometrySource.SessionMatched, [Lap(10, 12), Lap(2, 8), Lap(3, 10), Lap(4, 6, valid: false), Lap(5, 4, complete: false)], sections);
        var report = new SessionAnalyzer(new(Options)).Analyze(session);
        var rows = new SessionOverviewDisplay(report, new SectionDisplay(sections, report.SectionPeakGroups)).Heatmap.Rows;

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
