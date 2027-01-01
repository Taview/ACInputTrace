using ACInputTrace.Core.Import;
using ACInputTrace.Core.Model;
using ACInputTrace.Core.Playback;
using Xunit;
using static ACInputTrace.Tests.TelemetryTestData;

namespace ACInputTrace.Tests;

public sealed class GhostReferenceSelectorTests
{
    private static readonly GhostReferenceSelector Selector = new(new(Options), new(Options));

    [Fact]
    public async Task PersonalBestCanComeFromAnotherCompatibleSession()
    {
        var local = Session("local", [Lap(1, 10), Lap(2, 11)]);
        var external = Session("external", [Lap(1, 8), Lap(2, 9)]);
        var candidates = Selector.FindCandidates(local, [Catalog(local), Catalog(external)]);
        var best = await Selector.LoadBestAsync(local, candidates, external);
        Assert.Same(external, best.Reference!.Session);
        Assert.Same(external.Laps[0], best.Reference.Lap);
        Assert.Equal(4, candidates.Count);
        Assert.Empty(best.Issues);
    }

    [Fact]
    public async Task SessionBestIgnoresFasterLapsFromOtherSessions()
    {
        var local = Session("local", [Lap(1, 10), Lap(2, 11)]);
        var external = Session("external", [Lap(1, 8), Lap(2, 9)]);
        var candidates = Selector.FindCandidates(local, [Catalog(local), Catalog(external)]);
        Assert.Same(local.Laps[0], (await Selector.LoadBestAsync(local, candidates.Where(candidate => candidate.Source is null))).Reference!.Lap);
        Assert.Same(external.Laps[0], (await Selector.LoadBestAsync(local, candidates, external)).Reference!.Lap);
    }

    [Fact]
    public async Task PersonalBestCanBeUsedToCompareTheLapAgainstItself()
    {
        var local = Session("local", [Lap(1, 8), Lap(2, 11)]);
        var external = Session("external", [Lap(1, 9)]);
        var candidates = Selector.FindCandidates(local, [Catalog(local), Catalog(external)]);
        Assert.Same(local.Laps[0], (await Selector.LoadBestAsync(local, candidates)).Reference!.Lap);
    }

    [Fact]
    public async Task InvalidUnknownPartialAndIncompatibleLapsCannotSetPersonalBest()
    {
        var local = Session("local", [Lap(1, 10), Lap(2, 5, valid: false), Lap(3, 4, valid: null)]);
        var external = Session("external", [Lap(1, 6, complete: false), Lap(2, 7, valid: false), Lap(3, 12)]);
        var incompatible = Session("other", [Lap(1, 3)]) with
        {
            Identity = new("other", null, "other-car", "track", "layout")
        };
        var candidates = Selector.FindCandidates(local, [Catalog(local), Catalog(external), Catalog(incompatible)]);
        Assert.Same(local.Laps[0], (await Selector.LoadBestAsync(local, candidates)).Reference!.Lap);
        Assert.Contains(candidates, reference => reference.Source is null && reference.LapNumber == 2);
        Assert.DoesNotContain(candidates, reference => reference.Identity.Id == "external" && reference.LapNumber != 3);
        Assert.Contains(candidates, reference => reference.Identity.Id == "external" && reference.LapNumber == 3);
        Assert.DoesNotContain(candidates, reference => reference.Identity.Id == "other");
    }

    [Fact]
    public async Task InferredLegacyLayoutMustMatchRecordedPositions()
    {
        var current = Session("current", [Lap(1, 10)]);
        var incompatibleLegacy = Session("legacy", [Lap(1, 8)]) with
        {
            GeometrySource = TrackGeometrySource.LegacyManual
        };
        var candidates = Selector.FindCandidates(current, [Catalog(current), Catalog(incompatibleLegacy)]);
        var best = await Selector.LoadBestAsync(current, candidates, incompatibleLegacy);
        Assert.Same(current, best.Reference!.Session);
        Assert.NotEmpty(best.Issues);
    }

    [Fact]
    public async Task SingleValidLapIsAnAutomaticReference()
    {
        var local = Session("local", [Lap(1, 8), Lap(2, 5, valid: false)]);
        var candidates = Selector.FindCandidates(local, []);
        Assert.Same(local.Laps[0], (await Selector.LoadBestAsync(local, candidates)).Reference!.Lap);
    }

    [Fact]
    public async Task NoValidCompleteLapHasNoAutomaticReference()
    {
        var local = Session("local", [Lap(1, 8, valid: false), Lap(2, 5, complete: false)]);
        var candidates = Selector.FindCandidates(local, []);
        Assert.Null((await Selector.LoadBestAsync(local, candidates)).Reference);
    }

    [Fact]
    public async Task ManualSelectionReusesLoadedReferenceSession()
    {
        var local = Session("local", [Lap(1, 10)]);
        var external = Session("external", [Lap(1, 8), Lap(2, 9)]);
        var candidates = Selector.FindCandidates(local, [Catalog(external)]);
        var candidate = candidates.Single(reference => reference.Identity.Id == "external" && reference.LapNumber == 2);
        // Catalog paths are intentionally empty. No disk reads should occur for a cached session.
        var reference = await Selector.LoadReferenceAsync(local, candidate, external);
        Assert.Same(external, reference.Reference!.Session);
        Assert.Same(external.Laps[1], reference.Reference.Lap);
        Assert.Empty(reference.Issues);
    }

    private static RecordingSession Session(string id, IReadOnlyList<TelemetryLap> laps) =>
        new(new(id, null, "car", "track", "layout"), Circle(), TrackGeometrySource.SessionMatched, laps, []);

    private static SessionCatalogEntry Catalog(RecordingSession session) =>
        new(session.Identity, "", session.GeometrySource, session.Track.LengthMeters, null,
            session.Laps.Select(lap => new LapCatalogEntry(lap.Number, "", lap.Result, lap.Samples.Count)).ToArray());
}
