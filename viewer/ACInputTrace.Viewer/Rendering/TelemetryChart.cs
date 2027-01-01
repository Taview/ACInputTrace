using ACInputTrace.Viewer.Resources;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ACInputTrace.Core.Model;
using ACInputTrace.Core.Playback;

namespace ACInputTrace.Viewer.Rendering;

public sealed class TelemetryChart : LayeredDrawingSurface
{
    private const double LabelWidth = 72;
    private const double RightPadding = 12;
    private const double BottomPadding = 20;
    private const double RowPadding = 7;
    private const double MinimumDeltaAxisExtentSeconds = 0.01;

    private sealed record Trace(string Name, Brush Color, bool Signed, double DefaultMaximum,
        Func<TelemetrySample, ReplayTimeline, double?> Value);

    private static readonly Trace[] Traces =
    [
        new(UiText.Speed, RenderPalette.Selected, false, 250, (sample, _) => sample.SpeedKph),
        new(UiText.Brake, RenderPalette.Brake, false, 100, (sample, _) => sample.BrakePercent),
        new(UiText.Throttle, RenderPalette.Velocity, false, 100, (sample, _) => sample.ThrottlePercent),
        new(UiText.Steering, RenderPalette.Steering, true, 180, (sample, _) => sample.SteeringDegrees),
        new(UiText.Sideslip, RenderPalette.Slip, true, 20, (sample, timeline) => timeline.SideslipDegrees(sample))
    ];

    public static readonly DependencyProperty TimelineProperty = DependencyProperty.Register(nameof(Timeline), typeof(ReplayTimeline),
        typeof(TelemetryChart), new PropertyMetadata(null, (owner, _) => ((TelemetryChart)owner).DrawTraces()));
    public static readonly DependencyProperty FrameProperty = DependencyProperty.Register(nameof(Frame), typeof(ReplayFrame?),
        typeof(TelemetryChart), new PropertyMetadata(null, (owner, _) => ((TelemetryChart)owner).DrawCursor()));

    public ReplayTimeline? Timeline { get => (ReplayTimeline?)GetValue(TimelineProperty); set => SetValue(TimelineProperty, value); }
    public ReplayFrame? Frame { get => (ReplayFrame?)GetValue(FrameProperty); set => SetValue(FrameProperty, value); }
    public static readonly DependencyProperty SeekCommandProperty = DependencyProperty.Register(nameof(SeekCommand),
        typeof(ICommand), typeof(TelemetryChart), new PropertyMetadata(null));
    public ICommand? SeekCommand { get => (ICommand?)GetValue(SeekCommandProperty); set => SetValue(SeekCommandProperty, value); }

    public TelemetryChart()
    {
        SizeChanged += (_, _) => { DrawTraces(); DrawCursor(); };
        Cursor = Cursors.Cross;
    }

    private double PlotWidth => Math.Max(1, ActualWidth - LabelWidth - RightPadding);
    private double PlotHeight => Math.Max(1, ActualHeight - BottomPadding);

    private void DrawTraces()
    {
        using var context = StaticLayer.RenderOpen();
        if (Timeline is not { } timeline || ActualWidth <= LabelWidth + RightPadding || ActualHeight <= BottomPadding) return;
        var section = timeline.Section;
        var showSectionDelta = section.Number != 0;
        var rowHeight = PlotHeight / (Traces.Length + (showSectionDelta ? 1 : 0));
        if (showSectionDelta) DrawSectionDelta(context, timeline, rowHeight);
        var selected = timeline.SelectedLap;
        var ghost = timeline.GhostLap;
        var referencePen = RenderPalette.CreatePen(RenderPalette.Ghost, 1.2, DashStyles.Dash);
        for (var index = 0; index < Traces.Length; index++)
        {
            var trace = Traces[index];
            var y = (index + (showSectionDelta ? 1 : 0)) * rowHeight;
            var maximum = trace.DefaultMaximum;
            maximum = FindMaximum(selected, maximum);
            if (ghost is not null) maximum = FindMaximum(ghost, maximum);
            var minimum = trace.Signed ? -maximum : 0;
            RenderPalette.Text(context, trace.Name, new(8, y + 5), PixelsPerDip, trace.Color);
            RenderPalette.Text(context, trace.Signed ? $"±{maximum:F0}°" : $"{maximum:F0}", new(8, y + 20), PixelsPerDip);
            context.DrawLine(RenderPalette.GridPen, new(LabelWidth, y + rowHeight - 1), new(LabelWidth + PlotWidth, y + rowHeight - 1));
            if (trace.Signed)
            {
                var zero = ProjectY(0);
                context.DrawLine(RenderPalette.GridPen, new(LabelWidth, zero), new(LabelWidth + PlotWidth, zero));
            }

            if (ghost is not null) context.DrawGeometry(null, referencePen, CreatePath(ghost));
            context.DrawGeometry(null, RenderPalette.CreatePen(trace.Color, 1.5), CreatePath(selected));

            double FindMaximum(TelemetryLap lap, double currentMaximum)
            {
                foreach (var sample in ReferenceEquals(lap, timeline.SelectedLap) ? timeline.SelectedTrace : timeline.GhostTrace)
                    if (section.Contains(sample.Progress) && trace.Value(sample, timeline) is { } value)
                        currentMaximum = Math.Max(currentMaximum, Math.Abs(value));
                return currentMaximum;
            }

            double ProjectY(double value) => y + rowHeight - RowPadding -
                Math.Clamp((value - minimum) / (maximum - minimum), 0, 1) * Math.Max(1, rowHeight - 2 * RowPadding);

            StreamGeometry CreatePath(TelemetryLap lap)
            {
                var geometry = new StreamGeometry();
                using (var path = geometry.Open())
                {
                    TelemetrySample? previous = null;
                    foreach (var sample in ReferenceEquals(lap, timeline.SelectedLap) ? timeline.SelectedTrace : timeline.GhostTrace)
                    {
                        if (!section.Contains(sample.Progress)) continue;
                        if (trace.Value(sample, timeline) is not { } value || !double.IsFinite(value))
                        {
                            previous = null;
                            continue;
                        }
                        var point = new Point(ProjectX(sample.Progress, timeline), ProjectY(value));
                        if (previous is null || !timeline.IsTraceContinuous(lap, previous.Value, sample))
                            path.BeginFigure(point, false, false);
                        else path.LineTo(point, true, true);
                        previous = sample;
                    }
                }
                geometry.Freeze();
                return geometry;
            }
        }
        var length = timeline.Session.Track.LengthMeters;
        RenderPalette.Text(context, $"{section.EntryProgress * length:F0} m", new(LabelWidth, PlotHeight + 2), PixelsPerDip);
        RenderPalette.Text(context, $"{section.ExitProgress * length:F0} m", new(Math.Max(LabelWidth, ActualWidth - 68), PlotHeight + 2), PixelsPerDip);
    }

    private void DrawSectionDelta(DrawingContext context, ReplayTimeline timeline, double rowHeight)
    {
        RenderPalette.Text(context, UiText.SectionDeltaTrace, new(8, 5), PixelsPerDip);
        context.DrawLine(RenderPalette.GridPen, new(LabelWidth, rowHeight - 1), new(LabelWidth + PlotWidth, rowHeight - 1));
        var zero = rowHeight / 2;
        context.DrawLine(RenderPalette.GridPen, new(LabelWidth, zero), new(LabelWidth + PlotWidth, zero));

        if (timeline.SectionComparison is not { } comparison)
        {
            RenderPalette.Text(context, UiText.NotAvailable, new(8, 20), PixelsPerDip);
            return;
        }

        var maximum = Math.Max(MinimumDeltaAxisExtentSeconds, comparison.Points.Max(point => Math.Abs(point.DeltaSeconds)));
        RenderPalette.Text(context, $"±{maximum:F3}", new(8, 20), PixelsPerDip);
        var halfHeight = Math.Max(0.5, zero - RowPadding);
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            var first = true;
            foreach (var point in comparison.Points)
            {
                var position = new Point(ProjectX(point.Progress, timeline), zero - point.DeltaSeconds / maximum * halfHeight);
                if (first) path.BeginFigure(position, false, false);
                else path.LineTo(position, true, true);
                first = false;
            }
        }
        geometry.Freeze();
        context.DrawGeometry(null, RenderPalette.CreatePen(RenderPalette.Delta, 1.5), geometry);
    }

    private double ProjectX(double progress, ReplayTimeline timeline) => LabelWidth +
        timeline.Section.DistanceFromEntry(progress) / timeline.Section.LengthProgress * PlotWidth;

    private void DrawCursor()
    {
        using var context = OverlayLayer.RenderOpen();
        if (Timeline is not { } timeline || Frame is not { } frame || !timeline.Section.Contains(frame.Selected.Progress)) return;
        var x = ProjectX(frame.Selected.Progress, timeline);
        context.DrawLine(RenderPalette.CursorPen, new(x, 0), new(x, PlotHeight));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        CaptureMouse();
        Seek(e.GetPosition(this));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) Seek(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        ReleaseMouseCapture();
    }

    private void Seek(Point point)
    {
        if (Timeline is not { } timeline) return;
        var fraction = Math.Clamp((point.X - LabelWidth) / PlotWidth, 0, 1);
        var progress = timeline.Section.ProgressAtDistance(fraction * timeline.Section.LengthProgress);
        if (SeekCommand?.CanExecute(progress) == true) SeekCommand.Execute(progress);
    }
}
