namespace ACInputTrace.Core.Analysis;

/// <summary>Ordinal curvature candidate, not an official corner number or verified apex.</summary>
public sealed record TrackSection(int Number, double EntryProgress, double ExitProgress, double? CurvaturePeakProgress, double SignedAngleDegrees)
{
    public static TrackSection FullCircuit { get; } = new(0, 0, 1, null, 0);
    public string Name => Number == 0 ? "Full circuit" : $"T{Number}";
    public bool Contains(double progress) => progress >= EntryProgress && progress <= ExitProgress;
}
