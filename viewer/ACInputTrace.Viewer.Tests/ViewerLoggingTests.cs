using System.IO;
using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Configuration;
using ACInputTrace.Core.Import;
using ACInputTrace.Viewer.Presentation;
using ACInputTrace.Viewer.Services;
using Microsoft.Extensions.Logging;
using Xunit;

namespace ACInputTrace.Viewer.Tests;

public sealed class ViewerLoggingTests
{
    [Fact]
    public async Task MicrosoftLoggerWritesViewerDiagnosticsToLocalRollingFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var telemetryDirectory = Path.Combine(directory, "telemetry");
            Directory.CreateDirectory(telemetryDirectory);
            var settingsStore = new ViewerSettingsStore(Path.Combine(directory, "settings.json"));
            Assert.Null(settingsStore.Save(new ViewerSettings(telemetryDirectory)));
            var logDirectory = Path.Combine(directory, "logs");

            using (var factory = ViewerLogging.CreateFactory(logDirectory))
            {
                var logger = factory.CreateLogger<ViewerLoggingTests>();
                logger.LogDebug("Filtered debug message");
                logger.LogWarning("Import warning for {FileName}", "test.csv");
                logger.LogError(new IOException("test exception"), "Import error");

                var options = AnalysisOptions.Default;
                var import = new SessionImportViewModel(new SessionImporter(options),
                    new SessionAnalyzer(new SectionAnalyzer(options)), settingsStore,
                    new NoDialogs(), factory.CreateLogger<SessionImportViewModel>());
                await import.RestoreAsync(CancellationToken.None);
            }

            var file = Assert.Single(Directory.GetFiles(logDirectory, "viewer-*.log"));
            var log = await File.ReadAllTextAsync(file);
            Assert.Contains(typeof(ViewerLoggingTests).FullName!, log);
            Assert.Contains(typeof(SessionImportViewModel).FullName!, log);
            Assert.Contains("Import warning for test.csv", log);
            Assert.Contains("test exception", log);
            Assert.Contains("Discovered 0 sessions in", log);
            Assert.DoesNotContain("Filtered debug message", log);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private sealed class NoDialogs : IViewerDialogs
    {
        public string? SelectTelemetryFolder(string? initialFolder) => null;
        public void ShowImportDetails(string details) { }
    }
}
