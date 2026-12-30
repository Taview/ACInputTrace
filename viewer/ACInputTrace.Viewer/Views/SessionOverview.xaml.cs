using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using ACInputTrace.Viewer.Presentation;

namespace ACInputTrace.Viewer.Views;

public partial class SessionOverview : UserControl
{
    private bool rebuilding;

    public static readonly DependencyProperty HeatmapProperty = DependencyProperty.Register(nameof(Heatmap),
        typeof(CornerHeatmap), typeof(SessionOverview),
        new PropertyMetadata(null, (owner, _) => ((SessionOverview)owner).BuildHeatmap()));

    public CornerHeatmap? Heatmap
    {
        get => (CornerHeatmap?)GetValue(HeatmapProperty);
        set => SetValue(HeatmapProperty, value);
    }

    public event Action<CornerReview>? ReviewRequested;

    public SessionOverview() => InitializeComponent();

    private void BuildHeatmap()
    {
        rebuilding = true;
        try
        {
            HeatmapGrid.ItemsSource = null;
            HeatmapGrid.FrozenColumnCount = 0;
            HeatmapGrid.Columns.Clear();
            if (Heatmap is not { } heatmap) return;
            HeatmapGrid.Columns.Add(new DataGridTextColumn { Header = "Lap", Binding = new Binding(nameof(HeatmapRow.Lap)), Width = 85 });
            HeatmapGrid.Columns.Add(new DataGridTextColumn { Header = "Lap time", Binding = new Binding(nameof(HeatmapRow.LapTime)), Width = 95 });
            for (var index = 0; index < heatmap.Columns.Count; index++)
            {
                var column = heatmap.Columns[index];
                var path = $"Cells[{index}]";
                var cellStyle = new Style(typeof(DataGridCell), (Style)FindResource(typeof(DataGridCell)));
                cellStyle.Setters.Add(new Setter(Control.BackgroundProperty, new Binding($"{path}.{nameof(HeatmapCell.Background)}")));
                cellStyle.Setters.Add(new Setter(ToolTipProperty, new Binding($"{path}.{nameof(HeatmapCell.Description)}")));
                var headerStyle = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader),
                    (Style)FindResource(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader)));
                headerStyle.Setters.Add(new Setter(ToolTipProperty, column.Description));
                HeatmapGrid.Columns.Add(new DataGridTextColumn
                {
                    Header = column.Name,
                    Binding = new Binding($"{path}.{nameof(HeatmapCell.Label)}"),
                    CellStyle = cellStyle,
                    HeaderStyle = headerStyle,
                    Width = new DataGridLength(1, DataGridLengthUnitType.Star),
                    MinWidth = 66
                });
            }
            HeatmapGrid.FrozenColumnCount = 2;
            HeatmapGrid.ItemsSource = heatmap.Rows;
        }
        finally { rebuilding = false; }
    }

    private void HeatmapGrid_SelectedCellsChanged(object sender, SelectedCellsChangedEventArgs e)
    {
        if (rebuilding || e.AddedCells.Count == 0) return;
        var cell = e.AddedCells[0];
        var cornerIndex = cell.Column.DisplayIndex - 2;
        if (cell.Item is not HeatmapRow row || cornerIndex < 0 || cornerIndex >= row.Cells.Count) return;
        if (row.Cells[cornerIndex].Review is not { } review) return;
        // Defer until DataGrid has finished committing selection and focus.
        Dispatcher.BeginInvoke(new Action(() =>
        {
            HeatmapGrid.SelectedCells.Clear();
            ReviewRequested?.Invoke(review);
        }));
    }

    private void PriorityReview_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: CornerPriority { Review: { } review } })
            ReviewRequested?.Invoke(review);
    }
}
