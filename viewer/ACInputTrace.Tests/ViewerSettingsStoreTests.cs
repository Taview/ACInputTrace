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

    [Fact]
    public void RestoresLegacySettingsWithoutMapOrientations()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(SettingsPath, """{"TelemetryFolder":"previous"}""");

        var settings = new ViewerSettingsStore(SettingsPath).Load().Settings;

        Assert.Equal("previous", settings.TelemetryFolder);
        Assert.Equal(0, settings.MapRotationFor("track", "layout"));
    }

    [Fact]
    public void StoresIndependentTrackLayoutAnglesAndPreservesFolder()
    {
        var store = new ViewerSettingsStore(SettingsPath);
        Assert.Null(store.Save(new("telemetry")));
        Assert.Null(store.Update(settings => settings.WithMapRotation("track", "gp", 90)));
        Assert.Null(store.Update(settings => settings.WithMapRotation("track", "short", -35)));
        Assert.Null(store.Update(settings => settings.WithMapRotation("other", "gp", 145)));
        Assert.Null(store.Update(settings => settings.WithMapRotation("TRACK", "GP", -110)));
        Assert.Null(store.Update(settings => settings with { TelemetryFolder = "new-folder" }));

        var settings = store.Load().Settings;
        Assert.Equal("new-folder", settings.TelemetryFolder);
        Assert.Equal(-110, settings.MapRotationFor("track", "gp"));
        Assert.Equal(-35, settings.MapRotationFor("track", "short"));
        Assert.Equal(145, settings.MapRotationFor("other", "gp"));
        Assert.Equal(0, settings.MapRotationFor("track", "unseen"));
        Assert.Equal(3, settings.MapOrientations!.Count);
        Assert.Single(Directory.GetFiles(directory));
    }

    [Fact]
    public void UnknownTrackAndInvalidOrientationReturnDefault()
    {
        var settings = new ViewerSettings(MapOrientations:
        [
            new("", "gp", 90),
            new("track", "gp", double.NaN),
            new("track", "short", 360)
        ]);

        Assert.Equal(0, settings.MapRotationFor("", "gp"));
        Assert.Equal(0, settings.MapRotationFor("track", "gp"));
        Assert.Equal(0, settings.MapRotationFor("track", "short"));
        Assert.Same(settings, settings.WithMapRotation("", "gp", 45));
        Assert.Same(settings, settings.WithMapRotation("track", "gp", double.NaN));
    }

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
    }
}
