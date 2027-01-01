using System.Globalization;
using System.IO;
using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Configuration;
using ACInputTrace.Core.Import;
using ACInputTrace.Core.Playback;
using ACInputTrace.Viewer.Presentation;
using ACInputTrace.Viewer.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ACInputTrace.Viewer.Tests;

public sealed class SessionRefreshTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "ACInputTrace-refresh-" + Guid.NewGuid().ToString("N"));

    public SessionRefreshTests() => Directory.CreateDirectory(folder);

    [Fact]
    public async Task RefreshFindsNewRecordingSelectsLatestAndResolvesPersonalBest()
    {
        const string older = "20261230_120000";
        const string unrelated = "20261230_130000";
        const string newer = "20261231_120000";
        var olderId = WriteSession(older, 8);
        var settingsStore = new ViewerSettingsStore(Path.Combine(folder, "settings.json"));
        Assert.Null(settingsStore.Save(new ViewerSettings(folder)));

        var options = AnalysisOptions.Default;
        var importer = new SessionImporter(options);
        var sectionAnalyzer = new SectionAnalyzer(options);
        var import = new SessionImportViewModel(importer, new SessionAnalyzer(sectionAnalyzer),
            settingsStore, new NoDialogs(), NullLogger<SessionImportViewModel>.Instance);
        var viewer = new ViewerViewModel(import,
            new ReplayViewModel(new MotionAnalyzer(options), settingsStore, NullLogger<ReplayViewModel>.Instance),
            new CornerAnalysisViewModel(sectionAnalyzer), new GhostReferenceSelector(new GhostCompatibility(options), importer),
            NullLogger<ViewerViewModel>.Instance);

        Assert.False(import.RefreshTelemetryCommand.CanExecute(null));
        await import.RestoreAsync(CancellationToken.None);
        Assert.True(import.RefreshTelemetryCommand.CanExecute(null));
        Assert.Equal(olderId, Assert.Single(viewer.Sessions).Identity.Id);
        Assert.Equal(olderId, viewer.SelectedSession?.Identity.Id);

        var unrelatedId = WriteSession(unrelated, 12);
        // Discovery must not read the lap samples of unselected, slower sessions.
        File.WriteAllText(Path.Combine(folder, unrelatedId + "_lap_001.csv"), "invalid telemetry");
        var newerId = WriteSession(newer, 10);
        Assert.Single(viewer.Sessions);
        await import.RefreshTelemetryCommand.ExecuteAsync(null);

        Assert.Equal(new[] { newerId, unrelatedId, olderId }, viewer.Sessions.Select(entry => entry.Identity.Id));
        Assert.Equal(newerId, viewer.SelectedSession?.Identity.Id);
        var timeline = Assert.IsType<ReplayTimeline>(viewer.Replay.Timeline);
        Assert.Equal(TimeSpan.FromSeconds(10), timeline.SelectedLap.Result.Time);
        Assert.Equal(TimeSpan.FromSeconds(8), timeline.GhostLap?.Result.Time);
        Assert.Contains("0 import issue(s)", import.Status);
        Assert.True(import.RefreshTelemetryCommand.CanExecute(null));
        Assert.True(import.OpenFolderCommand.CanExecute(null));
    }

    private string WriteSession(string timestamp, double duration)
    {
        var prefix = timestamp + "_car_track";
        var id = prefix + "_s0";
        File.WriteAllText(Path.Combine(folder, id + "_session.csv"),
            $"recorded_at,session,car_id,track_id,layout,track_length_m\n{timestamp},0,car,track,layout_test,628.319\n");

        using (var writer = new StreamWriter(Path.Combine(folder, id + "_track_geometry.csv")))
        {
            writer.WriteLine("progress,x,y,z,side_x_m,side_y_m");
            for (var index = 0; index < 60; index++)
            {
                var progress = index / 60.0;
                writer.WriteLine(FormattableString.Invariant(
                    $"{progress},{100 * Math.Cos(progress * Math.Tau)},0,{100 * Math.Sin(progress * Math.Tau)},5,5"));
            }
        }

        const int steps = 100;
        using (var writer = new StreamWriter(Path.Combine(folder, id + "_lap_001.csv")))
        {
            writer.WriteLine("lap,time,lap_time,track_position,speed,brake,throttle,steering,gear,rpm,x,y,z");
            for (var index = 0; index <= steps; index++)
            {
                var progress = index / (double)steps;
                var time = progress * duration;
                writer.WriteLine(FormattableString.Invariant(
                    $"1,{time},{time},{progress},100,0,50,0,3,3000,{100 * Math.Cos(progress * Math.Tau)},0,{100 * Math.Sin(progress * Math.Tau)}"));
            }
        }

        var lapTime = TimeSpan.FromSeconds(duration).ToString(@"hh\:mm\:ss\.fff", CultureInfo.InvariantCulture);
        File.WriteAllText(Path.Combine(folder, prefix + "_results.csv"),
            $"session,lap,lap_time,valid,complete,samples\n0,1,{lapTime},1,1,{steps + 1}\n");
        return id;
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private sealed class NoDialogs : IViewerDialogs
    {
        public string? SelectTelemetryFolder(string? initialFolder) =>
            throw new InvalidOperationException("Refresh must not open the folder picker.");
    }
}
