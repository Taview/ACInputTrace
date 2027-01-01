using System.IO;
using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Configuration;
using ACInputTrace.Core.Import;
using ACInputTrace.Core.Model;
using ACInputTrace.Core.Playback;
using ACInputTrace.Viewer.Resources;
using ACInputTrace.Viewer.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ACInputTrace.Viewer.Presentation;

public sealed record LoadedSession(RecordingSession Session, SessionAnalysis Analysis);

/// <summary>Owns telemetry-folder selection, import progress and last-folder recovery.</summary>
public sealed class SessionImportViewModel : ObservableObject
{
    private readonly SessionImporter importer;
    private readonly SessionAnalyzer analyzer;
    private readonly ViewerSettingsStore settingsStore;
    private readonly IViewerDialogs dialogs;
    private ViewerSettings settings = new();
    private bool isBusy;
    private IReadOnlyList<ImportIssue> catalogIssues = [];
    private IReadOnlyList<ImportIssue> sessionIssues = [];
    private IReadOnlyList<ImportIssue> ghostIssues = [];
    private int sessionCount;
    private string? settingsWriteError;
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
    public event Func<SessionCatalog, Task>? Completed;

    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (!SetProperty(ref isBusy, value)) return;
            OnPropertyChanged(nameof(CanSelect));
            OpenFolderCommand.NotifyCanExecuteChanged();
        }
    }
    public bool CanSelect => !IsBusy;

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
        if (IsBusy) return;
        BeginLoading(UiText.ReadingCatalog);
        SessionCatalog? catalog = null;
        try
        {
            catalog = await Task.Run(() => importer.DiscoverFolder(folder, cancellationToken), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            catalogIssues = catalog.Issues;
            sessionIssues = [];
            ghostIssues = [];
            sessionCount = catalog.Sessions.Count;
            settingsWriteError = settingsError;
            RefreshStatus();
        }
        catch (OperationCanceledException) { catalog = null; Status = UiText.ImportCancelled; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            catalog = null;
            Status = UiText.ImportFailed;
            Details = exception.Message;
        }
        finally { IsBusy = false; }

        if (catalog is not null && Completed is { } completed)
            await completed(catalog);
    }

    public async Task<LoadedSession?> LoadSessionAsync(SessionCatalogEntry entry, CancellationToken cancellationToken = default)
    {
        BeginLoading(UiText.ReadingTelemetry);
        try
        {
            var loaded = await Task.Run(() =>
            {
                var result = importer.LoadSession(entry, cancellationToken);
                return (Result: result, Analysis: result.Session is { } session
                    ? analyzer.Analyze(session, cancellationToken) : null);
            }, cancellationToken);
            sessionIssues = loaded.Result.Issues;
            ghostIssues = [];
            RefreshStatus();
            if (loaded.Result.Session is null || loaded.Analysis is null)
            {
                Status += " · " + UiText.SessionUnavailable;
                return null;
            }
            return new(loaded.Result.Session, loaded.Analysis);
        }
        catch (OperationCanceledException) { Status = UiText.ImportCancelled; return null; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Status = UiText.ImportFailed;
            Details = exception.Message;
            return null;
        }
        finally { IsBusy = false; }
    }

    public async Task<GhostReference?> LoadGhostAsync(Func<GhostLoadResult> load)
    {
        BeginLoading(UiText.ReadingGhost);
        try
        {
            var result = await Task.Run(load);
            ghostIssues = result.Issues;
            RefreshStatus();
            return result.Reference;
        }
        catch (OperationCanceledException) { Status = UiText.ImportCancelled; return null; }
        finally { IsBusy = false; }
    }

    public void ClearGhostIssues()
    {
        ghostIssues = [];
        RefreshStatus();
    }

    private void BeginLoading(string message)
    {
        IsBusy = true;
        Loading?.Invoke();
        Status = message;
    }

    private void RefreshStatus()
    {
        var issues = catalogIssues.Concat(sessionIssues).Concat(ghostIssues).ToArray();
        Status = string.Format(UiText.ImportSummary, sessionCount, issues.Length);
        Details = string.Join(Environment.NewLine, issues.Select(issue => $"{issue.FileName}: {issue.Message}"));
        if (sessionCount == 0 && issues.Length == 0)
            Details = UiText.NoRecorderFiles;
        if (settingsWriteError is not null)
        {
            Status += " · " + UiText.SettingsWriteFailed;
            Details = string.Join(Environment.NewLine, new[] { Details, UiText.SettingsWriteFailed, settingsWriteError }
                .Where(line => !string.IsNullOrEmpty(line)));
        }
    }
}
