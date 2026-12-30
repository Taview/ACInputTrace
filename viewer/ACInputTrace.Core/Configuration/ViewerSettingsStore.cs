using System.Text.Json;

namespace ACInputTrace.Core.Configuration;

public sealed record ViewerSettings(string? TelemetryFolder = null);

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
