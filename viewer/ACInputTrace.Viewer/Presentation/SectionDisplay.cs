using ACInputTrace.Core.Analysis;
using ACInputTrace.Viewer.Resources;

namespace ACInputTrace.Viewer.Presentation;

/// <summary>Presentation identity of a simulator region; equal names alone do not identify a region.</summary>
public sealed record SectionGroupLabel(int RegionIndex, string Name);

public sealed record SectionChoice(TrackSection Section, string Name, string Description, string CandidateLabel,
    string SelectorLabel, SectionGroupLabel? Group)
{
    public bool IsNamed => Group is not null;
}

/// <summary>Session-specific presentation of existing curvature candidates. Names never change their timing gates.</summary>
public sealed class SectionDisplay
{
    private readonly Dictionary<TrackSection, SectionChoice> choices = new();
    public static SectionDisplay Empty { get; } = new([], null);

    public SectionDisplay(IEnumerable<TrackSection> sections, IReadOnlyList<SectionPeakGroup>? groups)
    {
        var orderedSections = sections.ToArray();
        foreach (var section in orderedSections)
            choices.Add(section, OrdinalChoice(section));

        if (groups is not null)
        {
            var repeatedNames = groups.Where(group => group.Region.IsNamed && group.Candidates.Count > 0)
                .GroupBy(group => group.Region.Name!, StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

            for (var index = 0; index < groups.Count; index++)
            {
                var group = groups[index];
                if (group.Region.Name is not { } name) continue;
                var groupLabel = new SectionGroupLabel(index, name);
                foreach (var candidate in group.Candidates)
                {
                    if (!choices.ContainsKey(candidate)) continue;
                    var ordinal = OrdinalName(candidate);
                    var label = group.Candidates.Count > 1 || repeatedNames.Contains(name)
                        ? string.Format(UiText.NamedCandidateFormat, name, ordinal) : name;
                    choices[candidate] = new(candidate, label,
                        string.Format(UiText.NamedCandidateDescription, name, ordinal), ordinal, label, groupLabel);
                }
            }

            // A wrapping region can have separated runs in the circuit's ordinal ordering.
            // Start each run with its full name, never combine different regions with equal names.
            SectionGroupLabel? previousGroup = null;
            foreach (var section in orderedSections)
            {
                var choice = choices[section];
                if (choice.Group is not null && choice.Group == previousGroup)
                    choices[section] = choice with { SelectorLabel = string.Format(UiText.ContinuationCandidateFormat, choice.CandidateLabel) };
                previousGroup = choice.Group;
            }
        }

        Choices = Array.AsReadOnly(orderedSections.Select(section => choices[section]).ToArray());
    }

    public IReadOnlyList<SectionChoice> Choices { get; }
    public SectionChoice For(TrackSection section) => choices.TryGetValue(section, out var choice) ? choice : OrdinalChoice(section);

    /// <summary>A full-circuit map uses one caption for each named region, anchored at its first
    /// available curvature peak. Unnamed candidates retain their individual ordinal labels.</summary>
    public IEnumerable<(TrackSection Candidate, string Name)> CircuitLabels(IEnumerable<TrackSection> sections)
    {
        var shownGroups = new HashSet<SectionGroupLabel>();
        foreach (var section in sections)
        {
            if (section.Number == 0 || !section.CurvaturePeakProgress.HasValue) continue;
            var choice = For(section);
            if (choice.Group is { } group)
            {
                if (shownGroups.Add(group))
                    yield return (section, group.Name);
            }
            else
                yield return (section, choice.CandidateLabel);
        }
    }

    private static SectionChoice OrdinalChoice(TrackSection section)
    {
        var name = OrdinalName(section);
        return new(section, name, name, name, name, null);
    }

    private static string OrdinalName(TrackSection section) => section.Number == 0 ? UiText.FullCircuit :
        string.Format(UiText.CornerNumberFormat, section.Number);
}
