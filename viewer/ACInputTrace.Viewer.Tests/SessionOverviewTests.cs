using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ACInputTrace.Viewer.Views;
using ACInputTrace.Viewer.Presentation;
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
                var app = new TestApp();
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
                var delta = new TextBlock { Style = (Style)app.FindResource("DeltaReadoutText") };
                window.Content = delta;
                foreach (var (value, brush) in new (double?, string)[]
                {
                    (0.138, "DeltaLossBrush"), (-0.138, "DeltaGainBrush"), (0.0001, "TextBrush"), (null, "MutedBrush")
                })
                {
                    var readout = DeltaReadout.From(value);
                    delta.DataContext = readout;
                    // Let WPF resolve deferred style bindings on the attached control.
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    Assert.Equal(readout.Text, delta.Text);
                    Assert.Equal(app.FindResource(brush), delta.Foreground);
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

    private sealed class TestApp : App
    {
        // Processing the dispatcher must not start the real import or playback clock.
        protected override void OnStartup(StartupEventArgs e) { }
    }
}
