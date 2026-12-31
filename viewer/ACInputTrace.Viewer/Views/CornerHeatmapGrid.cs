using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using ACInputTrace.Viewer.Resources;
using ACInputTrace.Viewer.Presentation;

namespace ACInputTrace.Viewer.Views;

public sealed class CornerHeatmapGrid : DataGrid
{
    private bool suppressReview;

    public static readonly DependencyProperty HeatmapProperty = DependencyProperty.Register(nameof(Heatmap),
        typeof(CornerHeatmap), typeof(CornerHeatmapGrid),
        new PropertyMetadata(null, (owner, _) => ((CornerHeatmapGrid)owner).BuildHeatmap()));

    public CornerHeatmap? Heatmap
    {
        get => (CornerHeatmap?)GetValue(HeatmapProperty);
        set => SetValue(HeatmapProperty, value);
    }

    public static readonly DependencyProperty ReviewCommandProperty = DependencyProperty.Register(nameof(ReviewCommand),
        typeof(ICommand), typeof(CornerHeatmapGrid), new PropertyMetadata(null));
    public ICommand? ReviewCommand { get => (ICommand?)GetValue(ReviewCommandProperty); set => SetValue(ReviewCommandProperty, value); }

    private void BuildHeatmap()
    {
        suppressReview = true;
        try
        {
            ItemsSource = null;
            FrozenColumnCount = 0;
            Columns.Clear();
            if (Heatmap is not { } heatmap) return;
            Columns.Add(new DataGridTextColumn
            {
                Header = UiText.Lap, Binding = new Binding(nameof(HeatmapRow.Lap)), SortMemberPath = nameof(HeatmapRow.LapNumber)
            });
            Columns.Add(new DataGridTextColumn
            {
                Header = UiText.LapTime, Binding = new Binding(nameof(HeatmapRow.LapTime)), SortMemberPath = nameof(HeatmapRow.LapTimeSeconds)
            });
            for (var index = 0; index < heatmap.Columns.Count; index++)
            {
                var column = heatmap.Columns[index];
                var path = $"Cells[{index}]";
                var cellStyle = new Style(typeof(DataGridCell), (Style)FindResource(typeof(DataGridCell)));
                foreach (var band in Enum.GetValues<HeatmapLossBand>())
                {
                    var trigger = new DataTrigger
                    {
                        Binding = new Binding($"{path}.{nameof(HeatmapCell.LossBand)}"),
                        Value = band
                    };
                    trigger.Setters.Add(new Setter(Control.BackgroundProperty, FindResource(BrushKey(band))));
                    cellStyle.Triggers.Add(trigger);
                }
                cellStyle.Setters.Add(new Setter(ToolTipProperty, new Binding($"{path}.{nameof(HeatmapCell.Description)}")));
                var headerStyle = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader),
                    (Style)FindResource(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader)));
                headerStyle.Setters.Add(new Setter(ToolTipProperty, column.Description));
                Columns.Add(new DataGridTextColumn
                {
                    Header = column.Name,
                    Binding = new Binding($"{path}.{nameof(HeatmapCell.Label)}"),
                    SortMemberPath = $"{path}.{nameof(HeatmapCell.LossSeconds)}",
                    CellStyle = cellStyle,
                    HeaderStyle = headerStyle
                });
            }
            FrozenColumnCount = 2;
            foreach (var span in heatmap.SectionHeaders)
            {
                var minimum = HeatmapSectionHeaders.CaptionMinimumColumnWidth(this, span);
                if (minimum <= MinColumnWidth) continue;
                for (var index = span.StartColumn; index < span.StartColumn + span.ColumnCount; index++)
                    Columns[FrozenColumnCount + index].MinWidth = minimum;
            }
            ItemsSource = heatmap.Rows;
        }
        finally { suppressReview = false; }
    }

    private static string BrushKey(HeatmapLossBand band) => band switch
    {
        HeatmapLossBand.Best => "HeatmapBestBrush",
        HeatmapLossBand.Small => "HeatmapSmallLossBrush",
        HeatmapLossBand.Moderate => "HeatmapModerateLossBrush",
        HeatmapLossBand.Large => "HeatmapLargeLossBrush",
        _ => "HeatmapUnknownBrush"
    };

    protected override void OnSorting(DataGridSortingEventArgs eventArgs)
    {
        // Sorting is a row-view operation, not a request to review a selected cell.
        var previous = suppressReview;
        suppressReview = true;
        try
        {
            SelectedCells.Clear();
            base.OnSorting(eventArgs);
        }
        finally { suppressReview = previous; }
    }

    protected override void OnSelectedCellsChanged(SelectedCellsChangedEventArgs e)
    {
        base.OnSelectedCellsChanged(e);
        if (suppressReview || e.AddedCells.Count == 0) return;
        var cell = e.AddedCells[0];
        var cornerIndex = cell.Column.DisplayIndex - 2;
        if (cell.Item is not HeatmapRow row || cornerIndex < 0 || cornerIndex >= row.Cells.Count) return;
        if (row.Cells[cornerIndex].Review is not { } review) return;
        // Defer until DataGrid has finished committing selection and focus.
        var heatmap = Heatmap;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!ReferenceEquals(heatmap, Heatmap)) return;
            SelectedCells.Clear();
            if (ReviewCommand?.CanExecute(review) == true) ReviewCommand.Execute(review);
        }));
    }

}
