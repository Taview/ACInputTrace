using ACInputTrace.Viewer.Resources;
using ACInputTrace.Core.Model;
using ACInputTrace.Core.Playback;

namespace ACInputTrace.Viewer.Presentation;

public enum GhostChoiceMode { AutomaticPersonalBest, AutomaticSessionBest, Off, RecordedLap }

public sealed record GhostChoice(GhostChoiceMode Mode, string Label, GhostReference? Reference)
{
    public static GhostChoice PersonalBest { get; } = new(GhostChoiceMode.AutomaticPersonalBest, UiText.PersonalBestAuto, null);
    public static GhostChoice SessionBest { get; } = new(GhostChoiceMode.AutomaticSessionBest, UiText.SessionBestAuto, null);
    public static GhostChoice Off { get; } = new(GhostChoiceMode.Off, UiText.Off, null);

    public static GhostChoice From(GhostReference reference, RecordingSession current) =>
        new(GhostChoiceMode.RecordedLap, Describe(reference, current), reference);

    public static string Describe(GhostReference reference, RecordingSession current)
    {
        var lap = new LapChoice(reference.Lap).Label;
        return ReferenceEquals(reference.Session, current) ? lap + UiText.ThisSessionSuffix :
            $"{lap} · {reference.Session.Identity.RecordedAt?.ToString("yyyy-MM-dd HH:mm:ss") ?? reference.Session.Identity.Id}";
    }
}
