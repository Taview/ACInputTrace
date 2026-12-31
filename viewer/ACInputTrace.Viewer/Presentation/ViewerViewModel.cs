using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;
using ACInputTrace.Core.Playback;
using ACInputTrace.Viewer.Resources;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ACInputTrace.Viewer.Presentation;

public sealed class ViewerViewModel : ObservableObject
{
    private readonly GhostReferenceSelector ghostSelector;
    private IReadOnlyList<GhostReference> ghostCandidates = [];
    private IReadOnlyDictionary<RecordingSession, SessionAnalysis> sessionAnalyses = new Dictionary<RecordingSession, SessionAnalysis>();
    private SessionAnalysis? sessionAnalysis;
    private bool rankBySelectedLap;
    private RecordingSession? session;
    private LapChoice? selectedLap;
    private GhostChoice? selectedGhost;
    private GhostReference? activeGhost;
    private TrackSection section = TrackSection.FullCircuit;
    private bool changingSession;

    private const int OverviewTabIndex = 0;
    private const int ReplayWorkspaceTabIndex = 1;
    private const int SynchronizedTracesTabIndex = 0;
    private int workspaceTabIndex;
    private int replayTabIndex;

    public ViewerViewModel(SessionImportViewModel import, ReplayViewModel replay,
        CornerAnalysisViewModel cornerAnalysis, GhostReferenceSelector ghostSelector)
    {
        Import = import;
        Replay = replay;
        CornerAnalysis = cornerAnalysis;
        this.ghostSelector = ghostSelector;
        UseFastestSectionCommand = new RelayCommand(UseFastestSection, () => CornerAnalysis.FastestLap is not null);
        ReviewCornerCommand = new RelayCommand<CornerReview>(review =>
        {
            if (review is not null) ReviewCorner(review);
        });
        Import.Loading += Replay.Pause;
        Import.Completed += ApplyImport;
    }

    public SessionImportViewModel Import { get; }
    public ReplayViewModel Replay { get; }
    public CornerAnalysisViewModel CornerAnalysis { get; }
    public IRelayCommand UseFastestSectionCommand { get; }
    public IRelayCommand<CornerReview> ReviewCornerCommand { get; }

    public int WorkspaceTabIndex
    {
        get => workspaceTabIndex;
        set
        {
            if (!SetProperty(ref workspaceTabIndex, value)) return;
            OnPropertyChanged(nameof(IsReplaySelected));
            if (value == OverviewTabIndex) Replay.Pause();
        }
    }
    public bool IsReplaySelected => WorkspaceTabIndex == ReplayWorkspaceTabIndex;
    public int ReplayTabIndex { get => replayTabIndex; set => SetProperty(ref replayTabIndex, value); }
    public IReadOnlyList<RecordingSession> Sessions { get; private set; } = [];
    public IReadOnlyList<LapChoice> LapChoices { get; private set; } = [];
    public IReadOnlyList<GhostChoice> GhostChoices { get; private set; } = [];
    public IReadOnlyList<TrackSection> Sections { get; private set; } = [];
    public SectionDisplay SectionLabels { get; private set; } = SectionDisplay.Empty;
    public IReadOnlyList<SectionChoice> SectionChoices => SectionLabels.Choices;
    public SectionChoice SelectedSectionLabel => SectionLabels.For(section);
    public SessionOverviewDisplay? Overview { get; private set; }
    public IReadOnlyList<CornerPriority> CornerPriorities { get; private set; } = [];
    public string HeatmapLegend => CornerHeatmapScale.Legend;
    public string OverviewSelection => Overview?.DescribeSelection(selectedLap?.Lap) ?? UiText.OverviewPrompt;
    public string PriorityStatus => CornerPriorities.Count == 0 ? UiText.NotEnoughMeasurements : "";
    public bool CanRankSelectedLap => selectedLap?.Lap?.Result.IsReferenceEligible == true;
    public bool RankBySelectedLap
    {
        get => rankBySelectedLap;
        set
        {
            if (rankBySelectedLap == value) return;
            rankBySelectedLap = value;
            OnPropertyChanged();
            UpdateOverviewSelection();
        }
    }
    public string GhostSummary { get; private set; } = "";
    public string SessionSummary => session is null ? "" : string.Format(UiText.SessionSummaryFormat,
        session.Laps.Count, session.Laps.Count(lap => lap.Result.IsReferenceEligible),
        session.BestLap is { } best ? string.Format(UiText.BestLapFormat, best.Number, best.Result.Time.ToString(@"mm\:ss\.fff")) : UiText.NoVerifiedBestLap,
        session.GeometrySource == TrackGeometrySource.SessionMatched ? UiText.SessionMatchedGeometry : UiText.LegacyManualGeometry)
        + (session.SimulatorSections is not null
            ? string.Format(UiText.SectionPeakSummaryFormat, session.Sections.Count(section => section.Name is not null),
                session.Sections.Count(section => section.Number != 0 && section.Name is null), session.Sections.Sum(section => section.Peaks.Count))
            : string.Format(UiText.FallbackSectionSummary, session.Sections.Count(section => section.Number != 0)));
    public RecordingSession? SelectedSession
    {
        get => session;
        set
        {
            if (value is null || ReferenceEquals(session, value)) return;
            changingSession = true;
            session = value;
            sessionAnalysis = sessionAnalyses.GetValueOrDefault(value);
            SectionLabels = new(value.Sections);
            Overview = sessionAnalysis is { } report ? new(report, SectionLabels) : null;
            LapChoices = value.Laps.OrderBy(lap => lap.Number).Select(lap => new LapChoice(lap)).ToArray();
            ghostCandidates = ghostSelector.FindCandidates(value, Sessions);
            GhostChoices = ghostCandidates
                .OrderByDescending(reference => ReferenceEquals(reference.Session, value))
                .ThenByDescending(reference => reference.Session.Identity.RecordedAt)
                .ThenBy(reference => reference.Session.Identity.Id, StringComparer.Ordinal)
                .ThenBy(reference => reference.Lap.Number)
                .Select(reference => GhostChoice.From(reference, value))
                .Prepend(GhostChoice.Off).Prepend(GhostChoice.SessionBest).Prepend(GhostChoice.PersonalBest).ToArray();
            Sections = value.Sections;
            var initialLap = value.BestLap ?? value.Laps[0];
            selectedLap = LapChoices.First(choice => ReferenceEquals(choice.Lap, initialLap));
            selectedGhost = selectedGhost?.Mode switch
            {
                GhostChoiceMode.AutomaticSessionBest => GhostChoice.SessionBest,
                GhostChoiceMode.Off => GhostChoice.Off,
                _ => GhostChoice.PersonalBest
            };
            section = TrackSection.FullCircuit;
            OnPropertyChanged(nameof(SelectedSession));
            OnPropertyChanged(nameof(LapChoices));
            OnPropertyChanged(nameof(GhostChoices));
            OnPropertyChanged(nameof(Sections));
            OnPropertyChanged(nameof(SectionLabels));
            OnPropertyChanged(nameof(SectionChoices));
            OnPropertyChanged(nameof(SelectedLap));
            OnPropertyChanged(nameof(SelectedGhost));
            OnPropertyChanged(nameof(SelectedSection));
            OnPropertyChanged(nameof(SelectedSectionLabel));
            OnPropertyChanged(nameof(SessionSummary));
            OnPropertyChanged(nameof(Overview));
            changingSession = false;
            UpdateOverviewSelection();
            RebuildTimeline(null);
        }
    }

    public LapChoice? SelectedLap
    {
        get => selectedLap;
        set
        {
            if (changingSession || value is null || value == selectedLap) return;
            var progress = Replay.Frame?.Selected.Progress;
            selectedLap = value;
            OnPropertyChanged();
            UpdateOverviewSelection();
            RebuildTimeline(progress);
        }
    }

    public GhostChoice? SelectedGhost
    {
        get => selectedGhost;
        set
        {
            if (changingSession || value is null || value == selectedGhost) return;
            selectedGhost = value;
            OnPropertyChanged();
            RebuildTimeline(Replay.Frame?.Selected.Progress);
        }
    }

    public TrackSection SelectedSection
    {
        get => section;
        set
        {
            if (changingSession || value is null || value == section) return;
            section = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedSectionLabel));
            RebuildTimeline(section.EntryProgress);
        }
    }

    private void ApplyImport(LoadedSessions? loaded)
    {
        if (loaded is { Result.Sessions.Count: > 0 })
        {
            sessionAnalyses = loaded.Analyses;
            Sessions = loaded.Result.Sessions;
            OnPropertyChanged(nameof(Sessions));
            SelectedSession = Sessions[0];
        }
        if (Replay.HasSession) WorkspaceTabIndex = OverviewTabIndex;
    }

    public void UseFastestSection()
    {
        var fastest = CornerAnalysis.FastestLap;
        if (fastest is not null) SelectedGhost = FindManualGhost(fastest);
    }

    public void ReviewCorner(CornerReview review)
    {
        var lap = LapChoices.FirstOrDefault(choice => ReferenceEquals(choice.Lap, review.Lap));
        if (lap is null || !Sections.Contains(review.Section)) return;
        selectedLap = lap;
        selectedGhost = FindManualGhost(review.Reference);
        section = review.Section;
        OnPropertyChanged(nameof(SelectedLap));
        OnPropertyChanged(nameof(SelectedGhost));
        OnPropertyChanged(nameof(SelectedSection));
        OnPropertyChanged(nameof(SelectedSectionLabel));
        UpdateOverviewSelection();
        RebuildTimeline(section.EntryProgress);
        WorkspaceTabIndex = ReplayWorkspaceTabIndex;
        ReplayTabIndex = SynchronizedTracesTabIndex;
    }

    private GhostChoice FindManualGhost(TelemetryLap? lap) => lap is null ? GhostChoice.Off :
        GhostChoices.FirstOrDefault(choice => ReferenceEquals(choice.Reference?.Lap, lap)) ?? GhostChoice.Off;

    private void ResolveGhost(RecordingSession current)
    {
        var mode = selectedGhost?.Mode;
        if (mode is GhostChoiceMode.AutomaticPersonalBest or GhostChoiceMode.AutomaticSessionBest)
        {
            var sessionOnly = mode == GhostChoiceMode.AutomaticSessionBest;
            activeGhost = sessionOnly
                ? ghostSelector.SessionBest(ghostCandidates, current)
                : ghostSelector.PersonalBest(ghostCandidates);
            var label = sessionOnly ? UiText.SessionBest : UiText.PersonalBest;
            GhostSummary = activeGhost is { } reference
                ? string.Format(UiText.GhostSummaryFormat, label, GhostChoice.Describe(reference, current))
                : string.Format(UiText.NoValidGhost, label);
        }
        else
        {
            activeGhost = selectedGhost?.Reference;
            GhostSummary = activeGhost is { } reference
                ? string.Format(UiText.ManualGhostSummary, GhostChoice.Describe(reference, current)) : UiText.GhostOff;
        }
        OnPropertyChanged(nameof(GhostSummary));
    }

    private void UpdateOverviewSelection()
    {
        if (!CanRankSelectedLap && rankBySelectedLap)
        {
            rankBySelectedLap = false;
            OnPropertyChanged(nameof(RankBySelectedLap));
        }
        CornerPriorities = Overview?.Priorities(selectedLap?.Lap, RankBySelectedLap) ?? [];
        OnPropertyChanged(nameof(OverviewSelection));
        OnPropertyChanged(nameof(CornerPriorities));
        OnPropertyChanged(nameof(PriorityStatus));
        OnPropertyChanged(nameof(CanRankSelectedLap));
    }

    private void RebuildTimeline(double? progress)
    {
        if (session is null || selectedLap?.Lap is not { } lap) return;
        ResolveGhost(session);
        Replay.Load(session, lap, activeGhost?.Lap, section, progress, activeGhost?.Session);
        UpdateSectionAnalysis();
    }

    private void UpdateSectionAnalysis()
    {
        CornerAnalysis.Update(sessionAnalysis, selectedLap?.Lap, activeGhost?.Lap, section, activeGhost?.Session);
        UseFastestSectionCommand.NotifyCanExecuteChanged();
    }

}
