using ACInputTrace.Viewer.Views;
using Xunit;

namespace ACInputTrace.Viewer.Tests;

public sealed class SessionOverviewTests
{
    [Fact]
    public Task HeatmapLoadsWithAutomaticHeaderHeight()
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
