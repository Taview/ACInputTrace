using System.Text.Json;

namespace ACInputTrace.Core.Configuration;

public sealed record SavedMapOrientation(string TrackId, string Layout, double RotationDegrees);

public sealed record ViewerSettings(string? TelemetryFolder = null,
    IReadOnlyList<SavedMapOrientation>? MapOrientations = null)
{
    public double MapRotationFor(string trackId, string layout)
    {
        if (string.IsNullOrWhiteSpace(trackId)) return 0;
        var saved = MapOrientations?.LastOrDefault(orientation => Matches(orientation, trackId, layout));
        return saved is { } && double.IsFinite(saved.RotationDegrees) &&
            saved.RotationDegrees is >= -180 and <= 180 ? saved.RotationDegrees : 0;
    }

    public ViewerSettings WithMapRotation(string trackId, string layout, double rotationDegrees)
    {
        if (string.IsNullOrWhiteSpace(trackId) || !double.IsFinite(rotationDegrees) ||
            rotationDegrees is < -180 or > 180) return this;
        return this with
        {
            MapOrientations = (MapOrientations ?? [])
                .Where(orientation => !Matches(orientation, trackId, layout))
                .Append(new SavedMapOrientation(trackId, layout, rotationDegrees)).ToArray()
        };
    }

    private static bool Matches(SavedMapOrientation? orientation, string trackId, string layout) =>
        orientation is not null &&
        string.Equals(orientation.TrackId, trackId, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(orientation.Layout, layout, StringComparison.OrdinalIgnoreCase);
}

public sealed record SettingsReadResult(ViewerSettings Settings, string? Error);

/// <summary>Persists per-user viewer preferences without depending on WPF.</summary>
public sealed class ViewerSettingsStore(string filePath)
{
    public SettingsReadResult Load()
    {
        try
        {
            using var stream = File.OpenRead(filePath);
            var settings = JsonSerializer.Deserialize<ViewerSettings>(stream);
            return new(settings ?? new(), null);
        }
        catch (FileNotFoundException) { return new(new(), null); }
        catch (DirectoryNotFoundException) { return new(new(), null); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new(new(), exception.Message);
        }
    }

    /// <summary>Updates one preference while preserving the other stored preferences.</summary>
    public string? Update(Func<ViewerSettings, ViewerSettings> change) =>
        Save(change(Load().Settings));

    /// <summary>Replaces the settings only after the new file is fully written.</summary>
    public string? Save(ViewerSettings settings)
    {
        var temporaryPath = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(filePath))!);
            using (var stream = File.Create(temporaryPath))
                JsonSerializer.Serialize(stream, settings);
            File.Move(temporaryPath, filePath, overwrite: true);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return exception.Message;
        }
        finally
        {
            try { File.Delete(temporaryPath); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        }
    }
}
