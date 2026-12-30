using ACInputTrace.Core.Model;

namespace ACInputTrace.Core.Playback;

public sealed record GhostReference(RecordingSession Session, TelemetryLap Lap);

/// <summary>Finds compatible reference laps and chooses the fastest verified recording.</summary>
public sealed class GhostReferenceSelector(GhostCompatibility compatibility)
{
    public IReadOnlyList<GhostReference> FindCandidates(RecordingSession current, IEnumerable<RecordingSession> loadedSessions)
    {
        var compatibleSessions = loadedSessions
            .Where(session => !ReferenceEquals(session, current) && compatibility.CanCompare(current, session))
            .Prepend(current);

        return compatibleSessions.SelectMany(session => session.Laps
                .Where(lap => ReferenceEquals(session, current) || lap.Result.IsReferenceEligible)
                .Select(lap => new GhostReference(session, lap)))
            .OrderByDescending(reference => reference.Lap.Result.IsReferenceEligible)
            .ThenBy(reference => reference.Lap.Result.Time)
            .ThenByDescending(reference => ReferenceEquals(reference.Session, current))
            .ThenByDescending(reference => reference.Session.Identity.RecordedAt)
            .ThenBy(reference => reference.Session.Identity.Id, StringComparer.Ordinal)
            .ThenBy(reference => reference.Lap.Number)
            .ToArray();
    }

    public GhostReference? SessionBest(IEnumerable<GhostReference> candidates, RecordingSession current,
        TelemetryLap? excludedLap = null) =>
        PersonalBest(candidates.Where(reference => ReferenceEquals(reference.Session, current)), excludedLap);

    public GhostReference? PersonalBest(IEnumerable<GhostReference> candidates, TelemetryLap? excludedLap = null) =>
        candidates.Where(reference => reference.Lap.Result.IsReferenceEligible &&
                !ReferenceEquals(reference.Lap, excludedLap))
            .MinBy(reference => reference.Lap.Result.Time);
}
