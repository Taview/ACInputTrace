using System.Windows.Controls;
using ACInputTrace.Viewer.Views;
using Xunit;

namespace ACInputTrace.Viewer.Tests;

public sealed class SessionOverviewTests
{
    [Fact]
    public Task ViewerLoadsWithThemedGridsAndAutomaticHeatmapHeaderHeight()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var app = new App();
                app.InitializeComponent();
                var overview = new SessionOverview();
                var grid = Assert.IsType<CornerHeatmapGrid>(overview.FindName("HeatmapGrid"));
                Assert.True(double.IsNaN(grid.ColumnHeaderHeight));
                Assert.Equal(app.FindResource("PanelBrush"), grid.RowBackground);
                Assert.Equal(app.FindResource("BackgroundBrush"), grid.AlternatingRowBackground);

                var window = new MainWindow();
                foreach (var name in new[] { "PeakComparisonGrid", "SectionComparisonGrid" })
                {
                    var comparison = Assert.IsType<DataGrid>(window.FindName(name));
                    Assert.Equal(app.FindResource("PanelBrush"), comparison.RowBackground);
                    Assert.Equal(app.FindResource("AlternateRowBrush"), comparison.AlternatingRowBackground);
                    Assert.Equal(app.FindResource("TextBrush"), comparison.Foreground);
                    Assert.Equal(DataGridGridLinesVisibility.Horizontal, comparison.GridLinesVisibility);
                }
                completion.SetResult();
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }
}
