namespace TdbIO.Internal;

internal static class TrimBimPropertyUnitReader
{
    private static readonly (TrimBimPropertyKind Kind, string Name, string Factor, double ToSi)[] PropertyUnitFields =
    [
        (TrimBimPropertyKind.Length, "LENGTHUNIT.Name", "LENGTHUNIT.ScaleFactor", 0.001),
        (TrimBimPropertyKind.Area, "AREAUNIT.Name", "AREAUNIT.ScaleFactor", 1),
        (TrimBimPropertyKind.Volume, "VOLUMEUNIT.Name", "VOLUMEUNIT.ScaleFactor", 1),
        (TrimBimPropertyKind.Mass, "MASSUNIT.Name", "MASSUNIT.ScaleFactor", 1),
        (TrimBimPropertyKind.Angle, "PLANEANGLEUNIT.Name", "PLANEANGLEUNIT.Conversion", Math.PI / 180),
    ];

    internal static IEnumerable<TrimBimPropertyUnit> Read(IReadOnlyList<TrimBimProperty> properties)
    {
        var fields = properties.ToLookup(property => property.Name, property => property.Value, StringComparer.Ordinal);
        foreach (var (kind, name, factor, toSi) in PropertyUnitFields)
        {
            string? unitName = ReadUniqueField(fields[name]) as string;
            if (!string.IsNullOrWhiteSpace(unitName) && ReadUniqueField(fields[factor]) is double scale && scale > 0)
                yield return new TrimBimPropertyUnit(kind, unitName, scale, toSi);
        }
    }

    private static object? ReadUniqueField(IEnumerable<object> fields)
    {
        using var entries = fields.GetEnumerator();
        if (!entries.MoveNext()) return null;
        var value = entries.Current;
        return entries.MoveNext() ? null : value;
    }
}
