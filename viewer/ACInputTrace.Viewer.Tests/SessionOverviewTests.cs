using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Globalization;
using System.Reflection;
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
                Assert.Equal("SimRace Telemetry Lab", window.Title);
                Assert.Equal(window.Title, typeof(MainWindow).Assembly.GetCustomAttribute<AssemblyProductAttribute>()?.Product);
                Assert.NotNull(window.Icon);
                Assert.True(window.Icon.Width > 0 && window.Icon.Height > 0);
                var windowSurface = Assert.IsType<Border>(window.FindName("WindowSurface"));
                Assert.Equal(app.FindResource("BackgroundBrush"), window.Background);
                Assert.Equal(window.Background, windowSurface.Background);
                var refresh = Assert.IsType<Button>(window.FindName("RefreshTelemetryButton"));
                Assert.Equal("Refresh telemetry", refresh.Content);
                Assert.Equal("Import.RefreshTelemetryCommand",
                    System.Windows.Data.BindingOperations.GetBinding(refresh, Button.CommandProperty)?.Path.Path);
                var refreshKey = Assert.Single(window.InputBindings.OfType<System.Windows.Input.KeyBinding>());
                Assert.Equal(System.Windows.Input.Key.F5, refreshKey.Key);
                Assert.Equal("Import.RefreshTelemetryCommand", System.Windows.Data.BindingOperations
                    .GetBinding(refreshKey, System.Windows.Input.InputBinding.CommandProperty)?.Path.Path);

                var selectors = Assert.IsType<Border>(window.FindName("SessionSelectors"));
                var choiceLists = new[] { "LapSelector", "SectionSelector" }
                    .Select(name => Assert.IsType<ListBox>(window.FindName(name))).ToArray();
                var panelBrush = Assert.IsType<SolidColorBrush>(app.FindResource("PanelBrush"));
                foreach (var selector in choiceLists)
                    selector.ItemsSource = new[] { new { ShortLabel = "L1", Name = "S1", Description = "" } };

                // Verify actual rendered unused space, even with items and an inherited loading lock.
                foreach (var enabled in new[] { true, false, true })
                {
                    selectors.SetCurrentValue(UIElement.IsEnabledProperty, enabled);
                    foreach (var selector in choiceLists)
                    {
                        Assert.Equal(enabled, selector.IsEnabled);
                        selector.ApplyTemplate();
                        var surface = Assert.IsType<Border>(selector.Template.FindName("ChoiceListSurface", selector));
                        Assert.Equal(panelBrush, surface.Background);
                        AssertSelectorSurfaceRendered(selector, panelBrush.Color);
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

    private static void AssertSelectorSurfaceRendered(ListBox selector, Color expected)
    {
        const int width = 400;
        const int height = 60;
        selector.Measure(new Size(width, height));
        selector.Arrange(new Rect(0, 0, width, height));
        selector.UpdateLayout();
        Assert.NotNull(selector.ItemContainerGenerator.ContainerFromIndex(0));

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(selector);
        var pixel = new byte[4];
        bitmap.CopyPixels(new Int32Rect(width - 2, height / 2, 1, 1), pixel, 4, 0);
        Assert.Equal(new[] { expected.B, expected.G, expected.R, expected.A }, pixel);
    }

}
