using ACInputTrace.Viewer.Presentation;
using ACInputTrace.Viewer.Resources;
using CommunityToolkit.Mvvm.Input;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ACInputTrace.Core.Model;
using ACInputTrace.Core.Playback;

namespace ACInputTrace.Viewer.Rendering;

public sealed class TrackMap : LayeredDrawingSurface
{
    public const double MinimumZoom = 1.0;
    public const double MaximumZoom = 20.0;
    private const double WheelZoomFactor = 1.2;
    private const double WheelDeltaPerNotch = 120.0;
    private const double HeadingArrowPixels = 78;
    private const double VelocityArrowPixels = 112;
    private const double PanThresholdPixels = 3;
    private readonly TrackCamera camera = new();
    private readonly MatrixTransform worldTransform = new();
    private TrackDrawingCache? cache;
    private Point? dragOrigin;
    private Point? wheelZoomAnchor;
    private Point lastPointer;
    private bool dragged;
    private readonly List<(PlanarVector Position, FormattedText Text)> mapLabels = new();
    private readonly List<Rect> occupiedLabelBounds = new();
    private double scaleLegendMeters;
    private FormattedText? scaleLegendText;
    private double labelPixelsPerDip;

    public static readonly DependencyProperty TimelineProperty = DependencyProperty.Register(nameof(Timeline), typeof(ReplayTimeline),
        typeof(TrackMap), new PropertyMetadata(null, (owner, args) => ((TrackMap)owner).TimelineChanged((ReplayTimeline?)args.OldValue)));
    public static readonly DependencyProperty SectionLabelsProperty = DependencyProperty.Register(nameof(SectionLabels), typeof(SectionDisplay),
        typeof(TrackMap), new PropertyMetadata(SectionDisplay.Empty, (owner, _) => ((TrackMap)owner).LabelsChanged()));
    public static readonly DependencyProperty FrameProperty = DependencyProperty.Register(nameof(Frame), typeof(ReplayFrame?),
        typeof(TrackMap), new PropertyMetadata(null, (owner, _) => ((TrackMap)owner).RenderFrame()));
    public static readonly DependencyProperty ZoomProperty = DependencyProperty.Register(nameof(Zoom), typeof(double),
        typeof(TrackMap), new FrameworkPropertyMetadata(MinimumZoom, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            (owner, _) => ((TrackMap)owner).ResizeScene(), (_, value) => ClampZoom((double)value)));
    public static readonly DependencyProperty RotationDegreesProperty = DependencyProperty.Register(nameof(RotationDegrees), typeof(double),
        typeof(TrackMap), new PropertyMetadata(0.0, (owner, _) => ((TrackMap)owner).RotationChanged()));
    public static readonly DependencyProperty FollowProperty = DependencyProperty.Register(nameof(Follow), typeof(bool),
        typeof(TrackMap), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (owner, _) => ((TrackMap)owner).RenderFrame()));
    public static readonly DependencyProperty ShowVectorsProperty = DependencyProperty.Register(nameof(ShowVectors), typeof(bool),
        typeof(TrackMap), new PropertyMetadata(true, (owner, _) => ((TrackMap)owner).RenderFrame()));
    public static readonly DependencyProperty ShowAllLinesProperty = DependencyProperty.Register(nameof(ShowAllLines), typeof(bool),
        typeof(TrackMap), new PropertyMetadata(false, (owner, _) => ((TrackMap)owner).DrawScene()));
    public static readonly DependencyProperty ShowSplineProperty = DependencyProperty.Register(nameof(ShowSpline), typeof(bool),
        typeof(TrackMap), new PropertyMetadata(false, (owner, _) => ((TrackMap)owner).DrawScene()));

    public ReplayTimeline? Timeline { get => (ReplayTimeline?)GetValue(TimelineProperty); set => SetValue(TimelineProperty, value); }
    public SectionDisplay SectionLabels { get => (SectionDisplay)GetValue(SectionLabelsProperty); set => SetValue(SectionLabelsProperty, value); }
    public ReplayFrame? Frame { get => (ReplayFrame?)GetValue(FrameProperty); set => SetValue(FrameProperty, value); }
    public double Zoom { get => (double)GetValue(ZoomProperty); set => SetValue(ZoomProperty, value); }
    public double RotationDegrees { get => (double)GetValue(RotationDegreesProperty); set => SetValue(RotationDegreesProperty, value); }
    public bool Follow { get => (bool)GetValue(FollowProperty); set => SetValue(FollowProperty, value); }
    public bool ShowVectors { get => (bool)GetValue(ShowVectorsProperty); set => SetValue(ShowVectorsProperty, value); }
    public bool ShowAllLines { get => (bool)GetValue(ShowAllLinesProperty); set => SetValue(ShowAllLinesProperty, value); }
    public bool ShowSpline { get => (bool)GetValue(ShowSplineProperty); set => SetValue(ShowSplineProperty, value); }
    public static readonly DependencyProperty SeekCommandProperty = DependencyProperty.Register(nameof(SeekCommand),
        typeof(ICommand), typeof(TrackMap), new PropertyMetadata(null));
    public ICommand? SeekCommand { get => (ICommand?)GetValue(SeekCommandProperty); set => SetValue(SeekCommandProperty, value); }

    public IRelayCommand FitCommand { get; }

    public TrackMap()
    {
        FitCommand = new RelayCommand(Fit);
        StaticLayer.Transform = worldTransform;
        SizeChanged += (_, _) => ResizeScene();
        Cursor = Cursors.Hand;
    }

    public void Fit()
    {
        if (Timeline is not { } timeline) return;
        camera.Fit(timeline.Session.Track, timeline.Section, RotationDegrees);
        SetCurrentValue(FollowProperty, false);
        SetCurrentValue(ZoomProperty, MinimumZoom);
        ResizeScene();
    }

    private void TimelineChanged(ReplayTimeline? previous)
    {
        if (Timeline is not { } timeline)
        {
            cache = null;
            DrawScene();
            RenderFrame();
            return;
        }
        if (!ReferenceEquals(cache?.Session, timeline.Session))
            cache = new(timeline.Session);

        if (previous is null || !ReferenceEquals(previous.Session, timeline.Session) || previous.Section != timeline.Section)
            Fit();
        else
            DrawScene();
    }

    private void LabelsChanged()
    {
        if (Timeline is not { } timeline) return;
        RebuildLabels(timeline);
        RenderFrame();
    }

    private void RotationChanged()
    {
        if (Timeline is not { } timeline) return;
        var center = camera.Center;
        camera.Fit(timeline.Session.Track, timeline.Section, RotationDegrees);
        if (Zoom > MinimumZoom || Follow) camera.Center = center;
        ResizeScene();
    }

    private void ResizeScene()
    {
        camera.Resize(RenderSize, Zoom, wheelZoomAnchor);
        DrawScene();
        RenderFrame();
    }

    private void DrawScene()
    {
        using var context = StaticLayer.RenderOpen();
        if (cache is null || Timeline is not { } timeline || ActualWidth <= 0 || ActualHeight <= 0) return;
        var scale = camera.Scale;
        context.DrawGeometry(RenderPalette.Road, null, cache.Road);
        var boundaryPen = RenderPalette.CreatePen(RenderPalette.Boundary, 1.1 / scale);
        context.DrawGeometry(null, boundaryPen, cache.LeftBoundary);
        context.DrawGeometry(null, boundaryPen, cache.RightBoundary);
        if (ShowSpline)
            context.DrawGeometry(null, RenderPalette.CreatePen(RenderPalette.Spline, 1 / scale, DashStyles.Dash), cache.Spline);
        if (ShowAllLines)
        {
            var pen = RenderPalette.CreatePen(RenderPalette.Spline, 0.7 / scale);
            foreach (var lap in timeline.Session.Laps)
                if (lap != timeline.SelectedLap && lap != timeline.GhostLap) context.DrawGeometry(null, pen, cache.PathFor(lap));
        }
        if (timeline.GhostLap is { } ghost)
            context.DrawGeometry(null, RenderPalette.CreatePen(RenderPalette.Ghost, 1.65 / scale, DashStyles.Dash),
                timeline.HasCompleteGhostTraversal ? TrackDrawingCache.ContinuousPath(timeline.GhostReplaySamples) : cache.PathFor(ghost));
        context.DrawGeometry(null, RenderPalette.CreatePen(RenderPalette.Selected, 1.8 / scale),
            timeline.HasCompleteSelectedTraversal ? TrackDrawingCache.ContinuousPath(timeline.SelectedReplaySamples) : cache.PathFor(timeline.SelectedLap));
        if (timeline.Section.Number != 0)
        {
            DrawGate(timeline.Section.EntryProgress, RenderPalette.Selected);
            foreach (var peak in timeline.Section.Peaks) DrawGate(peak.Progress, RenderPalette.Ghost);
            DrawGate(timeline.Section.ExitProgress, RenderPalette.Velocity);
        }
        worldTransform.Matrix = camera.Matrix;
        RebuildLabels(timeline);

        void DrawGate(double progress, Brush brush)
        {
            var gate = timeline.Session.Track.AtProgress(progress);
            context.DrawLine(RenderPalette.CreatePen(brush, 1.4 / scale, DashStyles.Dash),
                new(gate.Left.X, gate.Left.Z), new(gate.Right.X, gate.Right.Z));
        }
    }

    private void RenderFrame()
    {
        using var context = OverlayLayer.RenderOpen();
        if (Timeline is not { } timeline || Frame is not { } frame || ActualWidth <= 0 || ActualHeight <= 0) return;
        if (Follow) camera.Center = frame.Selected.Position.Planar;
        worldTransform.Matrix = camera.Matrix;

        if (frame.Ghost is { } ghost)
            DrawCar(context, ghost, frame.GhostMotion?.Heading, frame.GhostMotion?.TravelDirection, frame.GhostMotion?.EstimatedMovement, RenderPalette.Ghost, false);
        DrawCar(context, frame.Selected, frame.Motion.Heading, frame.Motion.TravelDirection, frame.Motion.EstimatedMovement, RenderPalette.Selected, ShowVectors);

        // Labels are screen-space; world geometry and text layout are retained.
        if (labelPixelsPerDip != PixelsPerDip) RebuildLabels(timeline);
        occupiedLabelBounds.Clear();
        foreach (var label in mapLabels)
        {
            var point = camera.Project(label.Position);
            if (timeline.Section.Number == 0)
                DrawCircuitLabel(context, point, label.Text);
            else if (point.X >= 0 && point.X < ActualWidth - 25 && point.Y >= 0 && point.Y < ActualHeight - 18)
                context.DrawText(label.Text, point + new Vector(7, -14));
        }
        if (scaleLegendText is not null)
        {
            var origin = new Point(14, ActualHeight - 15);
            context.DrawLine(RenderPalette.CursorPen, origin, origin + new Vector(scaleLegendMeters * camera.Scale, 0));
            context.DrawText(scaleLegendText, origin + new Vector(0, -17));
        }
    }

    // Place long section names beside their peaks without overlapping other labels.
    // The reusable bounds list avoids allocating a layout object on every playback frame.
    private void DrawCircuitLabel(DrawingContext context, Point anchor, FormattedText text)
    {
        if (!new Rect(RenderSize).Contains(anchor)) return;
        const double gap = 7;
        var width = text.Width;
        var height = text.Height;
        for (var position = 0; position < 8; position++)
        {
            var offset = position switch
            {
                0 => new Vector(gap, -height),
                1 => new Vector(-width - gap, -height),
                2 => new Vector(gap, gap),
                3 => new Vector(-width - gap, gap),
                4 => new Vector(-width / 2, -height - gap),
                5 => new Vector(-width / 2, gap),
                6 => new Vector(gap * 2, -height * 2),
                _ => new Vector(-width - gap * 2, height)
            };
            var origin = anchor + offset;
            var bounds = new Rect(origin, new Size(width, height));
            if (!new Rect(RenderSize).Contains(bounds)) continue;
            bounds.Inflate(2, 1);
            var overlaps = false;
            foreach (var occupied in occupiedLabelBounds)
            {
                if (!occupied.IntersectsWith(bounds)) continue;
                overlaps = true;
                break;
            }
            if (overlaps) continue;
            occupiedLabelBounds.Add(bounds);
            context.DrawText(text, origin);
            return;
        }
    }

    private void RebuildLabels(ReplayTimeline timeline)
    {
        labelPixelsPerDip = PixelsPerDip;
        mapLabels.Clear();
        var track = timeline.Session.Track;
        if (timeline.Section.Number == 0)
        {
            mapLabels.Add((track.Points[0].Center, RenderPalette.FormatText(UiText.StartFinish, labelPixelsPerDip)));
            foreach (var (section, name) in SectionLabels.CircuitLabels(timeline.Session.Sections))
                mapLabels.Add((track.AtProgress(section.ProgressAtDistance(section.LengthProgress / 2)).Center,
                    RenderPalette.FormatText(name, labelPixelsPerDip)));
        }
        else
        {
            mapLabels.Add((track.AtProgress(timeline.Section.EntryProgress).Left, RenderPalette.FormatText(UiText.Entry, labelPixelsPerDip, RenderPalette.Selected)));
            foreach (var peak in timeline.Section.Peaks)
                mapLabels.Add((track.AtProgress(peak.Progress).Left,
                    RenderPalette.FormatText(string.Format(UiText.PeakNumberFormat, peak.Number), labelPixelsPerDip, RenderPalette.Ghost)));
            mapLabels.Add((track.AtProgress(timeline.Section.ExitProgress).Left, RenderPalette.FormatText(UiText.Exit, labelPixelsPerDip, RenderPalette.Velocity)));
        }
        var desiredMeters = 80 / camera.Scale;
        var decade = Math.Pow(10, Math.Floor(Math.Log10(desiredMeters)));
        var ratio = desiredMeters / decade;
        scaleLegendMeters = (ratio >= 5 ? 5 : ratio >= 2 ? 2 : 1) * decade;
        scaleLegendText = RenderPalette.FormatText($"{scaleLegendMeters:G} m", labelPixelsPerDip);
    }

    private void DrawCar(DrawingContext context, TelemetrySample sample, PlanarVector? heading, PlanarVector? travel, PlanarVector? estimate, Brush body, bool vectors)
    {
        var center = camera.Project(sample.Position.Planar);
        if (!new Rect(RenderSize).Contains(center)) return;
        if ((heading ?? travel ?? estimate) is { } direction)
            VehicleGlyph.DrawCar(context, center, camera.RotateDirection(direction), body);
        else
            context.DrawEllipse(body, RenderPalette.VehicleOutline, center, 5, 5);
        if (!vectors) return;
        if (travel is { } velocity) VehicleGlyph.DrawArrow(context, center, camera.RotateDirection(velocity), VelocityArrowPixels, RenderPalette.VelocityPen);
        if (heading is { } forward) VehicleGlyph.DrawArrow(context, center, camera.RotateDirection(forward), HeadingArrowPixels, RenderPalette.HeadingPen);
    }

    private static double ClampZoom(double zoom) => double.IsNaN(zoom)
        ? MinimumZoom
        : Math.Clamp(zoom, MinimumZoom, MaximumZoom);

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (Timeline is null || ActualWidth <= 0 || ActualHeight <= 0) return;

        var zoom = ClampZoom(Zoom * Math.Pow(WheelZoomFactor, e.Delta / WheelDeltaPerNotch));
        if (zoom != Zoom)
        {
            wheelZoomAnchor = Follow ? null : e.GetPosition(this);
            try
            {
                SetCurrentValue(ZoomProperty, zoom);
            }
            finally
            {
                wheelZoomAnchor = null;
            }
        }
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (Timeline is null) return;
        lastPointer = e.GetPosition(this);
        dragOrigin = lastPointer;
        dragged = false;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragOrigin is not { } origin || !IsMouseCaptured) return;
        var point = e.GetPosition(this);
        if (!dragged && (point - origin).Length < PanThresholdPixels) return;
        dragged = true;
        SetCurrentValue(FollowProperty, false);
        camera.Pan(point - lastPointer);
        lastPointer = point;
        RenderFrame();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (dragOrigin is null) return;
        dragOrigin = null;
        ReleaseMouseCapture();
        if (dragged || Timeline is not { } timeline) return;
        var position = camera.Unproject(e.GetPosition(this));
        var nearest = timeline.Session.Track.Points.MinBy(point => (point.Center - position).Length);
        if (SeekCommand?.CanExecute(nearest.Progress) == true) SeekCommand.Execute(nearest.Progress);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        dragOrigin = null;
    }
}
