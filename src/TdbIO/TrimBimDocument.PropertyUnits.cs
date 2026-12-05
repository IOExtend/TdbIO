namespace TdbIO;

public sealed partial class TrimBimDocument
{
    private static readonly (TrimBimPropertyKind Kind, string Name, string Factor, double ToSi)[] PropertyUnitFields =
    [
        (TrimBimPropertyKind.Length, "LENGTHUNIT.Name", "LENGTHUNIT.ScaleFactor", 0.001),
        (TrimBimPropertyKind.Area, "AREAUNIT.Name", "AREAUNIT.ScaleFactor", 1),
        (TrimBimPropertyKind.Volume, "VOLUMEUNIT.Name", "VOLUMEUNIT.ScaleFactor", 1),
        (TrimBimPropertyKind.Mass, "MASSUNIT.Name", "MASSUNIT.ScaleFactor", 1),
        (TrimBimPropertyKind.Angle, "PLANEANGLEUNIT.Name", "PLANEANGLEUNIT.Conversion", Math.PI / 180),
    ];

    /// <summary>Reads property-unit declarations from an unambiguous IFC project context.
    /// A measurement kind with no usable declaration is omitted.</summary>
    /// <exception cref="InvalidDataException">A metadata vector, index or value is invalid.</exception>
    public IEnumerable<TrimBimPropertyUnit> ReadPropertyUnits()
    {
        var projects = ReadObjectLabels().Where(label => label.TypeName == "IFCPROJECT").Take(2).ToArray();
        if (projects.Length != 1) yield break;
        int projectIndex = projects[0].ObjectIndex;
        var contexts = ReadPropertySets("UnitsInContext")
            .Where(set => set.ObjectIndices is [int index] && index == projectIndex).Take(2).ToArray();
        if (contexts.Length != 1) yield break;

        var fields = contexts[0].Properties.ToLookup(property => property.Name, property => property.Value, StringComparer.Ordinal);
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
