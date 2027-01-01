using ACInputTrace.Viewer.Resources;
using ACInputTrace.Core.Model;
using ACInputTrace.Core.Playback;

namespace ACInputTrace.Viewer.Presentation;

public enum GhostChoiceMode { AutomaticPersonalBest, AutomaticSessionBest, Off, RecordedLap }

public sealed record GhostChoice(GhostChoiceMode Mode, string Label, GhostCandidate? Reference)
{
    public static GhostChoice PersonalBest { get; } = new(GhostChoiceMode.AutomaticPersonalBest, UiText.PersonalBestAuto, null);
    public static GhostChoice SessionBest { get; } = new(GhostChoiceMode.AutomaticSessionBest, UiText.SessionBestAuto, null);
    public static GhostChoice Off { get; } = new(GhostChoiceMode.Off, UiText.Off, null);

    public static GhostChoice From(GhostCandidate candidate) =>
        new(GhostChoiceMode.RecordedLap, Describe(candidate.Identity, candidate.LapNumber, candidate.Result, candidate.Source is null), candidate);

    public static string Describe(GhostReference reference, RecordingSession current) =>
        Describe(reference.Session.Identity, reference.Lap.Number, reference.Lap.Result, ReferenceEquals(reference.Session, current));

    private static string Describe(SessionIdentity identity, int number, LapResult result, bool local)
    {
        var lap = LapChoice.Describe(number, result);
        return local ? lap + UiText.ThisSessionSuffix :
            $"{lap} · {identity.RecordedAt?.ToString("yyyy-MM-dd HH:mm:ss") ?? identity.Id}";
    }
}
