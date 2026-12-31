using ACInputTrace.Core.Analysis;
using ACInputTrace.Viewer.Resources;

namespace ACInputTrace.Viewer.Presentation;

/// <summary>A selectable section, including the localized full-circuit choice.</summary>
public sealed record SectionChoice(TrackSection Section)
{
    public string Name => Section.Number == 0 ? UiText.FullCircuit : Section.Name;
    public string Description => Describe(Section);

    public static string Describe(TrackSection section) => section.Number == 0 ? UiText.FullCircuit :
        string.Format(UiText.SectionDescription, section.Name, section.Peaks.Count);
}
