using ACInputTrace.Core.Analysis;

namespace ACInputTrace.Core.Model;

public sealed record SessionIdentity(string Id, DateTime? RecordedAt, string CarId, string TrackId, string Layout)
{
    public string DisplayName => $"{(string.IsNullOrEmpty(TrackId) ? Id : TrackId)} · {CarId} · {Layout} · {RecordedAt:yyyy-MM-dd HH:mm:ss}";
}

public sealed record RecordingSession(
    SessionIdentity Identity,
    TrackGeometry Track,
    string GeometryDescription,
    IReadOnlyList<TelemetryLap> Laps,
    IReadOnlyList<TrackSection> Sections)
{
    public TelemetryLap? BestLap => Laps.Where(lap => lap.Result.IsReferenceEligible)
        .MinBy(lap => lap.Result.Time);
}
