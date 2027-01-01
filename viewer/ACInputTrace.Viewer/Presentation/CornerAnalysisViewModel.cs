using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;
using ACInputTrace.Viewer.Resources;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ACInputTrace.Viewer.Presentation;

/// <summary>Projects selected-section measurements into the comparison table and findings.</summary>
public sealed class CornerAnalysisViewModel(SectionAnalyzer analyzer) : ObservableObject
{
    private readonly Dictionary<(TelemetryLap Lap, TrackSection Section), SectionMetrics?> externalMeasurements = new();
    private SessionAnalysis? analysis;
    private TelemetryLap? selectedLap;
    private TelemetryLap? ghostLap;
    private RecordingSession? ghostSession;
    private TrackSection section = TrackSection.FullCircuit;
    private bool includeInvalid = true;

    public IReadOnlyList<SectionRow> Rows { get; private set; } = [];
    public IReadOnlyList<FindingDisplay> Findings { get; private set; } = [];
    public IReadOnlyList<PeakRow> Peaks { get; private set; } = [];
    public bool HasPeaks => Peaks.Count > 0;
    public TelemetryLap? FastestLap => analysis?.Corners.FirstOrDefault(corner => corner.Section == section)?.FastestLap;

    public bool IncludeInvalid
    {
        get => includeInvalid;
        set
        {
            if (SetProperty(ref includeInvalid, value)) Refresh();
        }
    }

    public void Update(SessionAnalysis? report, TelemetryLap? selected, TelemetryLap? ghost, TrackSection selectedSection, RecordingSession? referenceSession = null)
    {
        if (!ReferenceEquals(report, analysis) || !ReferenceEquals(ghost, ghostLap)) externalMeasurements.Clear();
        analysis = report;
        selectedLap = selected;
        ghostLap = ghost;
        ghostSession = referenceSession;
        section = selectedSection;
        Refresh();
    }

    private SectionMetrics? Measure(TelemetryLap lap)
    {
        if (analysis?.Session.Laps.Contains(lap) == true)
            return analysis.MeasurementFor(lap, section);

        var key = (lap, section);
        if (!externalMeasurements.TryGetValue(key, out var metrics))
            externalMeasurements[key] = metrics = analyzer.Measure(lap, section, ghostSession);
        return metrics;
    }

    private void Refresh()
    {
        if (analysis is null || section.Number == 0)
        {
            Rows = [];
            Findings = [];
            Peaks = [];
        }
        else
        {
            var session = analysis.Session;
            var best = FastestLap;
            var bestMetrics = best is null ? null : Measure(best);
            Rows = session.Laps.Where(lap => includeInvalid || lap.Result.IsReferenceEligible)
                .Select(lap => (Lap: lap, Metrics: Measure(lap)))
                .OrderByDescending(entry => entry.Lap.Result.IsReferenceEligible)
                .ThenBy(entry => entry.Metrics?.DurationSeconds ?? double.MaxValue)
                .Select(entry => new SectionRow(entry.Lap, entry.Metrics, bestMetrics, session.Track.LengthMeters, section.EntryProgress)).ToArray();

            var findings = new List<FindingDisplay>();
            if (best is not null && bestMetrics is not null)
                findings.Add(new(UiText.FastestValidSection, $"L{best.Number} · {bestMetrics.DurationSeconds:F3} s"));
            var selected = selectedLap is null ? null : Measure(selectedLap);
            var ghost = ghostLap is null ? null : Measure(ghostLap);
            if (selected is not null && bestMetrics is not null)
                findings.Add(new(UiText.SelectedVersusBest, $"{selected.DurationSeconds - bestMetrics.DurationSeconds:+0.000;-0.000;0.000} s"));
            if (selected is not null && ghost is not null)
                findings.AddRange(analyzer.Compare(selected, ghost, session.Track.LengthMeters, section).Select(FindingDisplay.From));
            Findings = findings.AsReadOnly();
            Peaks = section.Peaks.Select(peak => new PeakRow(peak, session.Track.LengthMeters,
                selected?.Peaks.FirstOrDefault(passage => passage.Number == peak.Number),
                ghost?.Peaks.FirstOrDefault(passage => passage.Number == peak.Number))).ToArray();
        }
        OnPropertyChanged(nameof(Rows));
        OnPropertyChanged(nameof(Findings));
        OnPropertyChanged(nameof(Peaks));
        OnPropertyChanged(nameof(HasPeaks));
    }
}
