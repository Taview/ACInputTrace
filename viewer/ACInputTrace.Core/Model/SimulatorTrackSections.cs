namespace ACInputTrace.Core.Model;

/// <summary>A simulator-supplied INI entry, not an official turn number.</summary>
public sealed record SimulatorSectionDefinition(int SourceIndex, string Name, double EntryProgress, double ExitProgress);

/// <summary>A nonwrapping, half-open interval of normalized spline progress.</summary>
public readonly record struct TrackProgressInterval(double StartProgress, double EndProgress)
{
    public double Length => EndProgress - StartProgress;
}

/// <summary>A named section or an uncovered interval, with fragments in driving order.</summary>
public sealed class TrackSectionRegion
{
    internal TrackSectionRegion(string? name, IEnumerable<TrackProgressInterval> intervals, IEnumerable<int> sourceIndices)
    {
        Name = name;
        Intervals = Array.AsReadOnly(intervals.ToArray());
        SourceIndices = Array.AsReadOnly(sourceIndices.ToArray());
    }

    public string? Name { get; }
    public IReadOnlyList<TrackProgressInterval> Intervals { get; }
    public IReadOnlyList<int> SourceIndices { get; }
    public bool IsNamed => Name is not null;
    public bool WrapsStartFinish => Intervals.Count > 1;
    public double EntryProgress => Intervals[0].StartProgress;
    public double ExitProgress => Intervals[^1].EndProgress;
    public double NormalizedLength => Intervals.Sum(interval => interval.Length);
}
