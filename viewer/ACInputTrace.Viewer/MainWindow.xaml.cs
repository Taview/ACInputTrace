using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ACInputTrace.Core.Analysis;
using ACInputTrace.Viewer.Presentation;
using Microsoft.Win32;

namespace ACInputTrace.Viewer;

public partial class MainWindow : Window
{
    private readonly ViewerViewModel viewModel = new(AnalysisOptions.Default);
    private readonly CancellationTokenSource lifetime = new();
    private TimeSpan? previousFrameTime;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = viewModel;
        OverviewView.ReviewRequested += ReviewCorner;
        Map.ProgressRequested += viewModel.SeekProgress;
        Chart.ProgressRequested += viewModel.SeekProgress;
        CompositionTarget.Rendering += OnRendering;
        PreviewKeyDown += OnPreviewKeyDown;
    }

    private async void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Select the ACInputTrace telemetry folder" };
        if (dialog.ShowDialog(this) == true)
        {
            await viewModel.LoadAsync(dialog.FolderName, lifetime.Token);
            if (viewModel.HasSession) WorkspaceTabs.SelectedIndex = 0;
        }
    }

    private void ImportDetails_Click(object sender, RoutedEventArgs e) =>
        MessageBox.Show(this, string.IsNullOrEmpty(viewModel.ImportDetails) ? viewModel.ImportStatus : viewModel.ImportDetails,
            "Telemetry import", MessageBoxButton.OK, MessageBoxImage.Information);

    private void ReviewCorner(CornerReview review)
    {
        viewModel.ReviewCorner(review);
        WorkspaceTabs.SelectedIndex = 1;
        ReplayTabs.SelectedIndex = 0;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        NativeWindowTheme.ApplyDarkCaption(this);
    }

    private void Play_Click(object sender, RoutedEventArgs e) => viewModel.TogglePlayback();
    private void Restart_Click(object sender, RoutedEventArgs e) => viewModel.Seek(viewModel.RangeStartSeconds);
    private void Previous_Click(object sender, RoutedEventArgs e) => viewModel.Step(-1);
    private void Next_Click(object sender, RoutedEventArgs e) => viewModel.Step(1);
    private void Fit_Click(object sender, RoutedEventArgs e) => Map.Fit();
    private void Fastest_Click(object sender, RoutedEventArgs e) => viewModel.UseFastestSection();

    private void Peak_Click(object sender, RoutedEventArgs e)
    {
        viewModel.SeekPeak();
        FollowCheck.IsChecked = true;
        VectorsCheck.IsChecked = true;
        ZoomSlider.Value = Math.Max(ZoomSlider.Value, 3);
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (e is not RenderingEventArgs rendering) return;
        var now = rendering.RenderingTime;
        if (previousFrameTime is { } previous && now > previous)
            viewModel.Tick(now - previous);
        previousFrameTime = now;
    }

    private void WorkspaceTabs_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (ReferenceEquals(e.Source, WorkspaceTabs) && WorkspaceTabs.SelectedIndex == 0)
            viewModel.Pause();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (WorkspaceTabs.SelectedIndex != 1) return;
        if (Keyboard.FocusedElement is System.Windows.Controls.Primitives.Selector or System.Windows.Controls.Primitives.RangeBase
            or System.Windows.Controls.Primitives.ButtonBase or System.Windows.Controls.TextBox) return;
        switch (e.Key)
        {
            case Key.Space: viewModel.TogglePlayback(); break;
            case Key.Left: viewModel.Step(-1); break;
            case Key.Right: viewModel.Step(1); break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        CompositionTarget.Rendering -= OnRendering;
        OverviewView.ReviewRequested -= ReviewCorner;
        Map.ProgressRequested -= viewModel.SeekProgress;
        Chart.ProgressRequested -= viewModel.SeekProgress;
        lifetime.Cancel();
        lifetime.Dispose();
        base.OnClosed(e);
    }
}
