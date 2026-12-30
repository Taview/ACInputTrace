using System.Globalization;
using ACInputTrace.Core.Import;
using ACInputTrace.Core.Model;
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

    public void Dispose() => Directory.Delete(folder, recursive: true);
}
