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
    private readonly SectionTraversal? selectedTraversal;
    private readonly SectionTraversal? ghostTraversal;
    private readonly IReadOnlyList<TelemetrySample> selectedTrace;
    private readonly IReadOnlyList<TelemetrySample> ghostTrace;

    public ReplayTimeline(RecordingSession session, TelemetryLap selectedLap, TelemetryLap? ghostLap,
        TrackSection section, MotionAnalyzer motion, RecordingSession? ghostSession = null)
    {
        Session = session;
        SelectedLap = selectedLap;
        GhostLap = ghostLap;
        Section = section;
        this.motion = motion;

        if (section.Number != 0)
        {
            selectedTraversal = SectionTraversal.Create(selectedLap, section, session);
            if (ghostLap is not null)
                ghostTraversal = SectionTraversal.Create(ghostLap, section, ghostSession ?? (session.Laps.Contains(ghostLap) ? session : null));
        }
        selectedTrace = TraceFor(selectedLap, selectedTraversal);
        ghostTrace = ghostLap is null ? [] : TraceFor(ghostLap, ghostTraversal);

        if (section.Number == 0)
        {
            StartSeconds = 0;
            EndSeconds = selectedLap.DurationSeconds;
        }
        else if (selectedTraversal is not null)
        {
            StartSeconds = selectedTraversal.StartSeconds;
            EndSeconds = selectedTraversal.EndSeconds;
        }
        else if (selectedTrace.Count > 0)
        {
            // Incomplete crossings remain inspectable, but are never compared as complete sections.
            StartSeconds = selectedTrace[0].TimeSeconds;
            EndSeconds = selectedTrace[^1].TimeSeconds;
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
                SectionComparison = SectionTimeComparison.Create(selectedTraversal, ghostTraversal, section);
                if (selectedTraversal is not null && ghostTraversal is not null)
                    TotalDeltaSeconds = (selectedTraversal.EndSeconds - selectedTraversal.StartSeconds) -
                        (ghostTraversal.EndSeconds - ghostTraversal.StartSeconds);
            }
        }

        PeakSlip = section.Number == 0 ? motion.FindPeak(selectedLap, section) : FindPeak(selectedTrace);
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
    public IReadOnlyList<TelemetrySample> SelectedTrace => selectedTrace;
    public IReadOnlyList<TelemetrySample> GhostTrace => ghostTrace;
    public IReadOnlyList<TelemetrySample> SelectedReplaySamples => selectedTraversal?.Samples ?? SelectedLap.Samples;
    public IReadOnlyList<TelemetrySample> GhostReplaySamples => ghostTraversal?.Samples ?? GhostLap?.Samples ?? [];
    public bool HasCompleteSelectedTraversal => selectedTraversal is not null;
    public bool HasCompleteGhostTraversal => ghostTraversal is not null;

    public ReplayFrame FrameAt(double timeSeconds, GhostSynchronization synchronization)
    {
        var time = Math.Clamp(timeSeconds, StartSeconds, EndSeconds);
        var selected = selectedTraversal?.AtTime(time) ?? SelectedLap.AtTime(time);
        TelemetrySample? ghost = null;
        if (GhostLap is { } reference)
        {
            if (synchronization == GhostSynchronization.Distance && TryAtProgress(reference, ghostTraversal, selected.Progress, out var sameDistance))
                ghost = sameDistance;
            else if (synchronization == GhostSynchronization.Time)
            {
                if (ghostTraversal is { } traversal && timeSeconds >= traversal.StartSeconds && timeSeconds <= traversal.EndSeconds)
                    ghost = traversal.AtTime(timeSeconds);
                else if (timeSeconds >= 0 && timeSeconds <= reference.DurationSeconds &&
                    (!Section.WrapsStartFinish || reference.AtTime(timeSeconds).Progress >= Section.EntryProgress))
                    ghost = reference.AtTime(timeSeconds);
            }
        }

        double? delta = null;
        if (GhostLap is { Result.IsComplete: true } comparison && SelectedLap.Result.IsComplete &&
            TryAtProgress(SelectedLap, selectedTraversal, selected.Progress, out var selectedAtDistance) &&
            TryAtProgress(comparison, ghostTraversal, selected.Progress, out var ghostAtDistance))
        {
            // For a wrapping section use the entry lap clock extended into its actual successor.
            delta = Section.WrapsStartFinish
                ? selectedAtDistance.TimeSeconds + SelectedLap.Samples[0].LapTimeSeconds -
                    ghostAtDistance.TimeSeconds - comparison.Samples[0].LapTimeSeconds
                : selectedAtDistance.LapTimeSeconds - ghostAtDistance.LapTimeSeconds;
        }

        return new(selected, ghost, selectedTraversal?.AnalyzeMotion(motion, selected) ?? motion.Analyze(SelectedLap, selected),
            ghost is { } sample && GhostLap is { } lap
                ? ghostTraversal?.AnalyzeMotion(motion, sample) ?? motion.Analyze(lap, sample) : null,
            Session.Track.Margins(selected), delta);
    }

    public double? SideslipDegrees(TelemetrySample sample) => motion.SideslipDegrees(sample);

    public bool IsTraceContinuous(TelemetryLap lap, TelemetrySample first, TelemetrySample second) =>
        (ReferenceEquals(lap, SelectedLap) ? selectedTraversal : ghostTraversal)?.IsContinuous(first, second)
            ?? lap.IsContinuous(first, second);

    public double? TimeAtProgress(double progress) =>
        TryAtProgress(SelectedLap, selectedTraversal, progress, out var sample) &&
        sample.TimeSeconds >= StartSeconds && sample.TimeSeconds <= EndSeconds ? sample.TimeSeconds : null;

    private bool TryAtProgress(TelemetryLap lap, SectionTraversal? traversal, double progress, out TelemetrySample sample)
    {
        if (traversal is not null) return traversal.TryAtProgress(progress, out sample);
        sample = default;
        if (Section.WrapsStartFinish && progress < Section.EntryProgress || !Section.Contains(progress)) return false;
        return lap.TryAtProgress(progress, out sample);
    }

    private IReadOnlyList<TelemetrySample> TraceFor(TelemetryLap lap, SectionTraversal? traversal)
    {
        if (traversal is not null) return traversal.ProgressSamples;
        if (Section.Number == 0) return lap.ProgressSamples;
        return lap.ProgressSamples.Where(sample => Section.Contains(sample.Progress) &&
            (!Section.WrapsStartFinish || sample.Progress >= Section.EntryProgress)).ToArray();
    }

    private SideslipEvent? FindPeak(IEnumerable<TelemetrySample> samples)
    {
        SideslipEvent? peak = null;
        foreach (var sample in samples)
        {
            if (motion.SideslipDegrees(sample) is not { } angle) continue;
            if (peak is null || Math.Abs(angle) > Math.Abs(peak.Value.Degrees))
                peak = new(sample.TimeSeconds, sample.Progress, angle);
        }
        return peak;
    }
}
