using System.Diagnostics;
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
using Microsoft.Extensions.Logging;

namespace ACInputTrace.Viewer.Presentation;

public sealed record LoadedSession(RecordingSession Session, SessionAnalysis Analysis);

/// <summary>Owns telemetry-folder selection, import progress and last-folder recovery.</summary>
public sealed class SessionImportViewModel : ObservableObject
{
    private readonly SessionImporter importer;
    private readonly SessionAnalyzer analyzer;
    private readonly ViewerSettingsStore settingsStore;
    private readonly IViewerDialogs dialogs;
    private readonly ILogger<SessionImportViewModel> logger;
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
        ViewerSettingsStore settingsStore, IViewerDialogs dialogs, ILogger<SessionImportViewModel> logger)
    {
        this.importer = importer;
        this.analyzer = analyzer;
        this.settingsStore = settingsStore;
        this.dialogs = dialogs;
        this.logger = logger;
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
            logger.LogWarning("Could not read viewer settings: {Error}", error);
            Status = UiText.SettingsReadFailed;
            Details = error;
            return;
        }
        if (string.IsNullOrWhiteSpace(settings.TelemetryFolder)) return;
        if (!Directory.Exists(settings.TelemetryFolder))
        {
            logger.LogWarning("Saved telemetry folder is unavailable: {Folder}", settings.TelemetryFolder);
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
        if (settingsError is not null)
            logger.LogWarning("Could not save telemetry folder setting: {Error}", settingsError);
        await LoadAsync(folder, settingsError, cancellationToken);
    }

    private async Task LoadAsync(string folder, string? settingsError, CancellationToken cancellationToken)
    {
        if (IsBusy) return;
        BeginLoading(UiText.ReadingCatalog);
        var started = Stopwatch.GetTimestamp();
        logger.LogInformation("Discovering telemetry sessions in {Folder}", folder);
        SessionCatalog? catalog = null;
        try
        {
            catalog = await importer.DiscoverFolderAsync(folder, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            catalogIssues = catalog.Issues;
            sessionIssues = [];
            ghostIssues = [];
            sessionCount = catalog.Sessions.Count;
            logger.LogInformation("Discovered {SessionCount} sessions in {ElapsedMs:F1} ms; {IssueCount} issues",
                sessionCount, Stopwatch.GetElapsedTime(started).TotalMilliseconds, catalogIssues.Count);
            LogIssues("Catalog", catalogIssues);
            settingsWriteError = settingsError;
            RefreshStatus();
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation("Telemetry discovery cancelled");
            catalog = null;
            Status = UiText.ImportCancelled;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            logger.LogError(exception, "Failed to discover telemetry sessions in {Folder}", folder);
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
        var started = Stopwatch.GetTimestamp();
        logger.LogInformation("Loading session {SessionId}", entry.Identity.Id);
        try
        {
            var loaded = await importer.LoadSessionAsync(entry, cancellationToken);
            sessionIssues = loaded.Issues;
            LogIssues("Session", sessionIssues);
            ghostIssues = [];
            if (loaded.Session is not { } session)
            {
                logger.LogWarning("Session {SessionId} could not be loaded", entry.Identity.Id);
                RefreshStatus();
                Status += " · " + UiText.SessionUnavailable;
                return null;
            }
            logger.LogInformation("Loaded session {SessionId}: {LapCount} laps, {SectionCount} sections in {ElapsedMs:F1} ms",
                entry.Identity.Id, session.Laps.Count, session.Sections.Count(section => section.Number != 0),
                Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            // Analysis is CPU-bound, unlike the already completed asynchronous file reads.
            var analysisStarted = Stopwatch.GetTimestamp();
            var analysis = await Task.Run(() => analyzer.Analyze(session, cancellationToken), cancellationToken);
            logger.LogInformation("Analyzed session {SessionId} in {ElapsedMs:F1} ms",
                entry.Identity.Id, Stopwatch.GetElapsedTime(analysisStarted).TotalMilliseconds);
            RefreshStatus();
            return new(session, analysis);
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation("Session {SessionId} loading cancelled", entry.Identity.Id);
            Status = UiText.ImportCancelled;
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            logger.LogError(exception, "Failed to load or analyze session {SessionId}", entry.Identity.Id);
            Status = UiText.ImportFailed;
            Details = exception.Message;
            return null;
        }
        finally { IsBusy = false; }
    }

    public async Task<GhostReference?> LoadGhostAsync(Func<Task<GhostLoadResult>> load)
    {
        BeginLoading(UiText.ReadingGhost);
        var started = Stopwatch.GetTimestamp();
        try
        {
            var result = await load();
            ghostIssues = result.Issues;
            LogIssues("Reference", ghostIssues);
            logger.LogInformation("Reference lookup completed in {ElapsedMs:F1} ms; found: {ReferenceFound}; {IssueCount} issues",
                Stopwatch.GetElapsedTime(started).TotalMilliseconds, result.Reference is not null, ghostIssues.Count);
            RefreshStatus();
            return result.Reference;
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation("Reference lookup cancelled");
            Status = UiText.ImportCancelled;
            return null;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Reference lookup failed");
            throw;
        }
        finally { IsBusy = false; }
    }

    public void ClearGhostIssues()
    {
        ghostIssues = [];
        RefreshStatus();
    }

    private void LogIssues(string stage, IReadOnlyList<ImportIssue> issues)
    {
        foreach (var issue in issues)
            logger.LogWarning("{Stage} import issue in {FileName}: {Issue}", stage, issue.FileName, issue.Message);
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
