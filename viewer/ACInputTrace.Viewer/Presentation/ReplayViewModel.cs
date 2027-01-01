using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Configuration;
using ACInputTrace.Core.Model;
using ACInputTrace.Core.Playback;
using ACInputTrace.Viewer.Resources;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace ACInputTrace.Viewer.Presentation;

/// <summary>Owns the active replay timeline, playback controls and map presentation state.</summary>
public sealed class ReplayViewModel : ObservableObject
{
    private static readonly TimeSpan ReadoutInterval = TimeSpan.FromMilliseconds(80);
    private const double PeakReviewZoom = 3;
    private const double SeekToleranceSeconds = 0.000001;
    private readonly MotionAnalyzer motion;
    private readonly ViewerSettingsStore settingsStore;
    private readonly ILogger<ReplayViewModel> logger;
    private GhostSynchronization synchronization = GhostSynchronization.Distance;
    private bool isPlaying;
    private bool updatingTimeline;
    private double positionSeconds;
    private double playbackRate = 1;
    private TimeSpan readoutElapsed;
    private double mapZoom = 1;
    public const double MinimumMapRotation = -180;
    public const double MaximumMapRotation = 180;
    private const double QuarterTurnDegrees = 90;
    private double mapRotationDegrees;
    private string? mapTrackId;
    private string? mapLayout;
    private string mapOrientationStatus = "";
    private bool followCar;
    private bool showVectors = true;
    private bool showAllLines;
    private bool showSpline;

    public ReplayViewModel(MotionAnalyzer motion, ViewerSettingsStore settingsStore, ILogger<ReplayViewModel> logger)
    {
        this.motion = motion;
        this.settingsStore = settingsStore;
        this.logger = logger;
        SaveMapOrientationCommand = new RelayCommand(SaveMapOrientation, () => !string.IsNullOrWhiteSpace(mapTrackId));
        RotateMapCounterclockwiseCommand = new RelayCommand(() => RotateMap(-QuarterTurnDegrees));
        RotateMapClockwiseCommand = new RelayCommand(() => RotateMap(QuarterTurnDegrees));
        ResetMapOrientationCommand = new RelayCommand(() => MapRotationDegrees = 0);
        TogglePlaybackCommand = new RelayCommand(TogglePlayback, () => CanPlay);
        RestartCommand = new RelayCommand(() => Seek(RangeStartSeconds), () => HasSession);
        PreviousSampleCommand = new RelayCommand(() => Step(-1), () => HasSession);
        NextSampleCommand = new RelayCommand(() => Step(1), () => HasSession);
        SeekProgressCommand = new RelayCommand<double>(SeekProgress);
        SeekPeakCommand = new RelayCommand(ReviewPeak, () => CanSeekPeak);
    }

    public IRelayCommand SaveMapOrientationCommand { get; }
    public IRelayCommand RotateMapCounterclockwiseCommand { get; }
    public IRelayCommand RotateMapClockwiseCommand { get; }
    public IRelayCommand ResetMapOrientationCommand { get; }
    public IRelayCommand TogglePlaybackCommand { get; }
    public IRelayCommand RestartCommand { get; }
    public IRelayCommand PreviousSampleCommand { get; }
    public IRelayCommand NextSampleCommand { get; }
    public IRelayCommand<double> SeekProgressCommand { get; }
    public IRelayCommand SeekPeakCommand { get; }

    public double MapZoom { get => mapZoom; set => SetProperty(ref mapZoom, value); }
    public double MapRotationDegrees
    {
        get => mapRotationDegrees;
        set
        {
            var degrees = double.IsFinite(value) ? Math.Clamp(value, MinimumMapRotation, MaximumMapRotation) : 0;
            if (SetProperty(ref mapRotationDegrees, degrees)) MapOrientationStatus = "";
        }
    }
    public string MapOrientationStatus { get => mapOrientationStatus; private set => SetProperty(ref mapOrientationStatus, value); }
    public bool FollowCar { get => followCar; set => SetProperty(ref followCar, value); }
    public bool ShowVectors { get => showVectors; set => SetProperty(ref showVectors, value); }
    public bool ShowAllLines { get => showAllLines; set => SetProperty(ref showAllLines, value); }
    public bool ShowSpline { get => showSpline; set => SetProperty(ref showSpline, value); }

    public GhostSynchronization[] SynchronizationModes { get; } = Enum.GetValues<GhostSynchronization>();
    public double[] Rates { get; } = [0.25, 0.5, 1, 2, 4];

    public ReplayTimeline? Timeline { get; private set; }
    public ReplayFrame? Frame { get; private set; }
    public FrameReadout Readout { get; private set; } = FrameReadout.Empty;
    public string TotalDeltaLabel => Timeline?.Section.Number is > 0 ? UiText.SectionTotalVsGhost : UiText.LapTotalVsGhost;
    public bool HasSelectedSection => Timeline?.Section.Number is > 0;
    public DeltaReadout TotalDelta => DeltaReadout.From(Timeline?.TotalDeltaSeconds);
    public bool HasSession => Timeline is not null;
    public bool CanPlay => Timeline is { } timeline && timeline.EndSeconds > timeline.StartSeconds;
    public bool CanSeekPeak => Timeline?.PeakSlip is not null;
    public string PeakText => Timeline?.PeakSlip is { } peak ? string.Format(UiText.PeakSlipValue, Math.Abs(peak.Degrees)) : UiText.PeakSlip;
    public string PlayText => isPlaying ? UiText.Pause : UiText.Play;
    public string RangeEnd => Timeline is { } timeline ? TimeSpan.FromSeconds(timeline.EndSeconds).ToString(@"mm\:ss\.fff") : UiText.NotAvailable;
    public double RangeStartSeconds => Timeline?.StartSeconds ?? 0;
    public double RangeEndSeconds => Timeline?.EndSeconds ?? 1;

    public GhostSynchronization Synchronization
    {
        get => synchronization;
        set { if (synchronization != value) { synchronization = value; OnPropertyChanged(); RefreshFrame(true); } }
    }

    public double PlaybackRate
    {
        get => playbackRate;
        set { if (playbackRate != value) { playbackRate = value; OnPropertyChanged(); } }
    }

    public double PositionSeconds
    {
        get => positionSeconds;
        set
        {
            if (updatingTimeline || Timeline is null || Math.Abs(positionSeconds - value) < SeekToleranceSeconds) return;
            Seek(value);
        }
    }

    public void Load(RecordingSession session, TelemetryLap lap, TelemetryLap? ghost, TrackSection section, double? progress, RecordingSession? ghostSession = null)
    {
        Pause();
        updatingTimeline = true;
        try
        {
            Timeline = new(session, lap, ghost, section, motion, ghostSession);
            positionSeconds = progress is { } distance ? Timeline.TimeAtProgress(distance) ?? Timeline.StartSeconds : Timeline.StartSeconds;
            RestoreMapOrientation(session.Identity);
            OnPropertyChanged(nameof(Timeline));
            OnPropertyChanged(nameof(TotalDeltaLabel));
            OnPropertyChanged(nameof(HasSelectedSection));
            OnPropertyChanged(nameof(TotalDelta));
            OnPropertyChanged(nameof(HasSession));
            OnPropertyChanged(nameof(CanPlay));
            OnPropertyChanged(nameof(CanSeekPeak));
            OnPropertyChanged(nameof(PeakText));
            OnPropertyChanged(nameof(RangeStartSeconds));
            OnPropertyChanged(nameof(RangeEndSeconds));
            OnPropertyChanged(nameof(RangeEnd));
            TogglePlaybackCommand.NotifyCanExecuteChanged();
            RestartCommand.NotifyCanExecuteChanged();
            PreviousSampleCommand.NotifyCanExecuteChanged();
            NextSampleCommand.NotifyCanExecuteChanged();
            SeekPeakCommand.NotifyCanExecuteChanged();
            RefreshFrame(true);
        }
        finally { updatingTimeline = false; }
    }

    private void RestoreMapOrientation(SessionIdentity identity)
    {
        if (string.Equals(mapTrackId, identity.TrackId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(mapLayout, identity.Layout, StringComparison.OrdinalIgnoreCase)) return;
        mapTrackId = identity.TrackId;
        mapLayout = identity.Layout;
        var result = settingsStore.Load();
        MapRotationDegrees = result.Settings.MapRotationFor(identity.TrackId, identity.Layout);
        MapOrientationStatus = result.Error is null ? "" : UiText.SettingsReadFailed;
        if (result.Error is not null)
            logger.LogWarning("Could not read map orientation: {Error}", result.Error);
        SaveMapOrientationCommand.NotifyCanExecuteChanged();
    }

    private void RotateMap(double deltaDegrees) =>
        MapRotationDegrees = PlanarRotation.NormalizeDegrees(MapRotationDegrees + deltaDegrees);

    private void SaveMapOrientation()
    {
        if (string.IsNullOrWhiteSpace(mapTrackId)) return;
        var trackId = mapTrackId;
        var layout = mapLayout ?? "";
        var error = settingsStore.Update(settings => settings.WithMapRotation(trackId, layout, MapRotationDegrees));
        MapOrientationStatus = error is null ? UiText.MapOrientationSaved : $"{UiText.SettingsWriteFailed} {error}";
        if (error is not null)
            logger.LogWarning("Could not save map orientation for {TrackId} {Layout}: {Error}", trackId, layout, error);
    }

    public void TogglePlayback()
    {
        if (!CanPlay) return;
        if (isPlaying) { Pause(); return; }
        if (positionSeconds >= RangeEndSeconds) Seek(RangeStartSeconds);
        isPlaying = true;
        OnPropertyChanged(nameof(PlayText));
    }

    public void Pause()
    {
        if (!isPlaying) return;
        isPlaying = false;
        OnPropertyChanged(nameof(PlayText));
    }

    public void Tick(TimeSpan elapsed)
    {
        if (!isPlaying || Timeline is null) return;
        positionSeconds = Math.Min(RangeEndSeconds, positionSeconds + elapsed.TotalSeconds * playbackRate);
        readoutElapsed += elapsed;
        var finished = positionSeconds >= RangeEndSeconds;
        RefreshFrame(finished || readoutElapsed >= ReadoutInterval);
        if (finished) Pause();
    }

    public void Seek(double time)
    {
        if (Timeline is null) return;
        Pause();
        positionSeconds = Math.Clamp(time, RangeStartSeconds, RangeEndSeconds);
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
        var samples = timeline.SelectedReplaySamples;
        var time = direction < 0
            ? samples.LastOrDefault(sample => sample.TimeSeconds < positionSeconds).TimeSeconds
            : samples.FirstOrDefault(sample => sample.TimeSeconds > positionSeconds, samples[^1]).TimeSeconds;
        Seek(Math.Clamp(time, RangeStartSeconds, RangeEndSeconds));
    }

    private void RefreshFrame(bool refreshReadout)
    {
        if (Timeline is not { } timeline) return;
        var frame = timeline.FrameAt(positionSeconds, synchronization);
        Frame = frame;
        OnPropertyChanged(nameof(Frame));
        OnPropertyChanged(nameof(PositionSeconds));
        if (!refreshReadout) return;
        readoutElapsed = TimeSpan.Zero;
        Readout = FrameReadout.From(frame, timeline.Session.Track.LengthMeters, positionSeconds);
        OnPropertyChanged(nameof(Readout));
    }

}
