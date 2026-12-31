using ACInputTrace.Core.Analysis;

namespace ACInputTrace.Core.Model;

public sealed record SessionIdentity(string Id, DateTime? RecordedAt, string CarId, string TrackId, string Layout)
{
    public string DisplayName => $"{(string.IsNullOrEmpty(TrackId) ? Id : TrackId)} · {CarId} · {Layout} · {RecordedAt:yyyy-MM-dd HH:mm:ss}";
}

public enum TrackGeometrySource { SessionMatched, LegacyManual }

public sealed record RecordingSession(
    SessionIdentity Identity,
    TrackGeometry Track,
    TrackGeometrySource GeometrySource,
    IReadOnlyList<TelemetryLap> Laps,
    IReadOnlyList<TrackSection> Sections)
{
    /// <summary>Optional session-matched simulator metadata, independent of computed curvature candidates.</summary>
    public TrackSectionMap? SimulatorSections { get; init; }

    public TelemetryLap? BestLap => Laps.Where(lap => lap.Result.IsReferenceEligible)
        .MinBy(lap => lap.Result.Time);
}
