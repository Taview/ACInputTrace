using System.Globalization;
using ACInputTrace.Core.Import;
using ACInputTrace.Core.Model;
using ACInputTrace.Core.Playback;
using Xunit;
using static ACInputTrace.Tests.TelemetryTestData;

namespace ACInputTrace.Tests;

public sealed class SessionImporterTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "ACInputTrace-tests-" + Guid.NewGuid().ToString("N"));
    private const string Prefix = "20261229_120000_car_track";
    private const string SessionId = Prefix + "_s0";

    public SessionImporterTests() => Directory.CreateDirectory(folder);

    [Fact]
    public void LoadsSessionUsingExactGeometryAndPreservesUnknownValidity()
    {
        WriteGeometry(SessionId);
        File.WriteAllText(Path.Combine(folder, SessionId + "_session.csv"),
            "recorded_at,session,car_id,track_id,layout,track_length_m\n20261229_120000,0,car,track,layout_test,628.319\n");
        WriteLap(SessionId, 1);
        WriteLap(SessionId, 2);
        File.WriteAllText(Path.Combine(folder, Prefix + "_results.csv"),
            "session,lap,lap_time,valid,complete,samples\n0,1,00:00:01.000,1,1,3\n");
        // This other recorder session must not steal s0's geometry.
        WriteLap(Prefix + "_s1", 1);
        var result = new SessionImporter(Options).LoadFolder(folder);
        var session = Assert.Single(result.Sessions);
        Assert.Equal(SessionId, session.Identity.Id);
        Assert.Equal(TrackGeometrySource.SessionMatched, session.GeometrySource);
        Assert.Equal(628.319, session.Track.LengthMeters, 6);
        Assert.Equal(2, session.Laps.Count);
        Assert.True(session.Laps[0].Result.IsReferenceEligible);
        Assert.Null(session.Laps[1].Result.IsValid);
        Assert.Null(session.Laps[0].Samples[0].Velocity);
        Assert.Single(result.Issues);
    }

    [Fact]
    public void LegacyGeometryIsIdentifiedAsUnverified()
    {
        WriteGeometry(SessionId);
        File.Move(Path.Combine(folder, SessionId + "_track_geometry.csv"),
            Path.Combine(folder, "track_geometry_track_default_20261229_120000.csv"));
        WriteLap(SessionId, 1);

        var result = new SessionImporter(Options).LoadFolder(folder);

        Assert.Equal(TrackGeometrySource.LegacyManual, Assert.Single(result.Sessions).GeometrySource);
    }

    [Fact]
    public void LegacyRecordingWithUnderscoresCanProvideTheHistoricalPersonalBest()
    {
        const string carId = "test_car";
        const string trackId = "test_track";
        const string layout = "layout_gp";
        const string legacyPrefix = "20261229_120000_" + carId + "_" + trackId;
        const string currentPrefix = "20261230_120000_" + carId + "_" + trackId;
        const string legacyId = legacyPrefix + "_s0";
        const string currentId = currentPrefix + "_s0";
        WriteGeometry(currentId);
        File.Copy(Path.Combine(folder, currentId + "_track_geometry.csv"),
            Path.Combine(folder, $"track_geometry_{trackId}_{layout}_20261229_130000.csv"));
        File.WriteAllText(Path.Combine(folder, currentId + "_session.csv"),
            $"recorded_at,session,car_id,track_id,layout,track_length_m\n20261230_120000,0,{carId},{trackId},{layout},628.319\n");
        WriteAlignedLap(legacyId, legacyPrefix, 8);
        WriteAlignedLap(currentId, currentPrefix, 10);

        var imported = new SessionImporter(Options).LoadFolder(folder);
        Assert.Empty(imported.Issues);
        var current = imported.Sessions.Single(session => session.Identity.Id == currentId);
        var legacy = imported.Sessions.Single(session => session.Identity.Id == legacyId);
        Assert.Equal(carId, legacy.Identity.CarId);
        Assert.Equal(trackId, legacy.Identity.TrackId);
        Assert.Equal(layout, legacy.Identity.Layout);
        Assert.Equal(TrackGeometrySource.LegacyManual, legacy.GeometrySource);

        var selector = new GhostReferenceSelector(new(Options));
        var candidates = selector.FindCandidates(current, imported.Sessions);
        Assert.Same(legacy, selector.PersonalBest(candidates)!.Session);
        Assert.Same(current, selector.SessionBest(candidates, current)!.Session);
    }

    [Fact]
    public void AmbiguousManualLayoutsAreNotAssignedToLegacyRecording()
    {
        WriteGeometry(SessionId);
        var path = Path.Combine(folder, SessionId + "_track_geometry.csv");
        File.Copy(path, Path.Combine(folder, "track_geometry_track_layout_gp_20261229_120000.csv"));
        File.Move(path, Path.Combine(folder, "track_geometry_track_layout_short_20261229_120000.csv"));
        WriteLap(SessionId, 1);

        var imported = new SessionImporter(Options).LoadFolder(folder);
        Assert.Empty(imported.Sessions);
        Assert.Single(imported.Issues);
    }

    [Fact]
    public void ReportsMalformedLapAndDoesNotDiscardOtherLaps()
    {
        WriteGeometry(SessionId);
        WriteLap(SessionId, 1);
        File.WriteAllText(Path.Combine(folder, SessionId + "_lap_002.csv"), "lap,time\n2,invalid\n");
        var result = new SessionImporter(Options).LoadFolder(folder);
        Assert.Single(Assert.Single(result.Sessions).Laps);
        Assert.Single(result.Issues);
    }

    [Fact]
    public void ResultWithMismatchedSampleCountCannotBecomeReference()
    {
        WriteGeometry(SessionId);
        WriteLap(SessionId, 1);
        File.WriteAllText(Path.Combine(folder, Prefix + "_results.csv"),
            "session,lap,lap_time,valid,complete,samples\n0,1,00:00:01.000,1,1,10\n");
        var result = new SessionImporter(Options).LoadFolder(folder);
        Assert.Null(Assert.Single(result.Sessions).BestLap);
        Assert.Single(result.Issues);
    }

    private void WriteGeometry(string sessionId)
    {
        using var writer = new StreamWriter(Path.Combine(folder, sessionId + "_track_geometry.csv"));
        writer.WriteLine("progress,x,y,z,side_x_m,side_y_m");
        for (var index = 0; index < 60; index++)
        {
            var progress = index / 60.0;
            writer.WriteLine(FormattableString.Invariant($"{progress},{100 * Math.Cos(progress * Math.Tau)},0,{100 * Math.Sin(progress * Math.Tau)},5,5"));
        }
    }

    private void WriteLap(string sessionId, int number)
    {
        using var writer = new StreamWriter(Path.Combine(folder, $"{sessionId}_lap_{number:000}.csv"));
        writer.WriteLine("lap,time,lap_time,track_position,speed,brake,throttle,steering,gear,rpm,x,y,z");
        for (var index = 0; index < 3; index++)
        {
            var time = index / 2.0;
            writer.WriteLine(string.Join(",", new[] { number.ToString(CultureInfo.InvariantCulture), time.ToString(CultureInfo.InvariantCulture),
                time.ToString(CultureInfo.InvariantCulture), time.ToString(CultureInfo.InvariantCulture), "100", "0", "50", "0", "3", "3000",
                index.ToString(CultureInfo.InvariantCulture), "0", "0" }));
        }
    }

    private void WriteAlignedLap(string sessionId, string prefix, double duration)
    {
        const int steps = 100;
        using var writer = new StreamWriter(Path.Combine(folder, $"{sessionId}_lap_001.csv"));
        writer.WriteLine("lap,time,lap_time,track_position,speed,brake,throttle,steering,gear,rpm,x,y,z");
        for (var index = 0; index <= steps; index++)
        {
            var progress = index / (double)steps;
            var time = progress * duration;
            writer.WriteLine(FormattableString.Invariant(
                $"1,{time},{time},{progress},100,0,50,0,3,3000,{100 * Math.Cos(progress * Math.Tau)},0,{100 * Math.Sin(progress * Math.Tau)}"));
        }
        var lapTime = TimeSpan.FromSeconds(duration).ToString(@"hh\:mm\:ss\.fff", CultureInfo.InvariantCulture);
        File.WriteAllText(Path.Combine(folder, prefix + "_results.csv"),
            $"session,lap,lap_time,valid,complete,samples\n0,1,{lapTime},1,1,{steps + 1}\n");
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);
}
