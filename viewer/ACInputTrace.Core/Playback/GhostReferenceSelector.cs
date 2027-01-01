using ACInputTrace.Core.Import;
using ACInputTrace.Core.Model;

namespace ACInputTrace.Core.Playback;

public sealed record GhostReference(RecordingSession Session, TelemetryLap Lap);

/// <summary>Metadata only. Source is null for a lap in the active session.</summary>
public sealed record GhostCandidate(SessionIdentity Identity, int LapNumber, LapResult Result, SessionCatalogEntry? Source);
public sealed record GhostLoadResult(GhostReference? Reference, IReadOnlyList<ImportIssue> Issues);

/// <summary>Ranks catalog results before loading a compatible reference session.</summary>
public sealed class GhostReferenceSelector(GhostCompatibility compatibility, SessionImporter importer)
{
    public IReadOnlyList<GhostCandidate> FindCandidates(RecordingSession current, IEnumerable<SessionCatalogEntry> catalog)
    {
        var local = current.Laps.Select(lap => new GhostCandidate(current.Identity, lap.Number, lap.Result, null));
        var external = catalog.Where(entry => entry.Identity.Id != current.Identity.Id &&
                GhostCompatibility.MatchesIdentity(current.Identity, entry.Identity))
            .SelectMany(entry => entry.Laps.Where(lap => lap.Result?.IsReferenceEligible == true)
                .Select(lap => new GhostCandidate(entry.Identity, lap.Number, lap.Result!, entry)));

        return local.Concat(external)
            .OrderByDescending(reference => reference.Result.IsReferenceEligible)
            .ThenBy(reference => reference.Result.Time)
            .ThenByDescending(reference => reference.Source is null)
            .ThenByDescending(reference => reference.Identity.RecordedAt)
            .ThenBy(reference => reference.Identity.Id, StringComparer.Ordinal)
            .ThenBy(reference => reference.LapNumber)
            .ToArray();
    }

    public Task<GhostLoadResult> LoadBestAsync(RecordingSession current, IEnumerable<GhostCandidate> candidates,
        RecordingSession? cachedReference = null, CancellationToken cancellationToken = default) =>
        ResolveAsync(current, candidates.Where(candidate => candidate.Result.IsReferenceEligible), cachedReference, cancellationToken);

    public Task<GhostLoadResult> LoadReferenceAsync(RecordingSession current, GhostCandidate candidate,
        RecordingSession? cachedReference = null, CancellationToken cancellationToken = default) =>
        ResolveAsync(current, [candidate], cachedReference, cancellationToken);

    private async Task<GhostLoadResult> ResolveAsync(RecordingSession current, IEnumerable<GhostCandidate> candidates,
        RecordingSession? cachedReference, CancellationToken cancellationToken)
    {
        var issues = new List<ImportIssue>();
        var incompatible = new HashSet<string>(StringComparer.Ordinal);
        // Keep only one external session in this search. Reuse it for other laps in that session.
        var referenceSession = cachedReference;
        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (candidate.Source is null)
            {
                if (current.Laps.FirstOrDefault(lap => lap.Number == candidate.LapNumber) is { } local)
                    return new(new(current, local), issues.AsReadOnly());
                continue;
            }

            var source = candidate.Source;
            if (incompatible.Contains(source.Identity.Id)) continue;
            if (referenceSession?.Identity.Id != source.Identity.Id)
            {
                var loaded = await importer.LoadSessionAsync(source, cancellationToken).ConfigureAwait(false);
                issues.AddRange(loaded.Issues);
                referenceSession = loaded.Session;
            }
            if (referenceSession is null || !compatibility.CanCompare(current, referenceSession))
            {
                incompatible.Add(source.Identity.Id);
                issues.Add(new(source.Identity.Id, "Reference session unavailable or incompatible."));
                referenceSession = null;
                continue;
            }

            if (referenceSession.Laps.FirstOrDefault(lap => lap.Number == candidate.LapNumber) is { Result.IsReferenceEligible: true } lap)
                return new(new(referenceSession, lap), issues.AsReadOnly());

            issues.Add(new(source.Identity.Id, $"Lap {candidate.LapNumber}: reference unavailable or invalid."));
        }
        return new(null, issues.AsReadOnly());
    }
}
