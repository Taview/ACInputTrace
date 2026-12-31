using System.Globalization;
using System.Text.RegularExpressions;
using ACInputTrace.Core.Analysis;
using ACInputTrace.Core.Model;

namespace ACInputTrace.Core.Import;

public sealed record ImportIssue(string FileName, string Message);
public sealed record ImportResult(IReadOnlyList<RecordingSession> Sessions, IReadOnlyList<ImportIssue> Issues);

/// <summary>Groups recorder files by the exact session prefix and reports incomplete or malformed groups.</summary>
public sealed partial class SessionImporter(AnalysisOptions options)
{
    [GeneratedRegex(@"^(?<prefix>.+)_s(?<session>\d+)_lap_(?<lap>\d+)\.csv$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LapFilePattern();

    [GeneratedRegex(@"^track_geometry_(?<track>.+)_(?<layout>layout_.+|default)_\d{8}_\d{6}\.csv$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LegacyTrackPattern();

    public ImportResult LoadFolder(string folder, CancellationToken cancellationToken = default)
    {
        var files = Directory.EnumerateFiles(folder, "*.csv").Order(StringComparer.OrdinalIgnoreCase).ToArray();
        var byName = files.Concat(Directory.EnumerateFiles(folder, "*_track_sections.ini"))
            .ToDictionary(path => Path.GetFileName(path)!, StringComparer.OrdinalIgnoreCase);
        var groups = files.Select(path => (Path: path, Match: LapFilePattern().Match(Path.GetFileName(path))))
            .Where(item => item.Match.Success)
            .GroupBy(item => $"{item.Match.Groups["prefix"].Value}_s{item.Match.Groups["session"].Value}",
                StringComparer.OrdinalIgnoreCase);
        var sessions = new List<RecordingSession>();
        var issues = new List<ImportIssue>();
        foreach (var group in groups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var match = group.First().Match;
                var prefix = match.Groups["prefix"].Value;
                var sessionNumber = int.Parse(match.Groups["session"].Value, CultureInfo.InvariantCulture);
                var descriptorPath = byName.GetValueOrDefault(group.Key + "_session.csv");
                var descriptor = descriptorPath is null ? null : RecordingReader.ReadDescriptor(descriptorPath, group.Key);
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
                var track = new TrackGeometry(RecordingReader.ReadTrack(geometryPath, cancellationToken), descriptor?.LengthMeters);
                var resultsPath = byName.GetValueOrDefault(prefix + "_results.csv");
                var results = new Dictionary<int, ResultEntry>();
                if (resultsPath is not null)
                {
                    try
                    {
                        foreach (var result in RecordingReader.ReadResults(resultsPath, cancellationToken).Where(result => result.SessionNumber == sessionNumber))
                            results[result.LapNumber] = result;
                    }
                    catch (Exception exception) when (IsInputError(exception))
                    {
                        issues.Add(new(Path.GetFileName(resultsPath), exception.Message));
                    }
                }

                var laps = new List<TelemetryLap>();
                foreach (var item in group)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        var lapNumber = int.Parse(item.Match.Groups["lap"].Value, CultureInfo.InvariantCulture);
                        var samples = RecordingReader.ReadLap(item.Path, lapNumber, cancellationToken);
                        if (samples.Count < 2) throw new FormatException("Fewer than two samples.");
                        var result = results.GetValueOrDefault(lapNumber);
                        if (result is not null && result.SampleCount != samples.Count)
                        {
                            issues.Add(new(Path.GetFileName(item.Path), "Result sample count differs; validity and completeness are unknown."));
                            result = null;
                        }
                        var elapsed = Math.Max(0, samples[^1].TimeSeconds - samples[0].TimeSeconds);
                        laps.Add(new(lapNumber, samples, result?.Result ?? new(TimeSpan.FromSeconds(elapsed), null, false), options));
                    }
                    catch (Exception exception) when (IsInputError(exception))
                    {
                        issues.Add(new(Path.GetFileName(item.Path), exception.Message));
                    }
                }

                if (laps.Count == 0) continue;
                var candidates = new CornerDetector(options).Detect(track);
                TrackSectionMap? simulatorSections = null;
                var sectionsPath = byName.GetValueOrDefault(group.Key + "_track_sections.ini");
                if (sectionsPath is not null)
                {
                    try
                    {
                        simulatorSections = SectionFileReader.Read(sectionsPath, cancellationToken);
                    }
                    catch (Exception exception) when (IsInputError(exception))
                    {
                        issues.Add(new(Path.GetFileName(sectionsPath), exception.Message));
                    }
                }
                sessions.Add(new(identity, track, geometrySource, Array.AsReadOnly(laps.OrderBy(lap => lap.Number).ToArray()), SectionCatalog.Create(simulatorSections, candidates))
                {
                    SimulatorSections = simulatorSections
                });
            }
            catch (Exception exception) when (IsInputError(exception))
            {
                issues.Add(new(group.Key, exception.Message));
            }
        }
        return new(Array.AsReadOnly(sessions.OrderByDescending(session => session.Identity.RecordedAt)
            .ThenByDescending(session => session.Identity.Id, StringComparer.Ordinal).ToArray()), issues.AsReadOnly());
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
