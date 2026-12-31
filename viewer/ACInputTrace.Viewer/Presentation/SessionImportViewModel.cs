using System.IO;
using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Configuration;
using ACInputTrace.Core.Import;
using ACInputTrace.Core.Model;
using ACInputTrace.Viewer.Resources;
using ACInputTrace.Viewer.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ACInputTrace.Viewer.Presentation;

public sealed record LoadedSessions(ImportResult Result, IReadOnlyDictionary<RecordingSession, SessionAnalysis> Analyses);

/// <summary>Owns telemetry-folder selection, import progress and last-folder recovery.</summary>
public sealed class SessionImportViewModel : ObservableObject
{
    private readonly SessionImporter importer;
    private readonly SessionAnalyzer analyzer;
    private readonly ViewerSettingsStore settingsStore;
    private readonly IViewerDialogs dialogs;
    private ViewerSettings settings = new();
    private bool isBusy;
    private string status = UiText.OpenFolderPrompt;
    private string details = "";

    public SessionImportViewModel(SessionImporter importer, SessionAnalyzer analyzer,
        ViewerSettingsStore settingsStore, IViewerDialogs dialogs)
    {
        this.importer = importer;
        this.analyzer = analyzer;
        this.settingsStore = settingsStore;
        this.dialogs = dialogs;
        OpenFolderCommand = new AsyncRelayCommand(OpenFolderAsync, () => !isBusy);
        ShowDetailsCommand = new RelayCommand(() => dialogs.ShowImportDetails(
            string.IsNullOrEmpty(Details) ? Status : Details));
    }

    public IAsyncRelayCommand OpenFolderCommand { get; }
    public IRelayCommand ShowDetailsCommand { get; }
    public event Action? Loading;
    public event Action<LoadedSessions?>? Completed;

    public string Status { get => status; private set => SetProperty(ref status, value); }
    public string Details { get => details; private set => SetProperty(ref details, value); }

    public async Task RestoreAsync(CancellationToken cancellationToken)
    {
        var result = settingsStore.Load();
        settings = result.Settings;
        if (result.Error is { } error)
        {
            Status = UiText.SettingsReadFailed;
            Details = error;
            return;
        }
        if (string.IsNullOrWhiteSpace(settings.TelemetryFolder)) return;
        if (!Directory.Exists(settings.TelemetryFolder))
        {
            Status = UiText.SavedFolderUnavailable;
            Details = settings.TelemetryFolder;
            return;
        }
        await LoadAsync(settings.TelemetryFolder, null, cancellationToken);
    }

    private async Task OpenFolderAsync(CancellationToken cancellationToken)
    {
        if (dialogs.SelectTelemetryFolder(settings.TelemetryFolder) is not { } folder) return;
        settings = settings with { TelemetryFolder = folder };
        var settingsError = settingsStore.Update(current => current with { TelemetryFolder = folder });
        await LoadAsync(folder, settingsError, cancellationToken);
    }

    private async Task LoadAsync(string folder, string? settingsError, CancellationToken cancellationToken)
    {
        if (isBusy) return;
        isBusy = true;
        OpenFolderCommand.NotifyCanExecuteChanged();
        Loading?.Invoke();
        Status = UiText.ReadingTelemetry;
        Details = "";
        LoadedSessions? loaded = null;
        try
        {
            loaded = await Task.Run(() =>
            {
                var imported = importer.LoadFolder(folder, cancellationToken);
                var reports = imported.Sessions.ToDictionary(recording => recording,
                    recording => analyzer.Analyze(recording, cancellationToken));
                return new LoadedSessions(imported, reports);
            }, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            Status = string.Format(UiText.ImportSummary, loaded.Result.Sessions.Count, loaded.Result.Issues.Count);
            Details = string.Join(Environment.NewLine, loaded.Result.Issues.Select(issue => $"{issue.FileName}: {issue.Message}"));
            if (loaded.Result.Sessions.Count == 0 && loaded.Result.Issues.Count == 0)
                Details = UiText.NoRecorderFiles;
        }
        catch (OperationCanceledException) { loaded = null; Status = UiText.ImportCancelled; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Status = UiText.ImportFailed;
            Details = exception.Message;
        }
        finally
        {
            if (settingsError is not null)
            {
                Status += " · " + UiText.SettingsWriteFailed;
                Details = string.Join(Environment.NewLine, new[] { Details, UiText.SettingsWriteFailed, settingsError }
                    .Where(line => !string.IsNullOrEmpty(line)));
            }
            isBusy = false;
            OpenFolderCommand.NotifyCanExecuteChanged();
        }
        if (!cancellationToken.IsCancellationRequested)
            Completed?.Invoke(loaded);
    }
}
