using ACInputTrace.Core.Model;
using ACInputTrace.Core.Playback;
using Xunit;
using static ACInputTrace.Tests.TelemetryTestData;

namespace ACInputTrace.Tests;

public sealed class GhostReferenceSelectorTests
{
    private static readonly GhostReferenceSelector Selector = new(new(Options));

    [Fact]
    public void PersonalBestCanComeFromAnotherCompatibleSession()
    {
        var local = Session("local", [Lap(1, 10), Lap(2, 11)]);
        var external = Session("external", [Lap(1, 8), Lap(2, 9)]);
        var candidates = Selector.FindCandidates(local, [local, external]);
        var best = Selector.PersonalBest(candidates);
        Assert.Same(external, best!.Session);
        Assert.Same(external.Laps[0], best.Lap);
        Assert.Equal(4, candidates.Count);
    }

    [Fact]
    public void SessionBestIgnoresFasterLapsFromOtherSessions()
    {
        var local = Session("local", [Lap(1, 10), Lap(2, 11)]);
        var external = Session("external", [Lap(1, 8), Lap(2, 9)]);
        var candidates = Selector.FindCandidates(local, [local, external]);
        Assert.Same(local.Laps[0], Selector.SessionBest(candidates, local)!.Lap);
        Assert.Same(external.Laps[0], Selector.PersonalBest(candidates)!.Lap);
    }

    [Fact]
    public void PersonalBestCanBeUsedToCompareTheLapAgainstItself()
    {
        var local = Session("local", [Lap(1, 8), Lap(2, 11)]);
        var external = Session("external", [Lap(1, 9)]);
        var candidates = Selector.FindCandidates(local, [local, external]);
        var selectedLap = local.Laps[0];
        Assert.Same(selectedLap, Selector.PersonalBest(candidates)!.Lap);
        Assert.Same(selectedLap, Selector.SessionBest(candidates, local)!.Lap);
    }

    [Fact]
    public void InvalidUnknownPartialAndIncompatibleLapsCannotSetPersonalBest()
    {
        var local = Session("local", [Lap(1, 10), Lap(2, 5, valid: false), Lap(3, 4, valid: null)]);
        var external = Session("external", [Lap(1, 6, complete: false), Lap(2, 7, valid: false), Lap(3, 12)]);
        var incompatible = Session("other", [Lap(1, 3)]) with
        {
            Identity = new("other", null, "other-car", "track", "layout")
        };
        var candidates = Selector.FindCandidates(local, [local, external, incompatible]);
        Assert.Same(local.Laps[0], Selector.PersonalBest(candidates)!.Lap);
        Assert.Contains(candidates, reference => ReferenceEquals(reference.Lap, local.Laps[1]));
        Assert.DoesNotContain(candidates, reference => ReferenceEquals(reference.Lap, external.Laps[0]));
        Assert.DoesNotContain(candidates, reference => ReferenceEquals(reference.Lap, external.Laps[1]));
        Assert.Contains(candidates, reference => ReferenceEquals(reference.Lap, external.Laps[2]));
        Assert.DoesNotContain(candidates, reference => ReferenceEquals(reference.Session, incompatible));
    }

    [Fact]
    public void InferredLegacyLayoutMustMatchRecordedPositions()
    {
        var current = Session("current", [Lap(1, 10)]);
        var incompatibleLegacy = Session("legacy", [Lap(1, 8)]) with
        {
            GeometrySource = TrackGeometrySource.LegacyManual
        };
        var candidates = Selector.FindCandidates(current, [current, incompatibleLegacy]);
        Assert.Same(current, Selector.PersonalBest(candidates)!.Session);
        Assert.DoesNotContain(candidates, reference => ReferenceEquals(reference.Session, incompatibleLegacy));
    }

    [Fact]
    public void SingleValidLapIsAnAutomaticReference()
    {
        var local = Session("local", [Lap(1, 8), Lap(2, 5, valid: false)]);
        var candidates = Selector.FindCandidates(local, [local]);
        Assert.Same(local.Laps[0], Selector.PersonalBest(candidates)!.Lap);
        Assert.Same(local.Laps[0], Selector.SessionBest(candidates, local)!.Lap);
    }

    [Fact]
    public void NoValidCompleteLapHasNoAutomaticReference()
    {
        var local = Session("local", [Lap(1, 8, valid: false), Lap(2, 5, complete: false)]);
        var candidates = Selector.FindCandidates(local, [local]);
        Assert.Null(Selector.PersonalBest(candidates));
        Assert.Null(Selector.SessionBest(candidates, local));
    }

    private static RecordingSession Session(string id, IReadOnlyList<TelemetryLap> laps) =>
        new(new(id, null, "car", "track", "layout"), Circle(), TrackGeometrySource.SessionMatched, laps, []);
}
