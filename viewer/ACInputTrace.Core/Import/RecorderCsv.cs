using System.Globalization;

namespace ACInputTrace.Core.Import;

/// <summary>Parses the recorder's unquoted, invariant-culture CSV contract from in-memory text.</summary>
internal sealed class RecorderCsv : IDisposable
{
    private readonly StringReader reader;
    private readonly Dictionary<string, int> columns;
    private string[] values = [];
    private int lineNumber = 1;

    public RecorderCsv(string contents)
    {
        reader = new StringReader(contents);
        try
        {
            var header = reader.ReadLine() ?? throw new FormatException("Missing CSV header.");
            columns = header.Split(',').Select((name, index) => (Name: name.Trim(), Index: index))
                .ToDictionary(column => column.Name, column => column.Index, StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }

    public bool Read()
    {
        while (reader.ReadLine() is { } line)
        {
            lineNumber++;
            if (string.IsNullOrWhiteSpace(line)) continue;
            values = line.Split(',');
            if (values.Length != columns.Count)
                throw Invalid("Unexpected number of fields.");
            return true;
        }
        return false;
    }

    public string Text(string name) =>
        columns.TryGetValue(name, out var index) ? values[index].Trim() : throw Invalid($"Missing column '{name}'.");

    public double Number(string name) =>
        double.TryParse(Text(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value)
            ? value : throw Invalid($"Invalid number in '{name}'.");

    public int Integer(string name) =>
        int.TryParse(Text(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value : throw Invalid($"Invalid integer in '{name}'.");

    public double? OptionalNumber(string name) =>
        columns.TryGetValue(name, out var index) && !string.IsNullOrWhiteSpace(values[index]) ? Number(name) : null;

    public bool Flag(string name) => Text(name) switch
    {
        "0" => false,
        "1" => true,
        _ => throw Invalid($"Invalid flag in '{name}'.")
    };

    public FormatException Invalid(string message) => new($"Row {lineNumber}: {message}");
    public void Dispose() => reader.Dispose();
}
