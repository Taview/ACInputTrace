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
    public async Task LoadsSessionUsingExactGeometryAndPreservesUnknownValidity()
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
        var result = await LoadTestFolderAsync(new SessionImporter(Options));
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
    public async Task LegacyGeometryIsIdentifiedAsUnverified()
    {
        WriteGeometry(SessionId);
        File.Move(Path.Combine(folder, SessionId + "_track_geometry.csv"),
            Path.Combine(folder, "track_geometry_track_default_20261229_120000.csv"));
        WriteLap(SessionId, 1);

        var result = await LoadTestFolderAsync(new SessionImporter(Options));

        Assert.Equal(TrackGeometrySource.LegacyManual, Assert.Single(result.Sessions).GeometrySource);
    }

    [Fact]
    public async Task LegacyRecordingWithUnderscoresCanProvideTheHistoricalPersonalBest()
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

        var importer = new SessionImporter(Options);
        var catalog = await importer.DiscoverFolderAsync(folder);
        Assert.Empty(catalog.Issues);
        var current = (await importer.LoadSessionAsync(catalog.Sessions.Single(session => session.Identity.Id == currentId))).Session!;
        var legacy = catalog.Sessions.Single(session => session.Identity.Id == legacyId);
        Assert.Equal(carId, legacy.Identity.CarId);
        Assert.Equal(trackId, legacy.Identity.TrackId);
        Assert.Equal(layout, legacy.Identity.Layout);
        Assert.Equal(TrackGeometrySource.LegacyManual, legacy.GeometrySource);

        var selector = new GhostReferenceSelector(new(Options), importer);
        var candidates = selector.FindCandidates(current, catalog.Sessions);
        var best = await selector.LoadBestAsync(current, candidates);
        Assert.Empty(best.Issues);
        Assert.Equal(legacyId, best.Reference!.Session.Identity.Id);
        Assert.Same(current, (await selector.LoadBestAsync(current, candidates.Where(candidate => candidate.Source is null))).Reference!.Session);
    }

    [Fact]
    public async Task AmbiguousManualLayoutsAreNotAssignedToLegacyRecording()
    {
        WriteGeometry(SessionId);
        var path = Path.Combine(folder, SessionId + "_track_geometry.csv");
        File.Copy(path, Path.Combine(folder, "track_geometry_track_layout_gp_20261229_120000.csv"));
        File.Move(path, Path.Combine(folder, "track_geometry_track_layout_short_20261229_120000.csv"));
        WriteLap(SessionId, 1);

        var imported = await LoadTestFolderAsync(new SessionImporter(Options));
        Assert.Empty(imported.Sessions);
        Assert.Single(imported.Issues);
    }

    [Fact]
    public async Task ReportsMalformedLapAndDoesNotDiscardOtherLaps()
    {
        WriteGeometry(SessionId);
        WriteLap(SessionId, 1);
        File.WriteAllText(Path.Combine(folder, SessionId + "_lap_002.csv"), "lap,time\n2,invalid\n");
        var result = await LoadTestFolderAsync(new SessionImporter(Options));
        Assert.Single(Assert.Single(result.Sessions).Laps);
        Assert.Single(result.Issues);
    }

    [Fact]
    public async Task ResultWithMismatchedSampleCountCannotBecomeReference()
    {
        WriteGeometry(SessionId);
        WriteLap(SessionId, 1);
        File.WriteAllText(Path.Combine(folder, Prefix + "_results.csv"),
            "session,lap,lap_time,valid,complete,samples\n0,1,00:00:01.000,1,1,10\n");
        var result = await LoadTestFolderAsync(new SessionImporter(Options));
        Assert.Null(Assert.Single(result.Sessions).BestLap);
        Assert.Single(result.Issues);
    }

    [Fact]
    public async Task ImportsOnlyExactSessionSectionSidecarAndAssignsPeaksWithinConfiguredSections()
    {
        var otherId = Prefix + "_s1";
        WriteGeometry(SessionId);
        WriteGeometry(otherId);
        WriteLap(SessionId, 1);
        WriteLap(otherId, 1);
        var importer = new SessionImporter(Options);
        var before = (await LoadTestFolderAsync(importer)).Sessions.Single(session => session.Identity.Id == SessionId);
        Assert.Null(before.SimulatorSections);

        File.WriteAllText(Path.Combine(folder, SessionId + "_track_sections.ini"),
            """
            ; A normal INI file
            [SECTION_12]
            IN=0.90
            OUT=1
            TEXT=Main straight
            [section_5]
            in=0
            out=0.10
            text=Main straight
            [SECTION_9]
            IN=0.30
            OUT=0.70
            TEXT=Courbe = Étoile
            EXTRA=ignored
            """.Replace("\n", "\r\n"), new System.Text.UTF8Encoding(true));
        // A similarly named but unrelated sidecar is never associated.
        File.WriteAllText(Path.Combine(folder, "other_s1_track_sections.ini"), "not an INI");

        var imported = await LoadTestFolderAsync(importer);

        Assert.Empty(imported.Issues);
        var matched = imported.Sessions.Single(session => session.Identity.Id == SessionId);
        var map = Assert.IsType<TrackSectionMap>(matched.SimulatorSections);
        Assert.Equal(new[] { 12, 5, 9 }, map.Definitions.Select(definition => definition.SourceIndex).ToArray());
        Assert.Equal("Courbe = Étoile", map.AtProgress(.4)!.Name);
        Assert.True(map.AtProgress(0)!.WrapsStartFinish);
        Assert.Equal(.6, map.NamedCoverage, 10);
        Assert.Equal(2, matched.Sections.Count - 1);
        Assert.Equal(new[] { "Main straight", "Courbe = Étoile" }, matched.Sections.Skip(1).Select(section => section.Name));
        Assert.Equal(before.Sections.SelectMany(section => section.Peaks).Count(peak => map.AtProgress(peak.Progress) is not null),
            matched.Sections.Sum(section => section.Peaks.Count));
        Assert.Equal(.6, matched.Sections.Skip(1).Sum(section => section.LengthProgress), 8);
        Assert.Null(imported.Sessions.Single(session => session.Identity.Id == otherId).SimulatorSections);
    }

    [Theory]
    [InlineData("")]
    [InlineData("[SECTION_0]\nIN=.1\nOUT=.2")]
    [InlineData("[SECTION_0]\nIN=NaN\nOUT=.2\nTEXT=Bad")]
    [InlineData("[SECTION_0]\nIN=.1\nIN=.2\nOUT=.3\nTEXT=Duplicate")]
    [InlineData("[SECTION_0]\nIN=.1\nOUT=.5\nTEXT=One\n[SECTION_1]\nIN=.4\nOUT=.8\nTEXT=Two")]
    [InlineData("[SECTION_0]\nIN=0,1\nOUT=.5\nTEXT=Wrong culture")]
    [InlineData("[SECTION_]\nIN=.1\nOUT=.5\nTEXT=Bad identifier")]
    public async Task MalformedSectionSidecarDoesNotDiscardSessionOrLaps(string contents)
    {
        WriteGeometry(SessionId);
        WriteLap(SessionId, 1);
        var filename = SessionId + "_track_sections.ini";
        File.WriteAllText(Path.Combine(folder, filename), contents);

        var imported = await LoadTestFolderAsync(new SessionImporter(Options));

        var session = Assert.Single(imported.Sessions);
        Assert.Single(session.Laps);
        Assert.Null(session.SimulatorSections);
        Assert.Equal(filename, Assert.Single(imported.Issues).FileName);
    }

    [Fact]
    public async Task LargeCatalogLoadsOnlySelectedAndPersonalBestSessions()
    {
        const int count = 100;
        using (var results = new StreamWriter(Path.Combine(folder, Prefix + "_results.csv")))
        {
            results.WriteLine("session,lap,lap_time,valid,complete,samples");
            for (var index = 0; index < count; index++)
            {
                var id = $"{Prefix}_s{index}";
                File.WriteAllText(Path.Combine(folder, id + "_session.csv"),
                    $"recorded_at,session,car_id,track_id,layout,track_length_m\n20261229_120000,{index},car,track,layout_test,628.319\n");
                var seconds = index == 1 ? 1 : 2;
                results.WriteLine($"{index},1,00:00:0{seconds}.000,1,1,3");
                if (index <= 1)
                {
                    WriteGeometry(id);
                    WriteLap(id, 1);
                    WriteLap(id, 2);
                }
                else
                {
                    // These files must not be opened during catalog discovery or PB resolution.
                    File.WriteAllText(Path.Combine(folder, id + "_track_geometry.csv"), "malformed geometry");
                    File.WriteAllText(Path.Combine(folder, id + "_lap_001.csv"), "malformed lap");
                }
            }
        }

        var importer = new SessionImporter(Options);
        var catalog = await importer.DiscoverFolderAsync(folder);
        Assert.Equal(count, catalog.Sessions.Count);
        Assert.Empty(catalog.Issues);
        var selected = await importer.LoadSessionAsync(catalog.Sessions.Single(entry => entry.Identity.Id == SessionId));
        Assert.Empty(selected.Issues);
        Assert.Equal(2, selected.Session!.Laps.Count);

        var selector = new GhostReferenceSelector(new(Options), importer);
        var candidates = selector.FindCandidates(selected.Session, catalog.Sessions);
        var best = await selector.LoadBestAsync(selected.Session, candidates);
        Assert.Empty(best.Issues);
        Assert.Equal(Prefix + "_s1", best.Reference!.Session.Identity.Id);
        Assert.Equal(2, best.Reference.Session.Laps.Count);

        // A later explicit selection exposes the deferred import error.
        var broken = await importer.LoadSessionAsync(catalog.Sessions.Single(entry => entry.Identity.Id == Prefix + "_s2"));
        Assert.Null(broken.Session);
        Assert.NotEmpty(broken.Issues);
    }

    [Fact]
    public async Task AsyncReadingPreservesEverySampleAcrossMultipleReadBuffers()
    {
        const int steps = 2000;
        WriteGeometry(SessionId);
        WriteAlignedLap(SessionId, Prefix, 100, steps);
        var path = Path.Combine(folder, SessionId + "_lap_001.csv");
        Assert.True(new FileInfo(path).Length > 32 * 1024);

        var importer = new SessionImporter(Options);
        var catalog = await importer.DiscoverFolderAsync(folder);
        var loaded = await importer.LoadSessionAsync(Assert.Single(catalog.Sessions));

        Assert.Empty(loaded.Issues);
        var lap = Assert.Single(loaded.Session!.Laps);
        Assert.Equal(steps + 1, lap.Samples.Count);
        Assert.Equal(100, lap.DurationSeconds, 8);
        Assert.True(lap.Result.IsReferenceEligible);
        Assert.Equal(0, lap.Samples[0].Progress);
        Assert.Equal(1, lap.Samples[^1].Progress);
    }

    [Fact]
    public async Task DiscoveryAndSessionLoadingHonorCancellation()
    {
        WriteGeometry(SessionId);
        WriteLap(SessionId, 1);
        var importer = new SessionImporter(Options);
        var catalog = await importer.DiscoverFolderAsync(folder);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            importer.DiscoverFolderAsync(folder, cancellation.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            importer.LoadSessionAsync(Assert.Single(catalog.Sessions), cancellation.Token));
    }

    [Fact]
    public async Task ReadsTelemetryWhileRecorderHasFileOpenForWriting()
    {
        WriteGeometry(SessionId);
        WriteLap(SessionId, 1);
        var path = Path.Combine(folder, SessionId + "_lap_001.csv");
        using var recorder = File.Open(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);

        var importer = new SessionImporter(Options);
        var catalog = await importer.DiscoverFolderAsync(folder);
        var loaded = await importer.LoadSessionAsync(Assert.Single(catalog.Sessions));

        Assert.Empty(loaded.Issues);
        Assert.Equal(3, Assert.Single(loaded.Session!.Laps).Samples.Count);
    }

    private async Task<(IReadOnlyList<RecordingSession> Sessions, IReadOnlyList<ImportIssue> Issues)> LoadTestFolderAsync(SessionImporter importer)
    {
        var catalog = await importer.DiscoverFolderAsync(folder);
        var loaded = new List<SessionLoadResult>();
        foreach (var entry in catalog.Sessions)
            loaded.Add(await importer.LoadSessionAsync(entry));
        return (loaded.Select(result => result.Session).OfType<RecordingSession>().ToArray(),
            catalog.Issues.Concat(loaded.SelectMany(result => result.Issues)).ToArray());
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

    private void WriteAlignedLap(string sessionId, string prefix, double duration, int steps = 100)
    {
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
