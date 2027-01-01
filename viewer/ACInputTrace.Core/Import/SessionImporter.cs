using System.Globalization;
using System.Text.RegularExpressions;
using System.Text;
using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;

namespace ACInputTrace.Core.Import;

public sealed record ImportIssue(string FileName, string Message);
public sealed record LapCatalogEntry(int Number, string Path, LapResult? Result, int? SampleCount);
public sealed record SessionCatalogEntry(SessionIdentity Identity, string GeometryPath,
    TrackGeometrySource GeometrySource, double? NominalLengthMeters, string? SectionsPath,
    IReadOnlyList<LapCatalogEntry> Laps);
public sealed record SessionCatalog(IReadOnlyList<SessionCatalogEntry> Sessions, IReadOnlyList<ImportIssue> Issues);
public sealed record SessionLoadResult(RecordingSession? Session, IReadOnlyList<ImportIssue> Issues);

/// <summary>Groups recorder files by the exact session prefix and reports incomplete or malformed groups.</summary>
public sealed partial class SessionImporter(AnalysisOptions options)
{
    [GeneratedRegex(@"^(?<prefix>.+)_s(?<session>\d+)_lap_(?<lap>\d+)\.csv$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LapFilePattern();

    [GeneratedRegex(@"^track_geometry_(?<track>.+)_(?<layout>layout_.+|default)_\d{8}_\d{6}\.csv$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LegacyTrackPattern();

    public async Task<SessionCatalog> DiscoverFolderAsync(string folder, CancellationToken cancellationToken = default)
    {
        // .NET directory enumeration is synchronous; keep this small operation off the UI thread.
        var (files, byName) = await Task.Run(() =>
        {
            var csvFiles = Directory.EnumerateFiles(folder, "*.csv").Order(StringComparer.OrdinalIgnoreCase).ToArray();
            var names = csvFiles.Concat(Directory.EnumerateFiles(folder, "*_track_sections.ini"))
                .ToDictionary(path => Path.GetFileName(path)!, StringComparer.OrdinalIgnoreCase);
            return (csvFiles, names);
        }, cancellationToken).ConfigureAwait(false);
        var groups = files.Select(path => (Path: path, Match: LapFilePattern().Match(Path.GetFileName(path))))
            .Where(item => item.Match.Success)
            .GroupBy(item => $"{item.Match.Groups["prefix"].Value}_s{item.Match.Groups["session"].Value}",
                StringComparer.OrdinalIgnoreCase);
        var sessions = new List<SessionCatalogEntry>();
        var issues = new List<ImportIssue>();
        var resultFiles = new Dictionary<string, Dictionary<(int Session, int Lap), ResultEntry>>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in groups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var match = group.First().Match;
                var prefix = match.Groups["prefix"].Value;
                var sessionNumber = int.Parse(match.Groups["session"].Value, CultureInfo.InvariantCulture);
                var descriptorPath = byName.GetValueOrDefault(group.Key + "_session.csv");
                var descriptor = descriptorPath is null ? null : await ReadAndParseAsync(descriptorPath,
                    contents => RecordingReader.ParseDescriptor(contents, group.Key), cancellationToken).ConfigureAwait(false);
                var geometryPath = byName.GetValueOrDefault(group.Key + "_track_geometry.csv");
                var geometrySource = TrackGeometrySource.SessionMatched;
                if (geometryPath is null)
                {
                    geometryPath = FindLegacyGeometry(files, prefix, descriptor?.Identity);
                    geometrySource = TrackGeometrySource.LegacyManual;
                }
                if (geometryPath is null)
                {
                    issues.Add(new(group.Key, "No unambiguous matching track geometry."));
                    continue;
                }

                var identity = descriptor?.Identity ?? LegacyIdentity(group.Key, prefix, geometryPath);
                var resultsPath = byName.GetValueOrDefault(prefix + "_results.csv");
                if (resultsPath is not null && !resultFiles.ContainsKey(resultsPath))
                {
                    try
                    {
                        resultFiles[resultsPath] = await ReadAndParseAsync(resultsPath, contents =>
                        {
                            var indexed = new Dictionary<(int Session, int Lap), ResultEntry>();
                            foreach (var result in RecordingReader.ParseResults(contents, cancellationToken))
                                indexed[(result.SessionNumber, result.LapNumber)] = result;
                            return indexed;
                        }, cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception exception) when (IsInputError(exception))
                    {
                        issues.Add(new(Path.GetFileName(resultsPath), exception.Message));
                        resultFiles[resultsPath] = new();
                    }
                }
                var laps = new List<LapCatalogEntry>();
                foreach (var item in group)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        var number = int.Parse(item.Match.Groups["lap"].Value, CultureInfo.InvariantCulture);
                        var result = resultsPath is null ? null : resultFiles[resultsPath].GetValueOrDefault((sessionNumber, number));
                        laps.Add(new(number, item.Path, result?.Result, result?.SampleCount));
                    }
                    catch (Exception exception) when (IsInputError(exception))
                    {
                        issues.Add(new(Path.GetFileName(item.Path), exception.Message));
                    }
                }
                if (laps.Count != 0)
                    sessions.Add(new(identity, geometryPath, geometrySource, descriptor?.LengthMeters,
                        byName.GetValueOrDefault(group.Key + "_track_sections.ini"), laps.OrderBy(lap => lap.Number).ToArray()));
            }
            catch (Exception exception) when (IsInputError(exception))
            {
                issues.Add(new(group.Key, exception.Message));
            }
        }
        return new(Array.AsReadOnly(sessions.OrderByDescending(session => session.Identity.RecordedAt)
            .ThenByDescending(session => session.Identity.Id, StringComparer.Ordinal).ToArray()), issues.AsReadOnly());
    }

    /// <summary>Materializes exactly one session using the same import rules for selected and reference sessions.</summary>
    public async Task<SessionLoadResult> LoadSessionAsync(SessionCatalogEntry entry, CancellationToken cancellationToken = default)
    {
        var issues = new List<ImportIssue>();
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var track = await ReadAndParseAsync(entry.GeometryPath, contents =>
                new TrackGeometry(RecordingReader.ParseTrack(contents, cancellationToken), entry.NominalLengthMeters),
                cancellationToken).ConfigureAwait(false);
            var laps = new List<TelemetryLap>();
            foreach (var file in entry.Laps)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var lap = await ReadAndParseAsync(file.Path,
                        contents => ParseLap(file, contents, issues, cancellationToken), cancellationToken).ConfigureAwait(false);
                    laps.Add(lap);
                }
                catch (Exception exception) when (IsInputError(exception))
                {
                    issues.Add(new(Path.GetFileName(file.Path), exception.Message));
                }
            }

            if (laps.Count == 0) return new(null, issues.AsReadOnly());
            TrackSectionMap? simulatorSections = null;
            if (entry.SectionsPath is { } path)
            {
                try
                {
                    simulatorSections = await ReadAndParseAsync(path,
                        contents => SectionFileReader.Parse(contents, cancellationToken),
                        cancellationToken, new UTF8Encoding(false, true), FileShare.Read).ConfigureAwait(false);
                }
                catch (Exception exception) when (IsInputError(exception))
                {
                    issues.Add(new(Path.GetFileName(path), exception.Message));
                }
            }
            return await Task.Run(() =>
            {
                var candidates = new CornerDetector(options).Detect(track);
                var sections = SectionCatalog.Create(simulatorSections, candidates);
                return new SessionLoadResult(new(entry.Identity, track, entry.GeometrySource, laps.AsReadOnly(), sections)
                {
                    SimulatorSections = simulatorSections
                }, issues.AsReadOnly());
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (IsInputError(exception))
        {
            issues.Add(new(entry.Identity.Id, exception.Message));
            return new(null, issues.AsReadOnly());
        }
    }

    private TelemetryLap ParseLap(LapCatalogEntry file, string contents, List<ImportIssue> issues,
        CancellationToken cancellationToken)
    {
        var samples = RecordingReader.ParseLap(contents, file.Number, cancellationToken);
        if (samples.Count < 2) throw new FormatException("Fewer than two samples.");
        var result = file.Result;
        if (file.SampleCount is { } count && count != samples.Count)
        {
            issues.Add(new(Path.GetFileName(file.Path), "Result sample count differs; validity and completeness are unknown."));
            result = null;
        }
        var elapsed = Math.Max(0, samples[^1].TimeSeconds - samples[0].TimeSeconds);
        return new(file.Number, samples, result ?? new(TimeSpan.FromSeconds(elapsed), null, false), options);
    }

    private static async Task<T> ReadAndParseAsync<T>(string path, Func<string, T> parse,
        CancellationToken cancellationToken, Encoding? encoding = null, FileShare share = FileShare.ReadWrite)
    {
        // Read a single file, then parse only its contents on a worker. No worker blocks on file reads,
        // and the unparsed text does not accumulate for the entire session.
        var contents = await RecordingFile.ReadTextAsync(path, cancellationToken, encoding, share).ConfigureAwait(false);
        return await Task.Run(() => parse(contents), cancellationToken).ConfigureAwait(false);
    }

    private static bool IsInputError(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or FormatException or ArgumentException or OverflowException;

    private static SessionIdentity LegacyIdentity(string id, string prefix, string geometryPath)
    {
        const int timestampLength = 15;
        DateTime? timestamp = prefix.Length >= timestampLength &&
            DateTime.TryParseExact(prefix[..timestampLength], "yyyyMMdd_HHmmss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date) ? date : null;
        var unknown = new SessionIdentity(id, timestamp, "", "", "");
        var match = LegacyTrackPattern().Match(Path.GetFileName(geometryPath));
        if (timestamp is null || !match.Success || prefix.Length <= timestampLength ||
            prefix[timestampLength] != '_')
            return unknown;

        // The unambiguous manual geometry match identifies the track suffix.
        // Keep underscores in the car identifier rather than splitting on them.
        var trackId = match.Groups["track"].Value;
        var suffix = "_" + trackId;
        if (!prefix.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ||
            prefix.Length <= timestampLength + 1 + suffix.Length)
            return unknown;

        var carId = prefix[(timestampLength + 1)..^suffix.Length];
        var layout = match.Groups["layout"].Value;
        return new(id, timestamp, carId, trackId,
            string.Equals(layout, "default", StringComparison.OrdinalIgnoreCase) ? "" : layout);
    }

    private static string? FindLegacyGeometry(IEnumerable<string> files, string prefix, SessionIdentity? identity)
    {
        var candidates = files.Where(path =>
        {
            var match = LegacyTrackPattern().Match(Path.GetFileName(path));
            if (!match.Success) return false;
            var track = match.Groups["track"].Value;
            return identity is null
                ? prefix.EndsWith("_" + track, StringComparison.OrdinalIgnoreCase)
                : string.Equals(track, identity.TrackId, StringComparison.OrdinalIgnoreCase) &&
                  string.Equals(match.Groups["layout"].Value, string.IsNullOrEmpty(identity.Layout) ? "default" : identity.Layout,
                      StringComparison.OrdinalIgnoreCase);
        }).Take(2).ToArray();
        return candidates.Length == 1 ? candidates[0] : null;
    }
}
