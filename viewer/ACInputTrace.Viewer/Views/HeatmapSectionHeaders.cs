using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ACInputTrace.Viewer.Presentation;

namespace ACInputTrace.Viewer.Views;

/// <summary>A read-only spanning header band for the native heatmap DataGrid.
/// It shares the grid's column widths and horizontal viewport; cells remain native DataGrid cells.</summary>
public sealed class HeatmapSectionHeaders : FrameworkElement
{
    private const double HorizontalPadding = 5;
    private const double VerticalPadding = 4;
    private const double MinimumBandHeight = 28;
    private readonly List<HeaderBlock> blocks = new();
    private CornerHeatmapGrid? attachedGrid;
    private ScrollViewer? scrollViewer;
    private CornerHeatmap? measuredHeatmap;
    private double[] columnWidths = [];
    private double height;
    private double frozenWidth;
    private double horizontalOffset;
    private double viewportWidth;
    private double pixelsPerDip;
    private Brush? background;
    private Pen? borderPen;

    public static readonly DependencyProperty HeatmapGridProperty = DependencyProperty.Register(
        nameof(HeatmapGrid), typeof(CornerHeatmapGrid), typeof(HeatmapSectionHeaders),
        new PropertyMetadata(null, (owner, _) => ((HeatmapSectionHeaders)owner).Connect()));

    public CornerHeatmapGrid? HeatmapGrid
    {
        get => (CornerHeatmapGrid?)GetValue(HeatmapGridProperty);
        set => SetValue(HeatmapGridProperty, value);
    }

    public HeatmapSectionHeaders()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        Loaded += (_, _) => Connect();
        Unloaded += (_, _) => Disconnect();
    }

    private void Connect()
    {
        Disconnect();
        if (!IsLoaded || HeatmapGrid is not { } grid) return;
        attachedGrid = grid;
        grid.LayoutUpdated += OnGridLayoutUpdated;
        grid.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnGridScrollChanged), true);
        Refresh();
    }

    private void Disconnect()
    {
        if (attachedGrid is { } grid)
        {
            grid.LayoutUpdated -= OnGridLayoutUpdated;
            grid.RemoveHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnGridScrollChanged));
        }
        attachedGrid = null;
        scrollViewer = null;
        measuredHeatmap = null;
        columnWidths = [];
        blocks.Clear();
        SetBandHeight(0);
        InvalidateVisual();
    }

    private void OnGridLayoutUpdated(object? sender, EventArgs e) => Refresh();

    private void OnGridScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource == scrollViewer || scrollViewer is null)
            Refresh();
    }

    private void Refresh()
    {
        if (attachedGrid is not { } grid || grid.Heatmap is not { SectionHeaders.Count: > 0 } heatmap)
        {
            if (blocks.Count > 0)
            {
                blocks.Clear();
                measuredHeatmap = null;
                columnWidths = [];
                SetBandHeight(0);
                InvalidateVisual();
            }
            return;
        }

        // Wait until the DataGrid has built its columns after a session change.
        if (grid.Columns.Count != heatmap.Columns.Count + grid.FrozenColumnCount || grid.FrozenColumnCount != 2)
            return;

        scrollViewer ??= FindScrollViewer(grid);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var rebuild = !ReferenceEquals(measuredHeatmap, heatmap) || columnWidths.Length != grid.Columns.Count || pixelsPerDip != dpi;

        if (!rebuild)
        {
            for (var index = 0; index < columnWidths.Length; index++)
            {
                if (Math.Abs(columnWidths[index] - WidthFor(grid.Columns[index])) > 0.01)
                {
                    rebuild = true;
                    break;
                }
            }
        }

        if (rebuild)
            RebuildBlocks(grid, heatmap, dpi);

        var offset = scrollViewer?.HorizontalOffset ?? 0;
        var viewport = scrollViewer is { ViewportWidth: > 0 } viewer
            ? Math.Min(grid.ActualWidth, viewer.ViewportWidth)
            : grid.ActualWidth;
        if (rebuild || Math.Abs(horizontalOffset - offset) > 0.01 || Math.Abs(viewportWidth - viewport) > 0.01)
        {
            horizontalOffset = offset;
            viewportWidth = viewport;
            InvalidateVisual();
        }
    }

    private void RebuildBlocks(CornerHeatmapGrid grid, CornerHeatmap heatmap, double dpi)
    {
        measuredHeatmap = heatmap;
        pixelsPerDip = dpi;
        columnWidths = grid.Columns.Select(WidthFor).ToArray();
        var offsets = new double[columnWidths.Length + 1];
        for (var index = 0; index < columnWidths.Length; index++)
            offsets[index + 1] = offsets[index] + columnWidths[index];

        frozenWidth = offsets[grid.FrozenColumnCount];
        background = (Brush)FindResource("ControlBrush");
        var foreground = (Brush)FindResource("TextBrush");
        borderPen = new Pen((Brush)FindResource("BorderBrush"), 1);
        if (borderPen.CanFreeze) borderPen.Freeze();
        var desiredHeight = MinimumBandHeight;
        blocks.Clear();
        foreach (var span in heatmap.SectionHeaders)
        {
            var start = grid.FrozenColumnCount + span.StartColumn;
            var left = offsets[start];
            var width = offsets[start + span.ColumnCount] - left;
            if (width <= 0) continue;
            var text = FormatCaption(grid, span.Group.Name, foreground, dpi);
            text.MaxTextWidth = Math.Max(1, width - HorizontalPadding * 2);
            text.TextAlignment = TextAlignment.Center;
            desiredHeight = Math.Max(desiredHeight, text.Height + VerticalPadding * 2);
            blocks.Add(new(left, width, text));
        }
        SetBandHeight(desiredHeight);
    }

    // Keep native DataGrid auto-sizing; only reserve enough width for an unbroken caption word.
    // The total minimum is shared across the columns covered by the spanning header.
    internal static double CaptionMinimumColumnWidth(CornerHeatmapGrid grid, SectionHeaderSpan span)
    {
        var dpi = VisualTreeHelper.GetDpi(grid).PixelsPerDip;
        var wordWidth = span.Group.Name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => FormatCaption(grid, word, Brushes.Transparent, dpi).Width)
            .DefaultIfEmpty(0).Max();
        return Math.Ceiling((wordWidth + HorizontalPadding * 2) / span.ColumnCount);
    }

    private static FormattedText FormatCaption(CornerHeatmapGrid grid, string caption, Brush brush, double dpi) =>
        new(caption, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(grid.FontFamily, grid.FontStyle, FontWeights.SemiBold, grid.FontStretch),
            grid.FontSize, brush, dpi) { Trimming = TextTrimming.None };

    private void SetBandHeight(double value)
    {
        if (Math.Abs(height - value) < 0.01) return;
        height = value;
        InvalidateMeasure();
    }

    private static double WidthFor(DataGridColumn column) =>
        column.ActualWidth > 0 ? column.ActualWidth :
        column.Width.IsAbsolute ? Math.Max(column.MinWidth, column.Width.Value) : column.MinWidth;

    private static ScrollViewer? FindScrollViewer(DependencyObject parent)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is ScrollViewer viewer) return viewer;
            if (FindScrollViewer(child) is { } nested) return nested;
        }
        return null;
    }

    protected override Size MeasureOverride(Size availableSize) => new(0, height);

    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);
        if (blocks.Count == 0 || background is null || borderPen is null || RenderSize.Height <= 0) return;

        var right = Math.Min(ActualWidth, viewportWidth);
        context.DrawRectangle(background, null, new Rect(0, 0, right, ActualHeight));
        context.DrawLine(borderPen, new Point(0, ActualHeight - 0.5), new Point(right, ActualHeight - 0.5));
        if (right <= frozenWidth) return;

        // Frozen lap columns occupy their own fixed area. Only the section band scrolls.
        context.PushClip(new RectangleGeometry(new Rect(frozenWidth, 0, right - frozenWidth, ActualHeight)));
        foreach (var block in blocks)
        {
            var left = block.Left - horizontalOffset;
            var end = left + block.Width;
            if (end <= frozenWidth || left >= right) continue;

            var visibleLeft = Math.Max(left, frozenWidth);
            var visibleRight = Math.Min(end, right);
            context.PushClip(new RectangleGeometry(new Rect(visibleLeft, 0, visibleRight - visibleLeft, ActualHeight)));
            context.DrawText(block.Text, new Point(left + HorizontalPadding, (ActualHeight - block.Text.Height) / 2));
            context.Pop();
            context.DrawLine(borderPen, new Point(end - 0.5, 0), new Point(end - 0.5, ActualHeight));
        }
        context.Pop();
        context.DrawLine(borderPen, new Point(frozenWidth - 0.5, 0), new Point(frozenWidth - 0.5, ActualHeight));
    }

    private sealed record HeaderBlock(double Left, double Width, FormattedText Text);
}
