using ACInputTrace.Core.Model;

namespace ACInputTrace.Core.Analysis;

/// <summary>A simulator region and its calculated curvature candidates in driving order.</summary>
public sealed record SectionPeakGroup(TrackSectionRegion Region, IReadOnlyList<TrackSection> Candidates);

/// <summary>Assigns peaks using spline progress alone, not the candidate timing gates or an assumed racing line.</summary>
public static class SectionPeakGrouping
{
    public static IReadOnlyList<SectionPeakGroup> Group(TrackSectionMap map, IEnumerable<TrackSection> candidates)
    {
        var groups = map.Regions.ToDictionary(region => region, _ => new List<TrackSection>());
        foreach (var candidate in candidates)
        {
            if (candidate.Number == 0 || candidate.CurvaturePeakProgress is not double peak) continue;
            if (map.AtProgress(peak) is { } region)
                groups[region].Add(candidate);
        }

        return Array.AsReadOnly(map.Regions.Select(region => new SectionPeakGroup(region,
            Array.AsReadOnly(groups[region].OrderBy(candidate => ProgressFromEntry(region, candidate.CurvaturePeakProgress!.Value))
                .ThenBy(candidate => candidate.Number).ToArray()))).ToArray());
    }

    private static double ProgressFromEntry(TrackSectionRegion region, double progress)
    {
        // Order the two sides of a wrapping region by traversal, not ascending coordinate.
        if (progress == 1) progress = 0;
        var distance = progress - region.EntryProgress;
        return distance < 0 ? distance + 1 : distance;
    }
}
