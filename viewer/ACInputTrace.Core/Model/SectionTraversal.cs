using ACInputTrace.Core.Analysis;

namespace ACInputTrace.Core.Model;

/// <summary>One continuous traversal of a section. Sample time is relative to the entry lap's recording clock,
/// including a verified successor when a section crosses start/finish.</summary>
public sealed class SectionTraversal
{
    private readonly TrackSection section;
    private readonly TelemetryLap lap;
    private readonly TelemetryLap? successor;
    private readonly double successorOffset;
    private readonly TelemetrySample[] progressSamples;

    private SectionTraversal(TrackSection section, TelemetryLap lap, TelemetryLap? successor, IReadOnlyList<TelemetrySample> rows)
    {
        this.section = section;
        this.lap = lap;
        this.successor = successor;
        successorOffset = successor is null ? 0 : successor.RecordingStartSeconds - lap.RecordingStartSeconds;
        Samples = rows;
        var traversal = new List<TelemetrySample>();
        foreach (var row in rows)
            if (section.Contains(row.Progress) && (traversal.Count == 0 || section.DistanceFromEntry(row.Progress) > section.DistanceFromEntry(traversal[^1].Progress)))
                traversal.Add(row);
        progressSamples = traversal.ToArray();
    }

    public IReadOnlyList<TelemetrySample> Samples { get; }
    public IReadOnlyList<TelemetrySample> ProgressSamples => progressSamples;
    public double StartSeconds => Samples[0].TimeSeconds;
    public double EndSeconds => Samples[^1].TimeSeconds;
    public bool IsReferenceEligible => lap.Result.IsReferenceEligible && (successor is null || successor.Result.IsReferenceEligible);

    public static SectionTraversal? Create(TelemetryLap lap, TrackSection section, RecordingSession? session = null)
    {
        var next = session?.Laps.FirstOrDefault(candidate => candidate.Number == lap.Number + 1);
        var previous = session?.Laps.FirstOrDefault(candidate => candidate.Number == lap.Number - 1);

        bool TryEntry(out TelemetrySample entry)
        {
            if (lap.TryAtProgress(section.EntryProgress, out entry)) return true;
            if (section.EntryProgress != 0 || previous is null || !previous.TryFinishLineCrossing(lap, out var crossing))
                return false;
            entry = crossing with { Progress = 0, LapTimeSeconds = 0,
                TimeSeconds = crossing.TimeSeconds + previous.RecordingStartSeconds - lap.RecordingStartSeconds };
            return true;
        }

        bool TryExit(out TelemetrySample exit)
        {
            if (lap.TryAtProgress(section.ExitProgress, out exit)) return true;
            return section.ExitProgress == 1 && next is not null && lap.TryFinishLineCrossing(next, out exit);
        }

        if (!TryEntry(out var entry)) return null;
        if (!section.WrapsStartFinish)
        {
            return TryExit(out var exit) && lap.GetContinuousSamplesBetween(entry, exit) is { } rows
                ? new(section, lap, null, rows) : null;
        }

        if (next is null || !lap.TryFinishLineCrossing(next, out var seam)) return null;
        var offset = next.RecordingStartSeconds - lap.RecordingStartSeconds;
        var nextEntry = seam with { Progress = 0, LapTimeSeconds = 0, TimeSeconds = seam.TimeSeconds - offset };
        if (!next.TryAtProgress(section.ExitProgress, out var nextExit) ||
            lap.GetContinuousSamplesBetween(entry, seam) is not { } tail ||
            next.GetContinuousSamplesBetween(nextEntry, nextExit) is not { } head)
            return null;

        // Both fragments belong to this actual chronological crossing, not two unrelated portions of one lap.
        var combined = tail.Concat(head.Select((row, index) => row with
            { TimeSeconds = index == 0 ? seam.TimeSeconds : row.TimeSeconds + offset })).ToArray();
        return new(section, lap, next, Array.AsReadOnly(combined));
    }

    public TelemetrySample AtTime(double time)
    {
        var index = Floor(Samples, time, byDistance: false);
        var first = Samples[index];
        if (index == Samples.Count - 1 || time <= first.TimeSeconds) return first;
        var second = Samples[index + 1];
        var duration = second.TimeSeconds - first.TimeSeconds;
        return duration > 0 ? Interpolate(first, second, (time - first.TimeSeconds) / duration) : second;
    }

    public bool TryAtProgress(double progress, out TelemetrySample sample)
    {
        sample = default;
        if (!section.Contains(progress)) return false;
        return TryAtDistance(section.DistanceFromEntry(progress), out sample);
    }

    public bool TryAtDistance(double distance, out TelemetrySample sample)
    {
        sample = default;
        if (progressSamples.Length == 0 || distance < 0 || distance > section.LengthProgress) return false;
        var index = Floor(progressSamples, distance, byDistance: true);
        var first = progressSamples[index];
        var start = section.DistanceFromEntry(first.Progress);
        if (distance == start || index == progressSamples.Length - 1)
        {
            if (Math.Abs(distance - start) > 1e-10) return false;
            sample = first;
            return true;
        }
        var second = progressSamples[index + 1];
        var end = section.DistanceFromEntry(second.Progress);
        if (!IsContinuous(first, second)) return false;
        sample = Interpolate(first, second, (distance - start) / (end - start));
        return true;
    }

    public bool IsContinuous(TelemetrySample first, TelemetrySample second) =>
        lap.IsContinuous(first with { Progress = section.DistanceFromEntry(first.Progress), LapTimeSeconds = first.TimeSeconds },
            second with { Progress = section.DistanceFromEntry(second.Progress), LapTimeSeconds = second.TimeSeconds });

    public MotionState AnalyzeMotion(MotionAnalyzer motion, TelemetrySample sample)
    {
        if (successor is not null && sample.TimeSeconds >= successorOffset)
            return motion.Analyze(successor, sample with { TimeSeconds = sample.TimeSeconds - successorOffset });
        return motion.Analyze(lap, sample);
    }

    private TelemetrySample Interpolate(TelemetrySample first, TelemetrySample second, double fraction)
    {
        if (fraction <= 0) return first;
        if (fraction >= 1) return second;
        var sample = TelemetrySample.Interpolate(first, second, fraction);
        if (!section.WrapsStartFinish || first.Progress <= second.Progress) return sample;
        // Interpolate across the seam on unwrapped spline distance, not backwards across the circuit.
        var distance = section.DistanceFromEntry(first.Progress) +
            (section.DistanceFromEntry(second.Progress) - section.DistanceFromEntry(first.Progress)) * fraction;
        return sample with { Progress = section.ProgressAtDistance(distance),
            LapTimeSeconds = distance < 1 - section.EntryProgress
                ? first.LapTimeSeconds + sample.TimeSeconds - first.TimeSeconds
                : second.LapTimeSeconds - (second.TimeSeconds - sample.TimeSeconds) };
    }

    private int Floor(IReadOnlyList<TelemetrySample> rows, double value, bool byDistance)
    {
        var low = 0;
        var high = rows.Count - 1;
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            var key = byDistance ? section.DistanceFromEntry(rows[middle].Progress) : rows[middle].TimeSeconds;
            if (key <= value) low = middle;
            else high = middle - 1;
        }
        return low;
    }
}
