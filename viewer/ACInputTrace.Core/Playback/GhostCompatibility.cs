using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;

namespace ACInputTrace.Core.Playback;

/// <summary>Only compare recordings with matching identity and aligned world-space progress.</summary>
public sealed class GhostCompatibility(AnalysisOptions options)
{
    private const int GeometryProbeCount = 8;

    public static bool MatchesIdentity(SessionIdentity identity, SessionIdentity other) =>
        SameKnownId(identity.CarId, other.CarId) && SameKnownId(identity.TrackId, other.TrackId) &&
        string.Equals(identity.Layout, other.Layout, StringComparison.OrdinalIgnoreCase);

    public bool CanCompare(RecordingSession selected, RecordingSession reference)
    {
        if (ReferenceEquals(selected, reference)) return true;
        if (!MatchesIdentity(selected.Identity, reference.Identity)) return false;
        if (Math.Abs(selected.Track.LengthMeters - reference.Track.LengthMeters) > options.MaximumGhostTrackLengthDifferenceMeters)
            return false;

        for (var index = 0; index < GeometryProbeCount; index++)
        {
            var progress = (double)index / GeometryProbeCount;
            if ((selected.Track.AtProgress(progress).Center - reference.Track.AtProgress(progress).Center).Length >
                options.MaximumGhostGeometryDeviationMeters)
                return false;
        }
        return HasMatchingRecordedLayout(selected) && HasMatchingRecordedLayout(reference);
    }

    private bool HasMatchingRecordedLayout(RecordingSession session)
    {
        if (session.GeometrySource != TrackGeometrySource.LegacyManual) return true;
        if (session.BestLap is not { } lap) return false;

        // Older filenames do not contain a layout identifier. Confirm the
        // inferred manual layout against a valid completed recorded traversal.
        for (var index = 0; index < GeometryProbeCount; index++)
        {
            var progress = (index + 0.5) / GeometryProbeCount;
            if (!lap.TryAtProgress(progress, out var sample)) return false;
            var corridor = session.Track.AtProgress(progress);
            var maximumOffset = Math.Max(corridor.LeftOffsetMeters, corridor.RightOffsetMeters) +
                options.MaximumGhostGeometryDeviationMeters;
            if ((sample.Position.Planar - corridor.Center).Length > maximumOffset) return false;
        }
        return true;
    }

    private static bool SameKnownId(string first, string second) =>
        !string.IsNullOrWhiteSpace(first) && string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
}
