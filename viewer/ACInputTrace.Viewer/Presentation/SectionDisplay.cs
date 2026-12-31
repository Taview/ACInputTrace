using ACInputTrace.Core.Analysis;
using ACInputTrace.Viewer.Resources;

namespace ACInputTrace.Viewer.Presentation;

/// <summary>Presentation identity of a simulator region; equal names alone do not identify a region.</summary>
public sealed record SectionGroupLabel(int RegionIndex, string Name);

public sealed record SectionChoice(TrackSection Section, string Name, string Description, string OrdinalLabel,
    string SelectorLabel, SectionGroupLabel? Group);

/// <summary>Displays actual section intervals, with independent ordinal numbering for internal curvature peaks.</summary>
public sealed class SectionDisplay
{
    private readonly Dictionary<TrackSection, SectionChoice> choices = new();
    public static SectionDisplay Empty { get; } = new([]);

    public SectionDisplay(IEnumerable<TrackSection> sections)
    {
        var ordered = sections.ToArray();
        var repeatedNames = ordered.Where(section => section.Name is not null)
            .GroupBy(section => section.Name!, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var section in ordered)
        {
            var ordinal = OrdinalName(section);
            var name = section.Name is { } caption && repeatedNames.Contains(caption)
                ? string.Format(UiText.NamedSectionFormat, caption, ordinal) : section.Name ?? ordinal;
            var group = section.Name is { } label ? new SectionGroupLabel(section.Number, label) : null;
            var description = section.Number == 0 ? UiText.FullCircuit :
                string.Format(UiText.SectionDescription, name == ordinal ? ordinal : string.Format(UiText.NamedSectionFormat, section.Name, ordinal),
                    section.Peaks.Count);
            choices.Add(section, new(section, name, description, ordinal, name, group));
        }
        Choices = Array.AsReadOnly(ordered.Select(section => choices[section]).ToArray());
    }

    public IReadOnlyList<SectionChoice> Choices { get; }
    public SectionChoice For(TrackSection section) => choices.TryGetValue(section, out var choice) ? choice :
        new(section, section.Name ?? OrdinalName(section), OrdinalName(section), OrdinalName(section),
            section.Name ?? OrdinalName(section), null);

    public IEnumerable<(TrackSection Section, string Name)> CircuitLabels(IEnumerable<TrackSection> sections)
    {
        foreach (var section in sections)
            if (section.Number != 0)
                yield return (section, For(section).Name);
    }

    private static string OrdinalName(TrackSection section) => section.Number == 0 ? UiText.FullCircuit :
        string.Format(UiText.SectionNumberFormat, section.Number);
}
