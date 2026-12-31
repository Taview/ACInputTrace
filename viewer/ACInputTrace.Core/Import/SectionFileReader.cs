using System.Globalization;
using System.Text;
using ACInputTrace.Core.Model;

namespace ACInputTrace.Core.Import;

/// <summary>Reads simulator SECTION_n records without inferring names or turn numbers.</summary>
internal static class SectionFileReader
{
    public static TrackSectionMap Read(string path, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read),
            new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: true);
        var definitions = new List<SimulatorSectionDefinition>();
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int? sourceIndex = null;
        var lineNumber = 0;

        FormatException Invalid(string message) => new($"Line {lineNumber}: {message}");

        void FinishSection()
        {
            if (sourceIndex is not int index) return;
            if (!fields.TryGetValue("TEXT", out var name) || string.IsNullOrWhiteSpace(name) ||
                !TryProgress("IN", out var entry) || !TryProgress("OUT", out var exit))
                throw Invalid($"Missing or invalid IN, OUT or TEXT in SECTION_{index}.");
            definitions.Add(new(index, name, entry, exit));
            fields.Clear();
        }

        bool TryProgress(string field, out double progress)
        {
            progress = default;
            return fields.TryGetValue(field, out var value) &&
                double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out progress) &&
                double.IsFinite(progress) && progress is >= 0 and <= 1;
        }

        while (reader.ReadLine() is { } rawLine)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lineNumber++;
            var line = rawLine.Trim();
            if (line.Length == 0 || line[0] is ';' or '#') continue;
            if (line[0] == '[')
            {
                FinishSection();
                const string prefix = "[SECTION_";
                if (!line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || !line.EndsWith(']') ||
                    !int.TryParse(line.AsSpan(prefix.Length, line.Length - prefix.Length - 1),
                        NumberStyles.None, CultureInfo.InvariantCulture, out var index))
                    throw Invalid("Expected [SECTION_n].");
                sourceIndex = index;
                continue;
            }

            var separator = line.IndexOf('=');
            if (sourceIndex is null || separator <= 0)
                throw Invalid("Expected a section field.");
            var key = line[..separator].Trim();
            var value = line[(separator + 1)..].Trim();
            // Ignore additional fields, but duplicate required fields are ambiguous.
            if (key.Equals("IN", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("OUT", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("TEXT", StringComparison.OrdinalIgnoreCase))
            {
                if (!fields.TryAdd(key, value)) throw Invalid($"Duplicate {key}.");
            }
        }
        FinishSection();
        return new(definitions);
    }
}
