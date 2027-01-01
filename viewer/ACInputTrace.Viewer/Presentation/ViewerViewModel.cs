using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;
using ACInputTrace.Core.Import;
using ACInputTrace.Core.Playback;
using ACInputTrace.Viewer.Resources;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace ACInputTrace.Viewer.Presentation;

public sealed class ViewerViewModel : ObservableObject
{
    private readonly GhostReferenceSelector ghostSelector;
    private readonly ILogger<ViewerViewModel> logger;
    private readonly CancellationToken cancellationToken;
    private IReadOnlyList<GhostCandidate> ghostCandidates = [];
    private SessionCatalogEntry? selectedSession;
    private RecordingSession? referenceSession;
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
        CornerAnalysisViewModel cornerAnalysis, GhostReferenceSelector ghostSelector, ILogger<ViewerViewModel> logger,
        CancellationToken cancellationToken = default)
    {
        Import = import;
        Replay = replay;
        CornerAnalysis = cornerAnalysis;
        this.ghostSelector = ghostSelector;
        this.logger = logger;
        this.cancellationToken = cancellationToken;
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
    public IReadOnlyList<SessionCatalogEntry> Sessions { get; private set; } = [];
    public IReadOnlyList<LapChoice> LapChoices { get; private set; } = [];
    public IReadOnlyList<GhostChoice> GhostChoices { get; private set; } = [];
    public IReadOnlyList<TrackSection> Sections { get; private set; } = [];
    public IReadOnlyList<SectionChoice> SectionChoices { get; private set; } = [];
    public SectionChoice SelectedSectionLabel => new(section);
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
        + string.Format(UiText.SectionPeakSummaryFormat, session.Sections.Count(section => section.Number != 0),
            session.Sections.Sum(section => section.Peaks.Count));
    public SessionCatalogEntry? SelectedSession
    {
        get => selectedSession;
        set
        {
            if (changingSession || Import.IsBusy || value is null || ReferenceEquals(selectedSession, value)) return;
            _ = SelectSessionAsync(value);
        }
    }

    private async Task<bool> SelectSessionAsync(SessionCatalogEntry entry)
    {
        var loaded = await Import.LoadSessionAsync(entry, cancellationToken);
        if (loaded is null)
        {
            OnPropertyChanged(nameof(SelectedSession));
            return false;
        }

        changingSession = true;
        var value = loaded.Session;
        // The catalog contains no telemetry. Only the selected and reference sessions own lap samples.
        selectedSession = entry;
        session = value;
        referenceSession = null;
        activeGhost = null;
        sessionAnalysis = loaded.Analysis;
        SectionChoices = value.Sections.Select(section => new SectionChoice(section)).ToArray();
        Overview = new(loaded.Analysis);
        LapChoices = value.Laps.OrderBy(lap => lap.Number).Select(lap => new LapChoice(lap)).ToArray();
        ghostCandidates = ghostSelector.FindCandidates(value, Sessions);
        GhostChoices = ghostCandidates
            .OrderByDescending(reference => reference.Source is null)
            .ThenByDescending(reference => reference.Identity.RecordedAt)
            .ThenBy(reference => reference.Identity.Id, StringComparer.Ordinal)
            .ThenBy(reference => reference.LapNumber)
            .Select(GhostChoice.From)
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
        OnPropertyChanged(nameof(SectionChoices));
        OnPropertyChanged(nameof(SelectedLap));
        OnPropertyChanged(nameof(SelectedGhost));
        OnPropertyChanged(nameof(SelectedSection));
        OnPropertyChanged(nameof(SelectedSectionLabel));
        OnPropertyChanged(nameof(SessionSummary));
        OnPropertyChanged(nameof(Overview));
        UpdateOverviewSelection();
        changingSession = false;
        await ResolveGhostAsync(null);
        return true;
    }

    public LapChoice? SelectedLap
    {
        get => selectedLap;
        set
        {
            if (changingSession || Import.IsBusy || value is null || value == selectedLap) return;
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
            if (changingSession || Import.IsBusy || value is null || value == selectedGhost) return;
            selectedGhost = value;
            OnPropertyChanged();
            _ = ResolveGhostAsync(Replay.Frame?.Selected.Progress);
        }
    }

    public TrackSection SelectedSection
    {
        get => section;
        set
        {
            if (changingSession || Import.IsBusy || value is null || value == section) return;
            section = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedSectionLabel));
            RebuildTimeline(section.EntryProgress);
        }
    }

    private async Task ApplyImport(SessionCatalog catalog)
    {
        if (catalog.Sessions.Count == 0) return;
        var previous = Sessions;
        Sessions = catalog.Sessions;
        changingSession = true;
        OnPropertyChanged(nameof(Sessions));
        changingSession = false;
        foreach (var entry in Sessions)
        {
            if (cancellationToken.IsCancellationRequested) break;
            if (await SelectSessionAsync(entry))
            {
                WorkspaceTabIndex = OverviewTabIndex;
                return;
            }
        }
        // Keep the previous working selection when the new folder has no loadable sessions.
        Sessions = previous;
        changingSession = true;
        OnPropertyChanged(nameof(Sessions));
        OnPropertyChanged(nameof(SelectedSession));
        changingSession = false;
    }

    public void UseFastestSection()
    {
        var fastest = CornerAnalysis.FastestLap;
        if (fastest is not null) SelectedGhost = FindManualGhost(fastest);
    }

    public void ReviewCorner(CornerReview review)
    {
        var lap = LapChoices.FirstOrDefault(choice => ReferenceEquals(choice.Lap, review.Lap));
        if (session is null || Import.IsBusy || lap is null || !Sections.Contains(review.Section)) return;
        selectedLap = lap;
        selectedGhost = FindManualGhost(review.Reference);
        section = review.Section;
        OnPropertyChanged(nameof(SelectedLap));
        OnPropertyChanged(nameof(SelectedGhost));
        OnPropertyChanged(nameof(SelectedSection));
        OnPropertyChanged(nameof(SelectedSectionLabel));
        UpdateOverviewSelection();
        SetGhostReference(review.Reference is { } reference ? new(session, reference) : null);
        Import.ClearGhostIssues();
        RebuildTimeline(section.EntryProgress);
        WorkspaceTabIndex = ReplayWorkspaceTabIndex;
        ReplayTabIndex = SynchronizedTracesTabIndex;
    }

    private GhostChoice FindManualGhost(TelemetryLap? lap) => lap is null ? GhostChoice.Off :
        GhostChoices.FirstOrDefault(choice => choice.Reference is { Source: null } candidate &&
            candidate.LapNumber == lap.Number) ?? GhostChoice.Off;

    private async Task ResolveGhostAsync(double? progress)
    {
        if (session is not { } current) return;
        var choice = selectedGhost;
        var mode = choice?.Mode;
        GhostReference? resolved = null;
        GhostCandidate[] candidates = mode switch
        {
            GhostChoiceMode.AutomaticPersonalBest => ghostCandidates.Where(candidate => candidate.Result.IsReferenceEligible).ToArray(),
            GhostChoiceMode.AutomaticSessionBest => ghostCandidates.Where(candidate => candidate.Source is null && candidate.Result.IsReferenceEligible).ToArray(),
            GhostChoiceMode.RecordedLap when choice!.Reference is { } reference => [reference],
            _ => Array.Empty<GhostCandidate>()
        };

        if (candidates.FirstOrDefault() is { } candidate)
        {
            if (candidate.Source is null)
            {
                Import.ClearGhostIssues();
                if (current.Laps.FirstOrDefault(lap => lap.Number == candidate.LapNumber) is { } local)
                    resolved = new(current, local);
            }
            else
            {
                // Hold at most one external session; reference changes replace it, not append to a cache.
                var cached = referenceSession?.Identity.Id == candidate.Identity.Id ? referenceSession : null;
                if (cached is null)
                {
                    referenceSession = null;
                    activeGhost = null;
                    GhostSummary = UiText.ReadingGhost;
                    OnPropertyChanged(nameof(GhostSummary));
                    RebuildTimeline(progress);
                }
                resolved = await Import.LoadGhostAsync(() => mode == GhostChoiceMode.RecordedLap
                    ? ghostSelector.LoadReferenceAsync(current, candidate, cached, cancellationToken)
                    : ghostSelector.LoadBestAsync(current, candidates, cached, cancellationToken));
                referenceSession = resolved is { } external && !ReferenceEquals(external.Session, current)
                    ? external.Session : null;
            }
        }
        else Import.ClearGhostIssues();

        if (cancellationToken.IsCancellationRequested) return;
        SetGhostReference(resolved);
        RebuildTimeline(progress);
    }

    private void SetGhostReference(GhostReference? reference)
    {
        activeGhost = reference;
        if (session is not { } current) return;
        var mode = selectedGhost?.Mode;
        if (reference is not null)
            logger.LogInformation("Reference {Mode}: session {ReferenceSessionId}, lap {LapNumber}, time {LapTimeMs:F0} ms; external: {IsExternal}",
                mode, reference.Session.Identity.Id, reference.Lap.Number, reference.Lap.Result.Time.TotalMilliseconds,
                !ReferenceEquals(reference.Session, current));
        else
            logger.LogInformation("Reference {Mode}: no reference selected", mode);
        if (mode is GhostChoiceMode.AutomaticPersonalBest or GhostChoiceMode.AutomaticSessionBest)
        {
            var label = mode == GhostChoiceMode.AutomaticSessionBest ? UiText.SessionBest : UiText.PersonalBest;
            GhostSummary = reference is not null
                ? string.Format(UiText.GhostSummaryFormat, label, GhostChoice.Describe(reference, current))
                : string.Format(UiText.NoValidGhost, label);
        }
        else
        {
            GhostSummary = reference is not null
                ? string.Format(UiText.ManualGhostSummary, GhostChoice.Describe(reference, current))
                : mode == GhostChoiceMode.RecordedLap ? UiText.GhostUnavailable : UiText.GhostOff;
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
        Replay.Load(session, lap, activeGhost?.Lap, section, progress, activeGhost?.Session);
        UpdateSectionAnalysis();
    }

    private void UpdateSectionAnalysis()
    {
        CornerAnalysis.Update(sessionAnalysis, selectedLap?.Lap, activeGhost?.Lap, section, activeGhost?.Session);
        UseFastestSectionCommand.NotifyCanExecuteChanged();
    }

}
