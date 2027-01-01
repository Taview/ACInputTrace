using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Globalization;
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
                var app = new App();
                app.InitializeComponent();
                var overview = new SessionOverview();
                var grid = Assert.IsType<CornerHeatmapGrid>(overview.FindName("HeatmapGrid"));
                Assert.True(double.IsNaN(grid.ColumnHeaderHeight));
                Assert.Equal(app.FindResource("PanelBrush"), grid.RowBackground);
                Assert.Equal(app.FindResource("BackgroundBrush"), grid.AlternatingRowBackground);

                var window = new MainWindow();
                Assert.NotNull(window.Icon);
                Assert.True(window.Icon.Width > 0 && window.Icon.Height > 0);
                var selectors = Assert.IsType<Border>(window.FindName("SessionSelectors"));
                // Exercise the inherited loading state, not just the item style. Both selector
                // containers must keep their transparent surfaces before, during and after loading.
                foreach (var enabled in new[] { true, false, true })
                {
                    selectors.SetCurrentValue(UIElement.IsEnabledProperty, enabled);
                    foreach (var name in new[] { "LapSelector", "SectionSelector" })
                    {
                        var selector = Assert.IsType<ListBox>(window.FindName(name));
                        Assert.Equal(enabled, selector.IsEnabled);
                        selector.ApplyTemplate();
                        var surface = Assert.IsType<Border>(selector.Template.FindName("ChoiceListSurface", selector));
                        Assert.Equal(Colors.Transparent, Assert.IsType<SolidColorBrush>(surface.Background).Color);
                        var scrollViewer = Assert.IsType<ScrollViewer>(selector.Template.FindName("PART_ScrollViewer", selector));
                        Assert.Equal(Colors.Transparent, Assert.IsType<SolidColorBrush>(scrollViewer.Background).Color);
                        Assert.Equal(ScrollBarVisibility.Disabled, scrollViewer.HorizontalScrollBarVisibility);
                    }
                }
                foreach (var name in new[] { "PeakComparisonGrid", "SectionComparisonGrid" })
                {
                    var comparison = Assert.IsType<DataGrid>(window.FindName(name));
                    Assert.Equal(app.FindResource("PanelBrush"), comparison.RowBackground);
                    Assert.Equal(app.FindResource("AlternateRowBrush"), comparison.AlternatingRowBackground);
                    Assert.Equal(app.FindResource("TextBrush"), comparison.Foreground);
                    Assert.Equal(DataGridGridLinesVisibility.Horizontal, comparison.GridLinesVisibility);
                }
                foreach (var (name, brush) in new (string, string)[]
                {
                    ("SelectedSpeedReadout", "AccentBrush"),
                    ("GhostSpeedReadout", "GhostBrush"),
                    ("BrakeReadout", "BrakeBrush"),
                    ("GhostBrakeReadout", "GhostBrush"),
                    ("ThrottleReadout", "ThrottleBrush"),
                    ("GhostThrottleReadout", "GhostBrush"),
                    ("SteeringReadout", "SteeringBrush"),
                    ("SideslipReadout", "SlipBrush"),
                    ("GhostSideslipReadout", "GhostBrush")
                })
                {
                    var readout = Assert.IsType<TextBlock>(window.FindName(name));
                    Assert.Equal(app.FindResource(brush), readout.Foreground);
                }

                var converter = Assert.IsType<DeltaDirectionBrushConverter>(app.FindResource("DeltaDirectionBrushConverter"));
                foreach (var (value, brush) in new (double?, string)[]
                {
                    (0.138, "DeltaLossBrush"), (-0.138, "DeltaGainBrush"), (0.0001, "TextBrush"), (null, "MutedBrush")
                })
                {
                    var readout = DeltaReadout.From(value);
                    Assert.Equal(app.FindResource(brush), converter.Convert(readout.Direction, typeof(System.Windows.Media.Brush),
                        null!, CultureInfo.InvariantCulture));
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
