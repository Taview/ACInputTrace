using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;

namespace ACInputTrace.Core.Playback;

public enum GhostSynchronization { Distance, Time }

public readonly record struct ReplayFrame(
    TelemetrySample Selected, TelemetrySample? Ghost, MotionState Motion, MotionState? GhostMotion,
    CorridorMargins Margins, double? DeltaSeconds);

/// <summary>Immutable lap selection and frame sampling. UI controls the playback clock.</summary>
public sealed class ReplayTimeline
{
    private readonly MotionAnalyzer motion;

    public ReplayTimeline(RecordingSession session, TelemetryLap selectedLap, TelemetryLap? ghostLap,
        TrackSection section, MotionAnalyzer motion)
    {
        Session = session;
        SelectedLap = selectedLap;
        GhostLap = ghostLap;
        Section = section;
        this.motion = motion;
        StartSeconds = 0;
        EndSeconds = selectedLap.DurationSeconds;
        if (section.Number != 0 &&
            selectedLap.TryAtProgress(section.EntryProgress, out var entry) &&
            selectedLap.TryAtProgress(section.ExitProgress, out var exit) && exit.TimeSeconds > entry.TimeSeconds)
        {
            StartSeconds = entry.TimeSeconds;
            EndSeconds = exit.TimeSeconds;
        }
        else if (section.Number != 0)
        {
            // Partial laps remain inspectable without pretending their missing gates exist.
            var inside = selectedLap.Samples.Where(sample => section.Contains(sample.Progress)).ToArray();
            if (inside.Length > 0)
            {
                StartSeconds = inside[0].TimeSeconds;
                EndSeconds = inside[^1].TimeSeconds;
            }
        }
        if (ghostLap is not null)
        {
            if (section.Number == 0)
            {
                if (selectedLap.Result.IsComplete && ghostLap.Result.IsComplete)
                    TotalDeltaSeconds = (selectedLap.Result.Time - ghostLap.Result.Time).TotalSeconds;
            }
            else
            {
                SectionComparison = SectionTimeComparison.Create(selectedLap, ghostLap, section);
                TotalDeltaSeconds = SectionComparison?.TotalDeltaSeconds;
            }
        }

        PeakSlip = motion.FindPeak(selectedLap, section);
        if (PeakSlip is { } peak && (peak.TimeSeconds < StartSeconds || peak.TimeSeconds > EndSeconds))
            PeakSlip = null;
    }

    public RecordingSession Session { get; }
    public TelemetryLap SelectedLap { get; }
    public TelemetryLap? GhostLap { get; }
    public TrackSection Section { get; }
    public double StartSeconds { get; }
    public double EndSeconds { get; }
    public SideslipEvent? PeakSlip { get; }
    public SectionTimeComparison? SectionComparison { get; }
    public double? TotalDeltaSeconds { get; }

    public ReplayFrame FrameAt(double timeSeconds, GhostSynchronization synchronization)
    {
        var selected = SelectedLap.AtTime(Math.Clamp(timeSeconds, StartSeconds, EndSeconds));
        TelemetrySample? ghost = null;
        if (GhostLap is { } reference)
        {
            if (synchronization == GhostSynchronization.Distance && reference.TryAtProgress(selected.Progress, out var sameDistance))
                ghost = sameDistance;
            else if (synchronization == GhostSynchronization.Time && timeSeconds <= reference.DurationSeconds)
                ghost = reference.AtTime(timeSeconds);
        }

        double? delta = null;
        if (GhostLap is { Result.IsComplete: true } comparison && SelectedLap.Result.IsComplete &&
            SelectedLap.TryAtProgress(selected.Progress, out var selectedAtDistance) &&
            comparison.TryAtProgress(selected.Progress, out var ghostAtDistance))
            delta = selectedAtDistance.LapTimeSeconds - ghostAtDistance.LapTimeSeconds;

        return new(selected, ghost, motion.Analyze(SelectedLap, selected),
            ghost is { } sample && GhostLap is { } lap ? motion.Analyze(lap, sample) : null,
            Session.Track.Margins(selected), delta);
    }

    public double? SideslipDegrees(TelemetrySample sample) => motion.SideslipDegrees(sample);

    public double? TimeAtProgress(double progress) =>
        SelectedLap.TryAtProgress(Math.Clamp(progress, Section.EntryProgress, Section.ExitProgress), out var sample)
            ? Math.Clamp(sample.TimeSeconds, StartSeconds, EndSeconds) : null;
}
