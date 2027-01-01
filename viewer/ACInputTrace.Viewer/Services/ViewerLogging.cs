using System.IO;
using Microsoft.Extensions.Logging;
using Serilog;

namespace ACInputTrace.Viewer.Services;

/// <summary>Configures the Serilog provider for the viewer's Microsoft logging factory.</summary>
public static class ViewerLogging
{
    private const int RetainedFiles = 14;
    private const long MaximumFileBytes = 10 * 1024 * 1024;

    public static ILoggerFactory CreateFactory(string logDirectory)
    {
        var providerLogger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .Enrich.FromLogContext()
            .WriteTo.File(Path.Combine(logDirectory, "viewer-.log"),
                rollingInterval: RollingInterval.Day,
                fileSizeLimitBytes: MaximumFileBytes,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: RetainedFiles,
                shared: true,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] [{SourceContext}] {Message:lj}{NewLine}{Exception}")
            .CreateLogger();
        return LoggerFactory.Create(builder => builder
            .SetMinimumLevel(LogLevel.Information)
            .AddSerilog(providerLogger, dispose: true));
    }
}
