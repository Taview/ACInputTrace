using ACInputTrace.Core.Analysis;

namespace ACInputTrace.Core.Model;

public sealed record LapResult(TimeSpan Time, bool? IsValid, bool IsComplete)
{
    public bool IsReferenceEligible => IsValid == true && IsComplete;
}

public sealed class TelemetryLap
{
    private readonly TelemetrySample[] samples;
    private readonly TelemetrySample[] progressSamples;
    private readonly AnalysisOptions options;

    public TelemetryLap(int number, IEnumerable<TelemetrySample> recordedSamples, LapResult result, AnalysisOptions options)
    {
        Number = number;
        Result = result;
        this.options = options;
        samples = recordedSamples.ToArray();
        if (samples.Length < 2)
            throw new ArgumentException("At least two telemetry samples are required.", nameof(recordedSamples));

        var firstTime = samples[0].TimeSeconds;
        RecordingStartSeconds = firstTime;
        var previousTime = firstTime;
        for (var index = 0; index < samples.Length; index++)
        {
            var sample = samples[index];
            if (!double.IsFinite(sample.TimeSeconds) || !double.IsFinite(sample.Progress) ||
                sample.Progress is < 0 or > 1 ||
                index > 0 && sample.TimeSeconds < previousTime)
                throw new ArgumentException("Samples require ordered, finite timestamps and normalized progress.", nameof(recordedSamples));
            previousTime = sample.TimeSeconds;
            samples[index] = sample with { TimeSeconds = sample.TimeSeconds - firstTime };
        }

        if (samples[^1].TimeSeconds <= 0)
            throw new ArgumentException("Lap has no elapsed recording time.", nameof(recordedSamples));

        Samples = Array.AsReadOnly(samples);
        progressSamples = SelectProgressTraversal();
        ProgressSamples = Array.AsReadOnly(progressSamples);
    }

    public int Number { get; }
    public LapResult Result { get; }
    public IReadOnlyList<TelemetrySample> Samples { get; }
    public IReadOnlyList<TelemetrySample> ProgressSamples { get; }
    public double RecordingStartSeconds { get; }
    public double DurationSeconds => samples[^1].TimeSeconds;

    public bool IsContinuous(TelemetrySample first, TelemetrySample second) =>
        second.TimeSeconds >= first.TimeSeconds &&
        second.TimeSeconds - first.TimeSeconds <= options.MaximumInterpolationGapSeconds &&
        second.LapTimeSeconds >= first.LapTimeSeconds &&
        (second.Position.Planar - first.Position.Planar).Length <= options.MaximumInterpolationGapMeters &&
        Math.Abs(second.Progress - first.Progress) <= options.ProgressWrapThreshold;

    public TelemetrySample AtTime(double seconds)
    {
        var index = FindTimeIndex(seconds);
        var first = samples[index];
        if (index == samples.Length - 1 || seconds <= first.TimeSeconds) return first;
        var second = samples[index + 1];
        var duration = second.TimeSeconds - first.TimeSeconds;
        if (duration <= 0) return second;
        if (!IsContinuous(first, second))
            return seconds - first.TimeSeconds < second.TimeSeconds - seconds ? first : second;
        return TelemetrySample.Interpolate(first, second, Math.Clamp((seconds - first.TimeSeconds) / duration, 0, 1));
    }

    public int FindTimeIndex(double seconds) => FindFloor(samples, seconds, byProgress: false);

    public bool TryAtProgress(double progress, out TelemetrySample sample)
    {
        sample = default;
        if (progressSamples.Length < 2 || !double.IsFinite(progress) ||
            progress < progressSamples[0].Progress || progress > progressSamples[^1].Progress)
            return false;

        var index = FindFloor(progressSamples, progress, byProgress: true);
        var first = progressSamples[index];
        if (index == progressSamples.Length - 1 || progress == first.Progress)
        {
            sample = first;
            return true;
        }

        var second = progressSamples[index + 1];
        if (!IsContinuous(first, second)) return false;
        sample = TelemetrySample.Interpolate(first, second,
            (progress - first.Progress) / (second.Progress - first.Progress));
        return true;
    }

    /// <summary>Returns the recorded interval including interpolated gates, or null if coverage is incomplete.</summary>
    public IReadOnlyList<TelemetrySample>? GetContinuousSectionSamples(TrackSection section)
    {
        if (section.WrapsStartFinish || !TryAtProgress(section.EntryProgress, out var entry) ||
            !TryAtProgress(section.ExitProgress, out var exit))
            return null;
        return GetContinuousSamplesBetween(entry, exit);
    }

    internal IReadOnlyList<TelemetrySample>? GetContinuousSamplesBetween(TelemetrySample entry, TelemetrySample exit)
    {
        if (exit.TimeSeconds <= entry.TimeSeconds) return null;

        var rows = new List<TelemetrySample> { entry };
        var firstIndex = entry.TimeSeconds < samples[0].TimeSeconds ? -1 : FindTimeIndex(entry.TimeSeconds);
        var lastIndex = FindTimeIndex(exit.TimeSeconds);
        for (var index = firstIndex + 1; index <= lastIndex; index++)
        {
            var sample = samples[index];
            if (sample.TimeSeconds > entry.TimeSeconds && sample.TimeSeconds < exit.TimeSeconds)
                rows.Add(sample);
        }
        rows.Add(exit);
        for (var index = 1; index < rows.Count; index++)
            if (!IsContinuous(rows[index - 1], rows[index])) return null;

        return rows.AsReadOnly();
    }

    internal bool TryFinishLineCrossing(TelemetryLap next, out TelemetrySample gate)
    {
        gate = default;
        if (next.Number != Number + 1) return false;
        var last = samples[^1];
        var first = next.samples[0];
        var elapsed = next.RecordingStartSeconds + first.TimeSeconds - RecordingStartSeconds - last.TimeSeconds;
        var distance = 1 - last.Progress + first.Progress;
        if (elapsed <= 0 || elapsed > options.MaximumInterpolationGapSeconds ||
            last.Progress <= first.Progress || distance > options.ProgressWrapThreshold ||
            first.LapTimeSeconds >= last.LapTimeSeconds ||
            (first.Position.Planar - last.Position.Planar).Length > options.MaximumInterpolationGapMeters)
            return false;

        var fraction = distance > 0 ? (1 - last.Progress) / distance : 0;
        var adjustedFirst = first with { TimeSeconds = last.TimeSeconds + elapsed, Progress = first.Progress + 1,
            LapTimeSeconds = last.LapTimeSeconds + elapsed };
        gate = TelemetrySample.Interpolate(last, adjustedFirst, fraction) with { Progress = 1 };
        return true;
    }

    private TelemetrySample[] SelectProgressTraversal()
    {
        // Choose the traversal with the widest progress coverage. A finish-line
        // wrap, reset or outlap must not be joined to another traversal.
        var best = new List<TelemetrySample>();
        var current = new List<TelemetrySample>();
        foreach (var sample in samples)
        {
            if (current.Count > 0 && current[^1].Progress - sample.Progress > options.ProgressWrapThreshold)
            {
                if (Coverage(current) >= Coverage(best)) best = current;
                current = new List<TelemetrySample>();
            }
            if (current.Count == 0 || sample.Progress > current[^1].Progress)
                current.Add(sample);
        }
        if (Coverage(current) >= Coverage(best)) best = current;
        return best.ToArray();
    }

    private static double Coverage(List<TelemetrySample> traversal) =>
        traversal.Count < 2 ? 0 : traversal[^1].Progress - traversal[0].Progress;

    private static int FindFloor(TelemetrySample[] source, double value, bool byProgress)
    {
        var low = 0;
        var high = source.Length - 1;
        while (low < high)
        {
            var middle = low + (high - low + 1) / 2;
            var key = byProgress ? source[middle].Progress : source[middle].TimeSeconds;
            if (key <= value) low = middle;
            else high = middle - 1;
        }
        return low;
    }
}
