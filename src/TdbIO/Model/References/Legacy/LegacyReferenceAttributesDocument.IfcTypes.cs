namespace TdbIO;

public sealed partial class LegacyReferenceAttributesDocument
{
    /// <summary>Reads foreign object IDs classified by their saved IFC mechanical fastener attributes.</summary>
    /// <param name="objects">The foreign object table from the same cache.</param>
    /// <remarks>Requires the same IFC GlobalId in both tables and one occurrence property set with the saved diameter
    /// and length. Objects with a decoded class retain that class.</remarks>
    public IEnumerable<uint> ReadMechanicalFastenerIds(LegacyReferenceObjectsDocument objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        var candidates = PropertySets.Where(set => set.Name == "IfcMechanicalFastener").ToLookup(set => set.ObjectId);
        foreach (var item in objects.Objects)
        {
            if (item.IfcTypeName != null || item.IfcGlobalId is not { } guid || IfcGlobalIds.GetValueOrDefault(item.Id) != guid)
                continue;

            using var matches = candidates[item.Id].GetEnumerator();
            if (!matches.MoveNext()) continue;
            var properties = matches.Current.Properties;
            if (!matches.MoveNext() && properties.Count == 2 &&
                properties.Any(property => IsPositiveLength(property, "NominalDiameter")) &&
                properties.Any(property => IsPositiveLength(property, "NominalLength")))
                yield return item.Id;
        }

        static bool IsPositiveLength(TrimBimProperty property, string name) =>
            property.Name == name && property.Kind == TrimBimPropertyKind.Length &&
            property.Value is double value && value > 0 && double.IsFinite(value);
    }
}
