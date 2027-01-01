using System.IO;
using System.Windows;
using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Configuration;
using ACInputTrace.Core.Import;
using ACInputTrace.Core.Playback;
using ACInputTrace.Viewer.Presentation;
using ACInputTrace.Viewer.Services;

namespace ACInputTrace.Viewer;

public partial class App : Application
{
    private readonly CancellationTokenSource lifetime = new();
    private RenderingClock? clock;
    private SessionImportViewModel? import;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var options = AnalysisOptions.Default;
        var sectionAnalyzer = new SectionAnalyzer(options);
        var settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ACInputTrace", "settings.json");
        var settingsStore = new ViewerSettingsStore(settingsPath);
        var importer = new SessionImporter(options);
        import = new(importer, new SessionAnalyzer(sectionAnalyzer),
            settingsStore, new ViewerDialogs());
        var viewer = new ViewerViewModel(import, new ReplayViewModel(new MotionAnalyzer(options), settingsStore), new CornerAnalysisViewModel(sectionAnalyzer),
            new GhostReferenceSelector(new GhostCompatibility(options), importer), lifetime.Token);
        MainWindow = new MainWindow { DataContext = viewer };
        clock = new(viewer.Replay.Tick);
        MainWindow.Show();
        await import.RestoreAsync(lifetime.Token);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        clock?.Dispose();
        lifetime.Cancel();
        import?.OpenFolderCommand.Cancel();
        lifetime.Dispose();
        base.OnExit(e);
    }
}
