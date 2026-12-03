using System.Globalization;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>The diameter fields of a row in a Tekla reinforcement catalog.</summary>
/// <param name="Grade">The steel grade.</param>
/// <param name="Size">The stored size label.</param>
/// <param name="NominalDiameter">The nominal diameter in millimetres.</param>
/// <param name="ActualDiameter">The actual diameter in millimetres.</param>
public readonly record struct ReinforcementCatalogEntry(string Grade, string Size, double NominalDiameter, double ActualDiameter);

/// <summary>The bar diameters read from an explicitly supplied reinforcement catalog (<c>rebar_database.inp</c>).</summary>
public sealed class ReinforcementCatalog
{
    private readonly Dictionary<(string Grade, string Size), double?> _actualDiameters = new();

    private ReinforcementCatalog(List<ReinforcementCatalogEntry> entries)
    {
        Entries = entries.AsReadOnly();
        foreach (var entry in entries)
        {
            var key = (entry.Grade, entry.Size);
            if (!_actualDiameters.TryAdd(key, entry.ActualDiameter) && _actualDiameters[key] != entry.ActualDiameter)
                _actualDiameters[key] = null;
        }
    }

    /// <summary>The entries in file order. A grade and size can occur more than once.</summary>
    public IReadOnlyList<ReinforcementCatalogEntry> Entries { get; }

    /// <summary>Finds the actual diameter in millimetres if all rows for this exact grade and size agree.</summary>
    public bool TryGetActualDiameter(string grade, string size, out double diameter)
    {
        diameter = _actualDiameters.GetValueOrDefault((grade, size)).GetValueOrDefault();
        return diameter > 0;
    }

    /// <summary>Reads the diameter columns from the specified reinforcement catalog file.</summary>
    public static ReinforcementCatalog Read(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Read(stream);
    }

    /// <summary>Reads the diameter columns from the current stream position and leaves the stream open.</summary>
    /// <exception cref="InvalidDataException">A nonempty data line does not contain valid diameter columns.</exception>
    public static ReinforcementCatalog Read(Stream stream)
    {
        byte[] bytes = InputReader.ReadAll(stream, TdbFile.TextMaxLength, [], "text length limit");
        string text = TextDecoding.Decode(bytes, null, out _);
        using var source = new StringReader(text);
        var entries = new List<ReinforcementCatalogEntry>();
        int number = 0;
        int commentLine = 0;
        while (source.ReadLine() is { } line)
        {
            number++;
            string data = line.Trim();
            while (commentLine != 0 || data.StartsWith("/*", StringComparison.Ordinal))
            {
                int start = commentLine == 0 ? 2 : 0;
                if (commentLine == 0) commentLine = number;
                int end = data.IndexOf("*/", start, StringComparison.Ordinal);
                if (end < 0) break;
                commentLine = 0;
                data = data[(end + 2)..].TrimStart();
            }
            if (commentLine != 0 || data.Length == 0 || data.StartsWith('#') || data.StartsWith("//", StringComparison.Ordinal))
                continue;
            string[] columns = data.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (columns.Length < 6 ||
                !ReadDiameter(columns[4], out double nominal) || !ReadDiameter(columns[5], out double actual))
                throw new InvalidDataException($"Invalid reinforcement catalog diameter columns at line {number}.");
            entries.Add(new ReinforcementCatalogEntry(columns[1], columns[2], nominal, actual));
        }
        if (commentLine != 0)
            throw new InvalidDataException($"Unterminated reinforcement catalog comment at line {commentLine}.");
        return new ReinforcementCatalog(entries);
    }

    private static bool ReadDiameter(string text, out double diameter) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out diameter) &&
        double.IsFinite(diameter) && diameter > 0;
}
