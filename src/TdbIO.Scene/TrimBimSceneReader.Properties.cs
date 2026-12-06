using System.Globalization;
using IOScene;

namespace TdbIO.Scene;

public static partial class TrimBimSceneReader
{
    private static void AddImportMetadata(SceneDocument scene, TrimBimDocument document, List<SceneDiagnostic> diagnostics)
    {
        TrimBimImportAttribute[] attributes;
        try
        {
            attributes = document.ReadImportMetadata().ToArray();
        }
        catch (InvalidDataException error)
        {
            diagnostics.Add(new SceneDiagnostic(SceneSeverity.Warning, "trimbim-import-metadata", error.Message));
            return;
        }
        if (attributes.Length == 0) return;

        const string key = "trimbim:import";
        var set = new ScenePropertySet { Id = scene.PropertySets.Count + 1, Key = key, Name = "Import metadata" };
        var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var attribute in attributes)
        {
            string propertyKey = PropertyKey(key, attribute.Name, occurrences);
            set.Properties.Add(new SceneProperty { Key = propertyKey, Name = attribute.Name, Value = SceneValue.FromText(attribute.Value) });
        }
        scene.PropertySets.Add(set);
        scene.Elements[0].PropertySetIds.Add(set.Id);
    }

    internal static void AddObjectMetadata(SceneDocument scene, SceneElement element, string? description,
        string? objectType = null, string? materialName = null)
    {
        if (description == null && objectType == null && materialName == null) return;

        const string key = "trimbim:object";
        var set = new ScenePropertySet { Id = scene.PropertySets.Count + 1, Name = "TrimBIM", Key = key };
        if (description != null)
            set.Properties.Add(new SceneProperty { Name = "Description", Key = $"{key}:description", Value = SceneValue.FromText(description) });
        if (objectType != null)
            set.Properties.Add(new SceneProperty { Name = "Object type", Key = $"{key}:object-type", Value = SceneValue.FromText(objectType) });
        if (materialName != null)
            set.Properties.Add(new SceneProperty { Name = "Material", Key = $"{key}:material", Value = SceneValue.FromText(materialName) });
        scene.PropertySets.Add(set);
        element.PropertySetIds.Add(set.Id);
    }

    internal static void AddGroupMemberships(SceneDocument scene, ILookup<int, int> groupMembers)
    {
        foreach (var members in groupMembers)
        {
            var group = scene.Elements[members.Key + 1];
            string key = group.SourceId is { } id ? $"trimbim:group:{id}"
                : string.Create(CultureInfo.InvariantCulture, $"trimbim:group:{members.Key}");
            var set = new ScenePropertySet
            {
                Id = scene.PropertySets.Count + 1, Name = "Group membership", Key = key,
                Properties = [new SceneProperty { Name = "Group", Key = $"{key}:name", Value = SceneValue.FromText(group.Name) }],
            };
            if (group.IfcGuid is { } guid)
            {
                set.Properties.Add(new SceneProperty
                {
                    Name = "IFC GlobalId", Key = $"{key}:ifc-guid", Value = SceneValue.FromText(guid),
                });
            }
            scene.PropertySets.Add(set);
            foreach (int index in members.Distinct())
                scene.Elements[index + 1].PropertySetIds.Add(set.Id);
        }
    }

    private static void AddPropertySets(SceneDocument scene, TrimBimDocument document)
    {
        var units = document.ReadPropertyUnits().ToDictionary(unit => unit.Kind);
        foreach (var source in document.ReadPropertySets())
        {
            if (source.ObjectIndices.Count == 0) continue;
            if (AddSavedPropertySet(scene, source.Name, source.Properties, units) is not int setId) continue;
            foreach (int index in source.ObjectIndices.Distinct())
                scene.Elements[index + 1].PropertySetIds.Add(setId);
        }
    }

    internal static int? AddSavedPropertySet(SceneDocument scene, string name, IReadOnlyList<TrimBimProperty> properties,
        IReadOnlyDictionary<TrimBimPropertyKind, TrimBimPropertyUnit> units)
    {
        var set = new ScenePropertySet
        {
            Id = scene.PropertySets.Count + 1, Name = name,
            Key = $"trimbim:property-set:{Uri.EscapeDataString(name)}",
        };
        var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var property in properties)
        {
            if (ConvertProperty(property, units) is not SceneValue value) continue;
            string key = PropertyKey(set.Key, property.Name, occurrences);
            set.Properties.Add(new SceneProperty { Name = property.Name, Key = key, Value = value });
        }
        if (set.Properties.Count == 0) return null;
        scene.PropertySets.Add(set);
        return set.Id;
    }

    private static string PropertyKey(string scope, string name, Dictionary<string, int> occurrences)
    {
        int occurrence = occurrences.GetValueOrDefault(name) + 1;
        occurrences[name] = occurrence;
        string key = $"{scope}:{Uri.EscapeDataString(name)}";
        return occurrence == 1 ? key : string.Create(CultureInfo.InvariantCulture, $"{key}:{occurrence}");
    }

    private static SceneValue? ConvertProperty(TrimBimProperty property,
        IReadOnlyDictionary<TrimBimPropertyKind, TrimBimPropertyUnit> units)
        => property.Value switch
        {
            string text => SceneValue.FromText(text),
            int integer => SceneValue.FromInteger(integer, integer.ToString(CultureInfo.InvariantCulture)),
            bool flag => SceneValue.FromBoolean(flag, flag ? "True" : "False"),
            double number when property.Kind == TrimBimPropertyKind.Number =>
                SceneValue.FromNumber(number, null, number.ToString("G", CultureInfo.InvariantCulture)),
            double measurement when units.TryGetValue(property.Kind, out var unit) => ToSceneMeasurement(measurement, unit),
            double measurement => SceneValue.FromText(measurement.ToString("G", CultureInfo.InvariantCulture)),
            _ => null,
        };

    private static SceneValue ToSceneMeasurement(double value, TrimBimPropertyUnit unit)
    {
        string symbol = unit.Kind switch
        {
            TrimBimPropertyKind.Length => SceneUnits.Metre,
            TrimBimPropertyKind.Area => SceneUnits.SquareMetre,
            TrimBimPropertyKind.Volume => SceneUnits.CubicMetre,
            TrimBimPropertyKind.Mass => SceneUnits.Kilogram,
            TrimBimPropertyKind.Angle => SceneUnits.Radian,
            _ => throw new ArgumentOutOfRangeException(nameof(unit)),
        };
        double number = value * unit.SiUnitsPerCacheUnit;
        return SceneValue.FromNumber(number, symbol, string.Create(CultureInfo.InvariantCulture, $"{number:G} {symbol}"));
    }
}
