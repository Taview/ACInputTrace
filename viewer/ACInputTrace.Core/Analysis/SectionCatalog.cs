using ACInputTrace.Core.Model;

namespace ACInputTrace.Core.Analysis;

/// <summary>Simulator intervals have precedence. Calculated candidate windows are the metadata-free fallback.</summary>
public static class SectionCatalog
{
    public static IReadOnlyList<TrackSection> Create(TrackSectionMap? map, IReadOnlyList<TrackSection> candidates)
    {
        if (map is null) return candidates;
        var sections = SectionPeakGrouping.Group(map, candidates)
            .Select((group, index) =>
            {
                var peaks = group.Candidates.Select((candidate, peakIndex) =>
                    new SectionPeak(peakIndex + 1, candidate.CurvaturePeakProgress!.Value == 1
                        ? 0 : candidate.CurvaturePeakProgress.Value, candidate.SignedAngleDegrees)).ToArray();
                return new TrackSection(index + 1, group.Region.EntryProgress, group.Region.ExitProgress,
                    group.Region.Name, Array.AsReadOnly(peaks));
            });
        return Array.AsReadOnly(sections.Prepend(TrackSection.FullCircuit).ToArray());
    }
}
