using System.Globalization;
using ACInputTrace.Core.Model;

namespace ACInputTrace.Core.Import;

internal sealed record SessionDescriptor(SessionIdentity Identity, double LengthMeters);
internal sealed record ResultEntry(int SessionNumber, int LapNumber, LapResult Result, int SampleCount);

internal static class RecordingReader
{
    public static List<TelemetrySample> ParseLap(string contents, int lapNumber, CancellationToken cancellationToken)
    {
        using var csv = new RecorderCsv(contents);
        var samples = new List<TelemetrySample>();
        while (csv.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (csv.Integer("lap") != lapNumber)
                throw csv.Invalid("Lap number does not match the filename.");

            var brake = csv.Number("brake");
            var throttle = csv.Number("throttle");
            var progress = csv.Number("track_position");
            var speed = csv.Number("speed");
            if (brake is < 0 or > 100 || throttle is < 0 or > 100 || progress is < 0 or > 1 || speed < 0)
                throw csv.Invalid("Input percentages, progress, or speed are outside their valid range.");

            samples.Add(new(csv.Number("time"), csv.Number("lap_time"), progress,
                new(csv.Number("x"), csv.Number("y"), csv.Number("z")),
                speed, brake, throttle, csv.Number("steering"), csv.Integer("gear"), csv.Number("rpm"),
                ReadVector(csv, "look"), ReadVector(csv, "velocity"), ReadVector(csv, "up")));
        }
        return samples;
    }

    public static List<SplinePoint> ParseTrack(string contents, CancellationToken cancellationToken)
    {
        using var csv = new RecorderCsv(contents);
        var track = new List<SplinePoint>();
        while (csv.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            track.Add(new(csv.Number("progress"), new(csv.Number("x"), csv.Number("y"), csv.Number("z")),
                csv.Number("side_x_m"), csv.Number("side_y_m")));
        }
        return track;
    }

    public static SessionDescriptor ParseDescriptor(string contents, string id)
    {
        using var csv = new RecorderCsv(contents);
        if (!csv.Read()) throw csv.Invalid("Missing session descriptor.");
        if (!DateTime.TryParseExact(csv.Text("recorded_at"), "yyyyMMdd_HHmmss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var recordedAt))
            throw csv.Invalid("Invalid recording timestamp.");
        var length = csv.Number("track_length_m");
        if (length <= 0) throw csv.Invalid("Invalid nominal track length.");
        return new(new(id, recordedAt, csv.Text("car_id"), csv.Text("track_id"), csv.Text("layout")), length);
    }

    public static List<ResultEntry> ParseResults(string contents, CancellationToken cancellationToken)
    {
        using var csv = new RecorderCsv(contents);
        var results = new List<ResultEntry>();
        while (csv.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!TimeSpan.TryParseExact(csv.Text("lap_time"), @"hh\:mm\:ss\.fff", CultureInfo.InvariantCulture, out var time))
                throw csv.Invalid("Invalid lap time.");
            results.Add(new(csv.Integer("session"), csv.Integer("lap"), new(time, csv.Flag("valid"), csv.Flag("complete")),
                csv.Integer("samples")));
        }
        return results;
    }

    private static WorldVector? ReadVector(RecorderCsv csv, string prefix)
    {
        var x = csv.OptionalNumber(prefix + "_x");
        var y = csv.OptionalNumber(prefix + "_y");
        var z = csv.OptionalNumber(prefix + "_z");
        return x.HasValue && y.HasValue && z.HasValue ? new(x.Value, y.Value, z.Value) : null;
    }
}
