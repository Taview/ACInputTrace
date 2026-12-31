namespace ACInputTrace.Core.Model;

/// <summary>
/// Preserves only simulator-defined regions; gaps remain uncovered.
/// No assumed track-specific turn numbering or driving-line geometry.
/// </summary>
public sealed class TrackSectionMap
{
    public TrackSectionMap(IEnumerable<SimulatorSectionDefinition> definitions)
    {
        Definitions = Array.AsReadOnly(definitions.ToArray());
        if (Definitions.Count == 0) throw new FormatException("No section definitions.");
        var indices = new HashSet<int>();
        var fragments = new List<(SimulatorSectionDefinition Definition, TrackProgressInterval Interval)>();
        foreach (var definition in Definitions)
        {
            if (definition.SourceIndex < 0 || !indices.Add(definition.SourceIndex))
                throw new FormatException($"Invalid or duplicate section index {definition.SourceIndex}.");
            var entry = definition.EntryProgress;
            var exit = definition.ExitProgress;
            if (string.IsNullOrWhiteSpace(definition.Name) || !IsProgress(entry) || !IsProgress(exit) ||
                entry == exit || (entry == 1 && exit == 0))
                throw new FormatException($"Invalid section range or name in SECTION_{definition.SourceIndex}.");

            if (entry < exit)
                fragments.Add((definition, new(entry, exit)));
            else
            {
                if (entry < 1) fragments.Add((definition, new(entry, 1)));
                if (exit > 0) fragments.Add((definition, new(0, exit)));
            }
        }

        var regions = new List<TrackSectionRegion>();
        double cursor = 0;
        foreach (var fragment in fragments.OrderBy(fragment => fragment.Interval.StartProgress))
        {
            var interval = fragment.Interval;
            if (interval.StartProgress < cursor)
                throw new FormatException($"Overlapping range in SECTION_{fragment.Definition.SourceIndex}.");
            regions.Add(new(fragment.Definition.Name, [interval], [fragment.Definition.SourceIndex]));
            cursor = interval.EndProgress;
        }

        // Only join touching end/start fragments with the same name.
        // Keep disjoint repeated names separate, including across the seam.
        if (regions.Count > 1 && regions[0].EntryProgress == 0 && regions[^1].ExitProgress == 1 &&
            string.Equals(regions[0].Name, regions[^1].Name, StringComparison.Ordinal))
        {
            var first = regions[0];
            var last = regions[^1];
            regions[0] = new(first.Name, last.Intervals.Concat(first.Intervals),
                last.SourceIndices.Concat(first.SourceIndices).Distinct());
            regions.RemoveAt(regions.Count - 1);
        }

        Regions = regions.AsReadOnly();
        NamedCoverage = Regions.Sum(region => region.NormalizedLength);
    }

    /// <summary>Original simulator definitions in file order.</summary>
    public IReadOnlyList<SimulatorSectionDefinition> Definitions { get; }

    /// <summary>Nonoverlapping simulator-defined regions in circuit order. Gaps are not regions.</summary>
    public IReadOnlyList<TrackSectionRegion> Regions { get; }

    public double NamedCoverage { get; }

    public TrackSectionRegion? AtProgress(double progress)
    {
        if (!IsProgress(progress)) throw new ArgumentOutOfRangeException(nameof(progress));
        // Progress 1 and 0 identify the same point on the closed spline.
        if (progress == 1) progress = 0;
        return Regions.FirstOrDefault(region => region.Intervals.Any(interval =>
            progress >= interval.StartProgress && progress < interval.EndProgress));
    }

    private static bool IsProgress(double value) => double.IsFinite(value) && value is >= 0 and <= 1;
}
