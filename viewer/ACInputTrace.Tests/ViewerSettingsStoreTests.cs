using ACInputTrace.Core.Configuration;
using Xunit;

namespace ACInputTrace.Tests;

public sealed class ViewerSettingsStoreTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "ACInputTrace-tests", Guid.NewGuid().ToString("N"));
    private string SettingsPath => Path.Combine(directory, "settings.json");

    [Fact]
    public void MissingFileReturnsDefaults()
    {
        var result = new ViewerSettingsStore(SettingsPath).Load();

        Assert.Null(result.Settings.TelemetryFolder);
        Assert.Null(result.Error);
    }

    [Fact]
    public void SavesAndRestoresLastSelectedFolder()
    {
        var folder = Path.Combine(directory, "telemetry");
        Assert.Null(new ViewerSettingsStore(SettingsPath).Save(new(folder)));

        var result = new ViewerSettingsStore(SettingsPath).Load();
        Assert.Equal(folder, result.Settings.TelemetryFolder);
        Assert.Null(result.Error);
    }

    [Fact]
    public void ReplacesPreviousFolderWithoutLeavingTemporaryFiles()
    {
        var store = new ViewerSettingsStore(SettingsPath);
        Assert.Null(store.Save(new("previous")));
        Assert.Null(store.Save(new("current")));

        Assert.Equal("current", store.Load().Settings.TelemetryFolder);
        Assert.Single(Directory.GetFiles(directory));
    }

    [Fact]
    public void MalformedSettingsDoNotPreventStartup()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(SettingsPath, "{ malformed");

        var result = new ViewerSettingsStore(SettingsPath).Load();
        Assert.Null(result.Settings.TelemetryFolder);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public void UnwritableSettingsLocationReturnsError()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(SettingsPath, "not a directory");
        var store = new ViewerSettingsStore(Path.Combine(SettingsPath, "settings.json"));

        Assert.NotNull(store.Save(new("telemetry")));
        Assert.Equal("not a directory", File.ReadAllText(SettingsPath));
    }

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
    }
}
