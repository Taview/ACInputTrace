using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Configuration;
using ACInputTrace.Core.Import;
using ACInputTrace.Core.Playback;
using ACInputTrace.Viewer.Presentation;
using ACInputTrace.Viewer.Services;
using Microsoft.Extensions.Logging;

namespace ACInputTrace.Viewer;

public partial class App : Application
{
    private readonly CancellationTokenSource lifetime = new();
    private RenderingClock? clock;
    private SessionImportViewModel? import;
    private ILoggerFactory? loggerFactory;
    private ILogger<App>? logger;

    protected override async void OnStartup(StartupEventArgs e)
    {
        var started = Stopwatch.GetTimestamp();
        var dataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ACInputTrace");
        var factory = ViewerLogging.CreateFactory(Path.Combine(dataDirectory, "logs"));
        loggerFactory = factory;
        logger = factory.CreateLogger<App>();
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        logger.LogInformation("Starting viewer {Version}", ViewerBuildInfo.FullVersion);

        base.OnStartup(e);
        var options = AnalysisOptions.Default;
        var sectionAnalyzer = new SectionAnalyzer(options);
        var settingsPath = Path.Combine(dataDirectory, "settings.json");
        var settingsStore = new ViewerSettingsStore(settingsPath);
        var importer = new SessionImporter(options);
        import = new(importer, new SessionAnalyzer(sectionAnalyzer),
            settingsStore, new ViewerDialogs(), factory.CreateLogger<SessionImportViewModel>());
        var viewer = new ViewerViewModel(import, new ReplayViewModel(new MotionAnalyzer(options), settingsStore,
            factory.CreateLogger<ReplayViewModel>()), new CornerAnalysisViewModel(sectionAnalyzer),
            new GhostReferenceSelector(new GhostCompatibility(options), importer), factory.CreateLogger<ViewerViewModel>(), lifetime.Token);
        MainWindow = new MainWindow { DataContext = viewer };
        clock = new(viewer.Replay.Tick);
        MainWindow.Show();
        await import.RestoreAsync(lifetime.Token);
        if (!lifetime.IsCancellationRequested)
            logger.LogInformation("Startup completed in {ElapsedMs:F1} ms", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e) =>
        logger?.LogCritical(e.Exception, "Unhandled exception on the UI dispatcher");

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception exception)
            logger?.LogCritical(exception, "Unhandled application exception; terminating: {IsTerminating}", e.IsTerminating);
        else
            logger?.LogCritical("Unhandled application error; terminating: {IsTerminating}", e.IsTerminating);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        clock?.Dispose();
        lifetime.Cancel();
        import?.OpenFolderCommand.Cancel();
        import?.RefreshTelemetryCommand.Cancel();
        lifetime.Dispose();
        DispatcherUnhandledException -= OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
        logger?.LogInformation("Viewer exiting with code {ExitCode}", e.ApplicationExitCode);
        loggerFactory?.Dispose();
        base.OnExit(e);
    }
}
