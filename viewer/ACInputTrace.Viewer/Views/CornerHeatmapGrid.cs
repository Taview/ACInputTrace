using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using ACInputTrace.Viewer.Resources;
using ACInputTrace.Viewer.Presentation;

namespace ACInputTrace.Viewer.Views;

public sealed class CornerHeatmapGrid : DataGrid
{
    private bool rebuilding;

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
        rebuilding = true;
        try
        {
            ItemsSource = null;
            FrozenColumnCount = 0;
            Columns.Clear();
            // The shared grid theme uses a 33-DIP, one-line header. Named headers
            // must measure their wrapped content instead of clipping the candidate identifier.
            ClearValue(ColumnHeaderHeightProperty);
            if (Heatmap is not { } heatmap) return;
            if (heatmap.Columns.Any(column => column.IsNamed))
                ColumnHeaderHeight = double.NaN;
            Columns.Add(new DataGridTextColumn { Header = UiText.Lap, Binding = new Binding(nameof(HeatmapRow.Lap)), Width = 85 });
            Columns.Add(new DataGridTextColumn { Header = UiText.LapTime, Binding = new Binding(nameof(HeatmapRow.LapTime)), Width = 95 });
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
                if (column.IsNamed)
                    headerStyle.Setters.Add(new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
                Columns.Add(new DataGridTextColumn
                {
                    Header = column.Name,
                    HeaderTemplate = column.IsNamed ? (DataTemplate)FindResource("HeatmapNamedColumnHeader") : null,
                    Binding = new Binding($"{path}.{nameof(HeatmapCell.Label)}"),
                    CellStyle = cellStyle,
                    HeaderStyle = headerStyle,
                    Width = column.IsNamed ? new DataGridLength(140) : new DataGridLength(1, DataGridLengthUnitType.Star),
                    MinWidth = 66
                });
            }
            FrozenColumnCount = 2;
            ItemsSource = heatmap.Rows;
        }
        finally { rebuilding = false; }
    }

    private static string BrushKey(HeatmapLossBand band) => band switch
    {
        HeatmapLossBand.Best => "HeatmapBestBrush",
        HeatmapLossBand.Small => "HeatmapSmallLossBrush",
        HeatmapLossBand.Moderate => "HeatmapModerateLossBrush",
        HeatmapLossBand.Large => "HeatmapLargeLossBrush",
        _ => "HeatmapUnknownBrush"
    };

    protected override void OnSelectedCellsChanged(SelectedCellsChangedEventArgs e)
    {
        base.OnSelectedCellsChanged(e);
        if (rebuilding || e.AddedCells.Count == 0) return;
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
