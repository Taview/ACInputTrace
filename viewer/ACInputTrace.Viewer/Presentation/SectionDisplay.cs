using ACInputTrace.Core.Analysis;
using ACInputTrace.Viewer.Resources;

namespace ACInputTrace.Viewer.Presentation;

public sealed record SectionChoice(TrackSection Section, string Name, string Description, bool IsNamed);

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

            foreach (var group in groups)
            {
                if (group.Region.Name is not { } name) continue;
                foreach (var candidate in group.Candidates)
                {
                    if (!choices.ContainsKey(candidate)) continue;
                    var ordinal = OrdinalName(candidate);
                    var label = group.Candidates.Count > 1 || repeatedNames.Contains(name)
                        ? string.Format(UiText.NamedCandidateFormat, name, ordinal) : name;
                    choices[candidate] = new(candidate, label,
                        string.Format(UiText.NamedCandidateDescription, name, ordinal), true);
                }
            }
        }

        Choices = Array.AsReadOnly(orderedSections.Select(section => choices[section]).ToArray());
    }

    public IReadOnlyList<SectionChoice> Choices { get; }
    public SectionChoice For(TrackSection section) => choices.TryGetValue(section, out var choice) ? choice : OrdinalChoice(section);

    private static SectionChoice OrdinalChoice(TrackSection section)
    {
        var name = OrdinalName(section);
        return new(section, name, name, false);
    }

    private static string OrdinalName(TrackSection section) => section.Number == 0 ? UiText.FullCircuit :
        string.Format(UiText.CornerNumberFormat, section.Number);
}
