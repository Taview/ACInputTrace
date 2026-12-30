using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;
using ACInputTrace.Core.Playback;
using ACInputTrace.Viewer.Resources;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ACInputTrace.Viewer.Presentation;

/// <summary>Owns the active replay timeline, playback controls and map presentation state.</summary>
public sealed class ReplayViewModel : ObservableObject
{
    private static readonly TimeSpan ReadoutInterval = TimeSpan.FromMilliseconds(80);
    private const double PeakReviewZoom = 3;
    private const double SeekToleranceSeconds = 0.000001;
    private readonly MotionAnalyzer motion;
    private GhostSynchronization synchronization = GhostSynchronization.Distance;
    private bool isPlaying;
    private bool updatingTimeline;
    private double positionSeconds;
    private double playbackRate = 1;
    private TimeSpan readoutElapsed;
    private double mapZoom = 1;
    private bool followCar;
    private bool showVectors = true;
    private bool showAllLines;
    private bool showSpline;

    public ReplayViewModel(MotionAnalyzer motion)
    {
        this.motion = motion;
        TogglePlaybackCommand = new RelayCommand(TogglePlayback, () => CanPlay);
        RestartCommand = new RelayCommand(() => Seek(RangeStartSeconds), () => HasSession);
        PreviousSampleCommand = new RelayCommand(() => Step(-1), () => HasSession);
        NextSampleCommand = new RelayCommand(() => Step(1), () => HasSession);
        SeekProgressCommand = new RelayCommand<double>(SeekProgress);
        SeekPeakCommand = new RelayCommand(ReviewPeak, () => CanSeekPeak);
    }

    public IRelayCommand TogglePlaybackCommand { get; }
    public IRelayCommand RestartCommand { get; }
    public IRelayCommand PreviousSampleCommand { get; }
    public IRelayCommand NextSampleCommand { get; }
    public IRelayCommand<double> SeekProgressCommand { get; }
    public IRelayCommand SeekPeakCommand { get; }

    public double MapZoom { get => mapZoom; set => SetProperty(ref mapZoom, value); }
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
    public string TotalDeltaText => FrameReadout.FormatDelta(Timeline?.TotalDeltaSeconds);
    public bool TotalDeltaIsLoss => Timeline?.TotalDeltaSeconds > 0;
    public bool TotalDeltaIsGain => Timeline?.TotalDeltaSeconds < 0;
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

    public void Load(RecordingSession session, TelemetryLap lap, TelemetryLap? ghost, TrackSection section, double? progress)
    {
        Pause();
        updatingTimeline = true;
        try
        {
            Timeline = new(session, lap, ghost, section, motion);
            positionSeconds = progress is { } distance ? Timeline.TimeAtProgress(distance) ?? Timeline.StartSeconds : Timeline.StartSeconds;
            OnPropertyChanged(nameof(Timeline));
            OnPropertyChanged(nameof(TotalDeltaLabel));
            OnPropertyChanged(nameof(TotalDeltaText));
            OnPropertyChanged(nameof(TotalDeltaIsLoss));
            OnPropertyChanged(nameof(TotalDeltaIsGain));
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
        var lap = timeline.SelectedLap;
        var index = lap.FindTimeIndex(positionSeconds);
        if (direction < 0 && lap.Samples[index].TimeSeconds < positionSeconds) index++;
        Seek(lap.Samples[Math.Clamp(index + direction, 0, lap.Samples.Count - 1)].TimeSeconds);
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
