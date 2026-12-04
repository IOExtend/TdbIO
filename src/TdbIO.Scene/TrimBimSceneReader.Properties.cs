using System.Globalization;
using IOScene;

namespace TdbIO.Scene;

public static partial class TrimBimSceneReader
{
    private static void AddPropertySets(SceneDocument scene, TrimBimDocument document)
    {
        foreach (var source in document.ReadPropertySets())
        {
            if (source.ObjectIndices.Count == 0) continue;
            var set = new ScenePropertySet
            {
                Id = scene.PropertySets.Count + 1, Name = source.Name,
                Key = $"trimbim:property-set:{Uri.EscapeDataString(source.Name)}",
            };
            var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var property in source.Properties)
            {
                if (ConvertProperty(property) is not SceneValue value) continue;
                int occurrence = occurrences.GetValueOrDefault(property.Name) + 1;
                occurrences[property.Name] = occurrence;
                string key = $"{set.Key}:{Uri.EscapeDataString(property.Name)}";
                if (occurrence > 1) key = string.Create(CultureInfo.InvariantCulture, $"{key}:{occurrence}");
                set.Properties.Add(new SceneProperty { Name = property.Name, Key = key, Value = value });
            }
            if (set.Properties.Count == 0) continue;
            scene.PropertySets.Add(set);
            foreach (int index in source.ObjectIndices.Distinct())
                scene.Elements[index + 1].PropertySetIds.Add(set.Id);
        }
    }

    private static SceneValue? ConvertProperty(TrimBimProperty property)
        => property.Value switch
        {
            string text => SceneValue.FromText(text),
            int integer => SceneValue.FromInteger(integer, integer.ToString(CultureInfo.InvariantCulture)),
            bool flag => SceneValue.FromBoolean(flag, flag ? "True" : "False"),
            double number when property.Kind == TrimBimPropertyKind.Number =>
                SceneValue.FromNumber(number, null, number.ToString("G", CultureInfo.InvariantCulture)),
            // Cache measurement units depend on import settings. Keep the stored text until the unit is known.
            double measurement => SceneValue.FromText(measurement.ToString("G", CultureInfo.InvariantCulture)),
            _ => null,
        };
}
