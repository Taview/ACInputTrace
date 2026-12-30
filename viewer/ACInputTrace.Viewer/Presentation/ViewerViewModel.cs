using System.Runtime.CompilerServices;
using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;
using ACInputTrace.Core.Playback;
using ACInputTrace.Viewer.Resources;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ACInputTrace.Viewer.Presentation;

public sealed class ViewerViewModel : ObservableObject
{
    private static readonly TimeSpan ReadoutInterval = TimeSpan.FromMilliseconds(80);
    private readonly MotionAnalyzer motion;
    private readonly SectionAnalyzer analyzer;
    private readonly GhostReferenceSelector ghostSelector;
    private IReadOnlyList<GhostReference> ghostCandidates = [];
    private IReadOnlyDictionary<RecordingSession, SessionAnalysis> sessionAnalyses = new Dictionary<RecordingSession, SessionAnalysis>();
    private readonly Dictionary<(TelemetryLap Lap, TrackSection Section), SectionMetrics?> externalSectionCache = new();
    private SessionAnalysis? sessionAnalysis;
    private bool rankBySelectedLap;
    private RecordingSession? session;
    private LapChoice? selectedLap;
    private GhostChoice? selectedGhost;
    private GhostReference? activeGhost;
    private TrackSection section = TrackSection.FullCircuit;
    private GhostSynchronization synchronization = GhostSynchronization.Distance;
    private bool changingSession;
    private bool isPlaying;
    private bool updatingTimeline;
    private bool includeInvalid = true;
    private double position;
    private double rate = 1;
    private TimeSpan readoutElapsed;

    private const int OverviewTabIndex = 0;
    private const int ReplayWorkspaceTabIndex = 1;
    private const int SynchronizedTracesTabIndex = 0;
    private const double PeakReviewZoom = 3;
    private int workspaceTabIndex;
    private int replayTabIndex;
    private double mapZoom = 1;
    private bool followCar;
    private bool showVectors = true;
    private bool showAllLines;
    private bool showSpline;

    public ViewerViewModel(SessionImportViewModel import, MotionAnalyzer motion,
        SectionAnalyzer analyzer, GhostReferenceSelector ghostSelector)
    {
        Import = import;
        this.motion = motion;
        this.analyzer = analyzer;
        this.ghostSelector = ghostSelector;
        TogglePlaybackCommand = new RelayCommand(TogglePlayback, () => CanPlay);
        RestartCommand = new RelayCommand(() => Seek(RangeStartSeconds), () => HasSession);
        PreviousSampleCommand = new RelayCommand(() => Step(-1), () => HasSession);
        NextSampleCommand = new RelayCommand(() => Step(1), () => HasSession);
        SeekProgressCommand = new RelayCommand<double>(SeekProgress);
        SeekPeakCommand = new RelayCommand(ReviewPeak, () => CanSeekPeak);
        UseFastestSectionCommand = new RelayCommand(UseFastestSection, () => CanUseFastest);
        ReviewCornerCommand = new RelayCommand<CornerReview>(review =>
        {
            if (review is not null) ReviewCorner(review);
        });
        Import.Loading += Pause;
        Import.Completed += ApplyImport;
    }

    public SessionImportViewModel Import { get; }
    public IRelayCommand TogglePlaybackCommand { get; }
    public IRelayCommand RestartCommand { get; }
    public IRelayCommand PreviousSampleCommand { get; }
    public IRelayCommand NextSampleCommand { get; }
    public IRelayCommand<double> SeekProgressCommand { get; }
    public IRelayCommand SeekPeakCommand { get; }
    public IRelayCommand UseFastestSectionCommand { get; }
    public IRelayCommand<CornerReview> ReviewCornerCommand { get; }

    public int WorkspaceTabIndex
    {
        get => workspaceTabIndex;
        set
        {
            if (!SetProperty(ref workspaceTabIndex, value)) return;
            Notify(nameof(IsReplaySelected));
            if (value == OverviewTabIndex) Pause();
        }
    }
    public bool IsReplaySelected => WorkspaceTabIndex == ReplayWorkspaceTabIndex;
    public int ReplayTabIndex { get => replayTabIndex; set => SetProperty(ref replayTabIndex, value); }
    public double MapZoom { get => mapZoom; set => SetProperty(ref mapZoom, value); }
    public bool FollowCar { get => followCar; set => SetProperty(ref followCar, value); }
    public bool ShowVectors { get => showVectors; set => SetProperty(ref showVectors, value); }
    public bool ShowAllLines { get => showAllLines; set => SetProperty(ref showAllLines, value); }
    public bool ShowSpline { get => showSpline; set => SetProperty(ref showSpline, value); }

    public IReadOnlyList<RecordingSession> Sessions { get; private set; } = [];
    public IReadOnlyList<LapChoice> LapChoices { get; private set; } = [];
    public IReadOnlyList<GhostChoice> GhostChoices { get; private set; } = [];
    public IReadOnlyList<TrackSection> Sections { get; private set; } = [];
    public IReadOnlyList<SectionRow> CornerRows { get; private set; } = [];
    public IReadOnlyList<FindingDisplay> Findings { get; private set; } = [];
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
            Notify();
            UpdateOverviewSelection();
        }
    }
    public GhostSynchronization[] SynchronizationModes { get; } = Enum.GetValues<GhostSynchronization>();
    public double[] Rates { get; } = [0.25, 0.5, 1, 2, 4];

    public ReplayTimeline? Timeline { get; private set; }
    public ReplayFrame? Frame { get; private set; }
    public FrameReadout Readout { get; private set; } = FrameReadout.Empty;
    public string GhostSummary { get; private set; } = "";
    public string SessionSummary => session is null ? "" : string.Format(UiText.SessionSummaryFormat,
        session.Laps.Count, session.Laps.Count(lap => lap.Result.IsReferenceEligible),
        session.BestLap is { } best ? string.Format(UiText.BestLapFormat, best.Number, best.Result.Time.ToString(@"mm\:ss\.fff")) : UiText.NoVerifiedBestLap,
        session.GeometryDescription);
    public bool HasSession => Timeline is not null;
    public bool CanPlay => Timeline is { } timeline && timeline.EndSeconds > timeline.StartSeconds;
    public bool CanSeekPeak => Timeline?.PeakSlip is not null;
    public bool CanUseFastest => FastestSectionLap() is not null;
    public string PeakText => Timeline?.PeakSlip is { } peak ? string.Format(UiText.PeakSlipValue, Math.Abs(peak.Degrees)) : UiText.PeakSlip;
    public string PlayText => isPlaying ? UiText.Pause : UiText.Play;
    public string RangeEnd => Timeline is { } timeline ? TimeSpan.FromSeconds(timeline.EndSeconds).ToString(@"mm\:ss\.fff") : UiText.NotAvailable;
    public double RangeStartSeconds => Timeline?.StartSeconds ?? 0;
    public double RangeEndSeconds => Timeline?.EndSeconds ?? 1;

    public RecordingSession? SelectedSession
    {
        get => session;
        set
        {
            if (value is null || ReferenceEquals(session, value)) return;
            changingSession = true;
            session = value;
            externalSectionCache.Clear();
            sessionAnalysis = sessionAnalyses.GetValueOrDefault(value);
            Overview = sessionAnalysis is { } report ? new(report) : null;
            LapChoices = value.Laps.Select(lap => new LapChoice(lap)).ToArray();
            ghostCandidates = ghostSelector.FindCandidates(value, Sessions);
            GhostChoices = ghostCandidates.Select(reference => GhostChoice.From(reference, value))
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
            Notify(nameof(SelectedSession), nameof(LapChoices), nameof(GhostChoices), nameof(Sections), nameof(SelectedLap),
                nameof(SelectedGhost), nameof(SelectedSection), nameof(SessionSummary), nameof(Overview));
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
            var progress = Frame?.Selected.Progress;
            selectedLap = value;
            Notify();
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
            Notify();
            RebuildTimeline(Frame?.Selected.Progress);
        }
    }

    public TrackSection SelectedSection
    {
        get => section;
        set
        {
            if (changingSession || value is null || value == section) return;
            section = value;
            Notify();
            RebuildTimeline(section.EntryProgress);
        }
    }

    public GhostSynchronization Synchronization
    {
        get => synchronization;
        set { if (synchronization != value) { synchronization = value; Notify(); RefreshFrame(true); } }
    }

    public double PlaybackRate
    {
        get => rate;
        set { if (rate != value) { rate = value; Notify(); } }
    }

    public bool IncludeInvalid
    {
        get => includeInvalid;
        set { if (includeInvalid != value) { includeInvalid = value; Notify(); UpdateSectionAnalysis(); } }
    }

    public double PositionSeconds
    {
        get => position;
        set
        {
            if (updatingTimeline || Timeline is null || Math.Abs(position - value) < 0.000001) return;
            Seek(value);
        }
    }

    private void ApplyImport(LoadedSessions? loaded)
    {
        if (loaded is { Result.Sessions.Count: > 0 })
        {
            sessionAnalyses = loaded.Analyses;
            Sessions = loaded.Result.Sessions;
            Notify(nameof(Sessions));
            SelectedSession = Sessions[0];
        }
        if (HasSession) WorkspaceTabIndex = OverviewTabIndex;
    }

    public void TogglePlayback()
    {
        if (!CanPlay) return;
        if (isPlaying) { Pause(); return; }
        if (position >= RangeEndSeconds) Seek(RangeStartSeconds);
        isPlaying = true;
        Notify(nameof(PlayText));
    }

    public void Pause()
    {
        if (!isPlaying) return;
        isPlaying = false;
        Notify(nameof(PlayText));
    }

    public void Tick(TimeSpan elapsed)
    {
        if (!isPlaying || Timeline is null) return;
        position = Math.Min(RangeEndSeconds, position + elapsed.TotalSeconds * rate);
        readoutElapsed += elapsed;
        var finished = position >= RangeEndSeconds;
        RefreshFrame(finished || readoutElapsed >= ReadoutInterval);
        if (finished) Pause();
    }

    public void Seek(double time)
    {
        if (Timeline is null) return;
        Pause();
        position = Math.Clamp(time, RangeStartSeconds, RangeEndSeconds);
        RefreshFrame(true);
    }

    public void SeekProgress(double progress)
    {
        if (Timeline?.TimeAtProgress(progress) is { } time) Seek(time);
    }

    private void ReviewPeak()
    {
        if (Timeline?.PeakSlip is not { } peak) return;
        Seek(peak.TimeSeconds);
        FollowCar = true;
        ShowVectors = true;
        MapZoom = Math.Max(MapZoom, PeakReviewZoom);
    }

    public void Step(int direction)
    {
        if (Timeline is not { } timeline) return;
        var lap = timeline.SelectedLap;
        var index = lap.FindTimeIndex(position);
        if (direction < 0 && lap.Samples[index].TimeSeconds < position) index++;
        Seek(lap.Samples[Math.Clamp(index + direction, 0, lap.Samples.Count - 1)].TimeSeconds);
    }

    public void UseFastestSection()
    {
        var fastest = FastestSectionLap();
        if (fastest is not null) SelectedGhost = FindManualGhost(fastest);
    }

    public void ReviewCorner(CornerReview review)
    {
        var lap = LapChoices.FirstOrDefault(choice => ReferenceEquals(choice.Lap, review.Lap));
        if (lap is null || !Sections.Contains(review.Section)) return;
        selectedLap = lap;
        selectedGhost = FindManualGhost(review.Reference);
        section = review.Section;
        Notify(nameof(SelectedLap), nameof(SelectedGhost), nameof(SelectedSection));
        UpdateOverviewSelection();
        RebuildTimeline(section.EntryProgress);
        WorkspaceTabIndex = ReplayWorkspaceTabIndex;
        ReplayTabIndex = SynchronizedTracesTabIndex;
    }

    private GhostChoice FindManualGhost(TelemetryLap? lap) => lap is null ? GhostChoice.Off :
        GhostChoices.FirstOrDefault(choice => ReferenceEquals(choice.Reference?.Lap, lap)) ?? GhostChoice.Off;

    private void ResolveGhost(RecordingSession current, TelemetryLap lap)
    {
        var mode = selectedGhost?.Mode;
        if (mode is GhostChoiceMode.AutomaticPersonalBest or GhostChoiceMode.AutomaticSessionBest)
        {
            var sessionOnly = mode == GhostChoiceMode.AutomaticSessionBest;
            var best = FindBest();
            var reviewingBest = ReferenceEquals(best?.Lap, lap);
            activeGhost = reviewingBest ? FindBest(lap) : best;
            var source = sessionOnly ? UiText.Session : UiText.PersonalBestAbbreviation;
            var label = reviewingBest ? string.Format(UiText.NextFastestGhost, source) : sessionOnly ? UiText.SessionBest : UiText.PersonalBest;
            GhostSummary = activeGhost is { } reference
                ? string.Format(UiText.GhostSummaryFormat, label, GhostChoice.Describe(reference, current))
                : string.Format(UiText.NoOtherValidGhost, source);

            GhostReference? FindBest(TelemetryLap? excluded = null) => sessionOnly
                ? ghostSelector.SessionBest(ghostCandidates, current, excluded)
                : ghostSelector.PersonalBest(ghostCandidates, excluded);
        }
        else
        {
            activeGhost = selectedGhost?.Reference;
            GhostSummary = activeGhost is { } reference
                ? string.Format(UiText.ManualGhostSummary, GhostChoice.Describe(reference, current)) : UiText.GhostOff;
        }
        Notify(nameof(GhostSummary));
    }

    private void UpdateOverviewSelection()
    {
        if (!CanRankSelectedLap && rankBySelectedLap)
        {
            rankBySelectedLap = false;
            Notify(nameof(RankBySelectedLap));
        }
        CornerPriorities = Overview?.Priorities(selectedLap?.Lap, RankBySelectedLap) ?? [];
        Notify(nameof(OverviewSelection), nameof(CornerPriorities), nameof(PriorityStatus), nameof(CanRankSelectedLap));
    }

    private void RebuildTimeline(double? progress)
    {
        if (session is null || selectedLap?.Lap is not { } lap) return;
        Pause();
        updatingTimeline = true;
        try
        {
            ResolveGhost(session, lap);
            Timeline = new(session, lap, activeGhost?.Lap, section, motion);
            position = progress is { } distance ? Timeline.TimeAtProgress(distance) ?? Timeline.StartSeconds : Timeline.StartSeconds;
            Notify(nameof(Timeline), nameof(HasSession), nameof(CanPlay), nameof(CanSeekPeak), nameof(PeakText),
                nameof(RangeStartSeconds), nameof(RangeEndSeconds), nameof(RangeEnd));
            TogglePlaybackCommand.NotifyCanExecuteChanged();
            RestartCommand.NotifyCanExecuteChanged();
            PreviousSampleCommand.NotifyCanExecuteChanged();
            NextSampleCommand.NotifyCanExecuteChanged();
            SeekPeakCommand.NotifyCanExecuteChanged();
            RefreshFrame(true);
        }
        finally { updatingTimeline = false; }
        UpdateSectionAnalysis();
    }

    private void RefreshFrame(bool refreshReadout)
    {
        if (Timeline is not { } timeline) return;
        var frame = timeline.FrameAt(position, synchronization);
        Frame = frame;
        Notify(nameof(Frame), nameof(PositionSeconds));
        if (!refreshReadout) return;
        readoutElapsed = TimeSpan.Zero;
        Readout = FrameReadout.From(frame, timeline.Session.Track.LengthMeters, position);
        Notify(nameof(Readout));
    }

    private SectionMetrics? Metrics(TelemetryLap lap)
    {
        if (session?.Laps.Contains(lap) == true)
            return sessionAnalysis?.MeasurementFor(lap, section);
        var key = (lap, section);
        if (!externalSectionCache.TryGetValue(key, out var metrics))
            externalSectionCache[key] = metrics = analyzer.Measure(lap, section);
        return metrics;
    }

    private TelemetryLap? FastestSectionLap() =>
        sessionAnalysis?.Corners.FirstOrDefault(corner => corner.Section == section)?.FastestLap;

    private void UpdateSectionAnalysis()
    {
        if (session is null || section.Number == 0)
        {
            CornerRows = [];
            Findings = [];
        }
        else
        {
            var best = FastestSectionLap();
            var bestMetrics = best is null ? null : Metrics(best);
            CornerRows = session.Laps.Where(lap => includeInvalid || lap.Result.IsReferenceEligible)
                .OrderByDescending(lap => lap.Result.IsReferenceEligible)
                .ThenBy(lap => Metrics(lap)?.DurationSeconds ?? double.MaxValue)
                .Select(lap => SectionRow.From(lap, Metrics(lap), bestMetrics, session.Track.LengthMeters)).ToArray();
            var findings = new List<FindingDisplay>();
            if (best is not null && bestMetrics is not null)
                findings.Add(new(UiText.FastestValidSection, $"L{best.Number} · {bestMetrics.DurationSeconds:F3} s"));
            var selected = selectedLap?.Lap is { } lap ? Metrics(lap) : null;
            var ghost = activeGhost?.Lap is { } ghostLap ? Metrics(ghostLap) : null;
            if (selected is not null && bestMetrics is not null)
                findings.Add(new(UiText.SelectedVersusBest, $"{selected.DurationSeconds - bestMetrics.DurationSeconds:+0.000;-0.000;0.000} s"));
            if (selected is not null && ghost is not null)
                findings.AddRange(analyzer.Compare(selected, ghost, session.Track.LengthMeters).Select(FindingDisplay.From));
            Findings = findings.AsReadOnly();
        }
        Notify(nameof(CornerRows), nameof(Findings), nameof(CanUseFastest));
        UseFastestSectionCommand.NotifyCanExecuteChanged();
    }

    private void Notify([CallerMemberName] string property = "") => OnPropertyChanged(property);
    private void Notify(string first, string second, params string[] remaining)
    {
        Notify(first);
        Notify(second);
        foreach (var name in remaining) Notify(name);
    }
}
